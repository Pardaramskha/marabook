using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Marabook.Model
{
    // LES RELECTURES (2.0.0, 02/12/2026, Rémi) — bêta-lectures et comités de
    // lecture, premier jalon : l'aller-retour.
    //
    //   L'auteur ENVOIE un livre ou quelques écrits en relecture : un fichier
    //   .beta (Persistence.BetaFile), le texte figé, avec ou sans fiche de
    //   relecture. Le projet retient l'ENVOI (ReviewSending) et prend une
    //   VERSION de chaque écrit parti (Snapshot d'origine « review:send »).
    //   Le relecteur ouvre le .beta dans Marabook — le mode relecture —,
    //   annote, remplit la fiche, rend le fichier. L'auteur RAPATRIE : le
    //   RETOUR (ReviewReturn) garde les remarques à leur place exacte dans le
    //   texte envoyé (ReviewNote), où elles tombent toujours juste ; les
    //   REPORTER sur le texte courant, qui a pu bouger, est un second geste.
    //
    // Tout ce qui est ici se teste sans écran, et ne dépend de rien d'autre
    // que du modèle : c'est ce qu'une application de relecture seule (tablette,
    // téléphone) aura à emporter.

    /// <summary>Les natures d'une remarque de relecture.</summary>
    public static class ReviewKinds
    {
        public const string Typo = "typo";
        public const string Language = "language";
        public const string Repetition = "repetition";
        public const string Inconsistency = "inconsistency";
        public const string Length = "length";
        public const string Question = "question";
        public const string Love = "love";
        public const string Other = "other";

        public static readonly string[] All = { Typo, Language, Repetition, Inconsistency, Length, Question, Love, Other };

        public static string Label(string kind)
        {
            switch (kind ?? "")
            {
                case Typo: return "Coquille";
                case Language: return "Langue";
                case Repetition: return "Répétition";
                case Inconsistency: return "Incohérence";
                case Length: return "Longueur";
                case Question: return "Question";
                case Love: return "Coup de cœur";
                case Other: return "Autre";
                default: return "";
            }
        }

        /// <summary>La couleur de la nature (pastille, liseré), « #RRGGBB ».</summary>
        public static string Color(string kind)
        {
            switch (kind ?? "")
            {
                case Typo: return "#D9534F";
                case Language: return "#E08A3C";
                case Repetition: return "#C9A227";
                case Inconsistency: return "#8E5BB5";
                case Length: return "#5B8DB5";
                case Question: return "#3FA796";
                case Love: return "#D8588C";
                default: return "#8A8A8A";
            }
        }

        public static bool Known(string kind)
        {
            return Array.IndexOf(All, kind ?? "") >= 0;
        }
    }

    // ================================================================ la fiche

    /// <summary>Les natures de bloc d'une fiche de relecture.</summary>
    public static class ReviewBlockKind
    {
        public const string Header = "header";   // l'en-tête : des champs courts, remplis avant lecture
        public const string Text = "text";       // un texte libre
        public const string Score = "score";     // un critère noté, avec son commentaire
        public const string Average = "average"; // la moyenne des critères — calculée, jamais saisie
        public const string Choice = "choice";   // un choix parmi plusieurs (l'avis global)
        public const string Flags = "flags";     // des cases à cocher, et un texte (les signalements)

        public static readonly string[] All = { Header, Text, Score, Average, Choice, Flags };

        public static string Label(string kind)
        {
            switch (kind ?? "")
            {
                case Header: return "En-tête";
                case Text: return "Texte libre";
                case Score: return "Critère noté";
                case Average: return "Moyenne";
                case Choice: return "Choix";
                case Flags: return "Signalements";
                default: return "Bloc";
            }
        }
    }

    /// <summary>Un champ d'en-tête. Source dit ce que Marabook y pose seul à
    /// l'envoi ("" = à remplir à la main).</summary>
    public class ReviewField
    {
        public const string SourceTitle = "title";
        public const string SourceAuthor = "author";
        public const string SourceSigns = "signs";
        public const string SourceWords = "words";
        public const string SourcePages = "pages";

        public static readonly string[] Sources = { "", SourceTitle, SourceAuthor, SourceSigns, SourceWords, SourcePages };

        public string Id = Guid.NewGuid().ToString("N");
        public string Label = "";
        public string Source = "";

        /// <summary>Vrai pour ce que Marabook compte lui-même (signes, mots, pages) : jamais modifiable par le relecteur.</summary>
        public static bool IsComputed(string source)
        {
            return source == SourceSigns || source == SourceWords || source == SourcePages;
        }

        public static string SourceLabel(string source)
        {
            switch (source ?? "")
            {
                case SourceTitle: return "Le titre du manuscrit";
                case SourceAuthor: return "L'auteur";
                case SourceSigns: return "Le nombre de signes";
                case SourceWords: return "Le nombre de mots";
                case SourcePages: return "Le nombre de pages estimé";
                default: return "À remplir à la main";
            }
        }

        public ReviewField Clone() { return new ReviewField { Id = Id, Label = Label, Source = Source }; }
    }

    /// <summary>Un bloc d'une fiche de relecture.</summary>
    public class ReviewBlock
    {
        public const int MinScale = 2;
        public const int MaxScale = 20;

        public string Id = Guid.NewGuid().ToString("N");
        public string Kind = ReviewBlockKind.Text;
        public string Title = "";
        public string Hint = "";          // la consigne, sous le titre
        public int Lines = 4;             // texte libre : la longueur indicative
        public int Scale = 5;             // critère noté, moyenne : « sur combien »
        public bool Disqualifying;        // critère noté : sa note la plus basse l'emporte sur la moyenne
        public bool WithComment = true;   // critère noté : un commentaire sous la note
        public List<string> Options = new List<string>();        // choix, signalements
        public List<ReviewField> Fields = new List<ReviewField>(); // en-tête

        public ReviewBlock Clone()
        {
            var copy = new ReviewBlock
            {
                Id = Id, Kind = Kind, Title = Title, Hint = Hint, Lines = Lines, Scale = Scale,
                Disqualifying = Disqualifying, WithComment = WithComment
            };
            copy.Options.AddRange(Options);
            foreach (var field in Fields) copy.Fields.Add(field.Clone());
            return copy;
        }

        public static int ClampScale(int scale)
        {
            return Math.Max(MinScale, Math.Min(MaxScale, scale));
        }
    }

    /// <summary>Un modèle de fiche de relecture : des blocs, dans l'ordre. Vit
    /// dans le projet (Project.ReviewSheets), voyage dans un .beta, s'échange
    /// en .loupe.</summary>
    public class ReviewSheet
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Name = "Fiche de relecture";
        public string Description = "";
        public List<ReviewBlock> Blocks = new List<ReviewBlock>();

        public ReviewSheet Clone()
        {
            var copy = new ReviewSheet { Id = Id, Name = Name, Description = Description };
            foreach (var block in Blocks) copy.Blocks.Add(block.Clone());
            return copy;
        }

        /// <summary>Une copie à identifiants NEUFS (dupliquer, importer un .loupe).</summary>
        public ReviewSheet Fresh()
        {
            var copy = Clone();
            copy.Id = Guid.NewGuid().ToString("N");
            return copy;
        }

        public ReviewBlock Find(string blockId)
        {
            foreach (var block in Blocks) if (block.Id == blockId) return block;
            return null;
        }

        public ReviewBlock First(string kind)
        {
            foreach (var block in Blocks) if (block.Kind == kind) return block;
            return null;
        }

        private static ReviewBlock TextBlock(string title, string hint, int lines)
        {
            return new ReviewBlock { Kind = ReviewBlockKind.Text, Title = title, Hint = hint, Lines = lines };
        }

        private static ReviewBlock ScoreBlock(string title, string hint, bool disqualifying)
        {
            return new ReviewBlock { Kind = ReviewBlockKind.Score, Title = title, Hint = hint, Disqualifying = disqualifying };
        }

        /// <summary>La fiche d'office « Comité de lecture » — le modèle de Rémi
        /// (« exemple de fiche de relecture », 02/12) : en-tête, résumé, onze
        /// critères sur 5 dont deux disqualifiants, moyenne, points forts et
        /// faibles, signalements, avis global à cinq niveaux.</summary>
        public static ReviewSheet Committee()
        {
            var sheet = new ReviewSheet { Name = "Comité de lecture", Description = "La fiche d'un comité : onze critères notés, un avis global." };
            var header = new ReviewBlock { Kind = ReviewBlockKind.Header, Title = "Le manuscrit", Hint = "À remplir avant la lecture." };
            header.Fields.Add(new ReviewField { Label = "Manuscrit", Source = ReviewField.SourceTitle });
            header.Fields.Add(new ReviewField { Label = "Auteur·ice", Source = ReviewField.SourceAuthor });
            header.Fields.Add(new ReviewField { Label = "Collection visée" });
            header.Fields.Add(new ReviewField { Label = "Signes", Source = ReviewField.SourceSigns });
            header.Fields.Add(new ReviewField { Label = "Pages estimées", Source = ReviewField.SourcePages });
            sheet.Blocks.Add(header);
            sheet.Blocks.Add(TextBlock("Résumé objectif", "Trois à cinq lignes.", 4));
            const string scale = "De 1 (rédhibitoire) à 5 (excellent).";
            sheet.Blocks.Add(ScoreBlock("Ligne éditoriale", scale, true));
            sheet.Blocks.Add(ScoreBlock("Qualité de l'écriture", "Style, fluidité, lisibilité.", false));
            sheet.Blocks.Add(ScoreBlock("Intrigue et narration", "Clarté, retournements, tension, fin.", false));
            sheet.Blocks.Add(ScoreBlock("Dialogues", "Fluidité, intérêt.", false));
            sheet.Blocks.Add(ScoreBlock("Descriptions", "Densité, clarté.", false));
            sheet.Blocks.Add(ScoreBlock("Rythmique", "Moments creux, taille des chapitres.", false));
            sheet.Blocks.Add(ScoreBlock("Personnages", "Densité, cohérence.", false));
            sheet.Blocks.Add(ScoreBlock("Worldbuilding", "Cohérence interne.", false));
            sheet.Blocks.Add(ScoreBlock("Exposition", "Infodump, dosage, clarté, utilité.", false));
            sheet.Blocks.Add(ScoreBlock("Originalité", "Et rapport aux standards du genre.", false));
            sheet.Blocks.Add(ScoreBlock("Faisabilité éditoriale", "Peut-il être vendu ?", true));
            sheet.Blocks.Add(new ReviewBlock { Kind = ReviewBlockKind.Average, Title = "Moyenne" });
            sheet.Blocks.Add(TextBlock("Points forts", "", 4));
            sheet.Blocks.Add(TextBlock("Points faibles et réserves", "", 4));
            var flags = new ReviewBlock { Kind = ReviewBlockKind.Flags, Title = "Signalements", Hint = "Ce que la maison doit savoir avant d'aller plus loin." };
            flags.Options.AddRange(new[] { "Avertissements de contenu", "Plagiat suspecté", "Sujets problématiques", "Incohérences majeures" });
            sheet.Blocks.Add(flags);
            var verdict = new ReviewBlock { Kind = ReviewBlockKind.Choice, Title = "Avis global" };
            verdict.Options.AddRange(new[]
            {
                "★★★★★ Coup de cœur — publiez-moi ça !",
                "★★★★ Favorable",
                "★★★ Favorable sous conditions (retours)",
                "★★ Défavorable en l'état (trop de retours)",
                "★ Défavorable sec (hors ligne éditoriale, problème global)"
            });
            sheet.Blocks.Add(verdict);
            sheet.Blocks.Add(TextBlock("Ampleur des corrections et retours", "Si l'avis est favorable sous conditions.", 4));
            sheet.Blocks.Add(TextBlock("En une phrase…", "", 1));
            return sheet;
        }

        /// <summary>La fiche d'office « Bêta-lecture » : courte, tournée vers ce
        /// que le lecteur a ressenti plutôt que vers une décision.</summary>
        public static ReviewSheet BetaReading()
        {
            var sheet = new ReviewSheet { Name = "Bêta-lecture", Description = "Une fiche courte, tournée vers le ressenti du lecteur." };
            sheet.Blocks.Add(TextBlock("En une phrase…", "Ce que vous diriez du texte à quelqu'un qui ne l'a pas lu.", 1));
            sheet.Blocks.Add(ScoreBlock("Envie de tourner les pages", "De 1 (j'ai peiné) à 5 (je n'ai pas pu le poser).", false));
            sheet.Blocks.Add(ScoreBlock("Clarté", "Ai-je toujours su où j'étais, avec qui, et ce qui se jouait ?", false));
            sheet.Blocks.Add(ScoreBlock("Personnages", "Y ai-je cru ? M'ont-ils manqué une fois le texte refermé ?", false));
            sheet.Blocks.Add(ScoreBlock("Style", "La langue m'a-t-elle porté, ou gêné ?", false));
            sheet.Blocks.Add(new ReviewBlock { Kind = ReviewBlockKind.Average, Title = "Moyenne" });
            sheet.Blocks.Add(TextBlock("Ce qui m'a plu", "", 4));
            sheet.Blocks.Add(TextBlock("Là où j'ai décroché", "Un passage, un chapitre, une longueur — et pourquoi, si vous le savez.", 4));
            sheet.Blocks.Add(TextBlock("Ce que je n'ai pas compris", "", 3));
            var verdict = new ReviewBlock { Kind = ReviewBlockKind.Choice, Title = "Liriez-vous la suite ?" };
            verdict.Options.AddRange(new[] { "Oui, tout de suite", "Oui, à l'occasion", "Peut-être", "Non" });
            sheet.Blocks.Add(verdict);
            return sheet;
        }

        /// <summary>Les fiches d'office d'un projet neuf.</summary>
        public static List<ReviewSheet> Defaults()
        {
            return new List<ReviewSheet> { Committee(), BetaReading() };
        }
    }

    /// <summary>La réponse à un bloc.</summary>
    public class ReviewAnswer
    {
        public string Text = "";   // texte libre ; commentaire d'un critère ; précisions des signalements
        public int Score;          // critère noté : 0 = pas noté
        public int Choice = -1;    // choix : l'index de l'option, -1 = aucun
        public List<int> Flags = new List<int>(); // signalements : les options cochées

        public bool IsEmpty
        {
            get { return (Text ?? "").Trim().Length == 0 && Score == 0 && Choice < 0 && Flags.Count == 0; }
        }

        public ReviewAnswer Clone()
        {
            var copy = new ReviewAnswer { Text = Text, Score = Score, Choice = Choice };
            copy.Flags.AddRange(Flags);
            return copy;
        }
    }

    /// <summary>Une fiche REMPLIE : les réponses par bloc, et les valeurs
    /// d'en-tête par champ.</summary>
    public class ReviewAnswers
    {
        public Dictionary<string, ReviewAnswer> Blocks = new Dictionary<string, ReviewAnswer>();
        public Dictionary<string, string> Fields = new Dictionary<string, string>();

        public ReviewAnswer Of(string blockId)
        {
            ReviewAnswer answer;
            return blockId != null && Blocks.TryGetValue(blockId, out answer) ? answer : null;
        }

        /// <summary>La réponse d'un bloc, créée au besoin.</summary>
        public ReviewAnswer Ensure(string blockId)
        {
            ReviewAnswer answer;
            if (!Blocks.TryGetValue(blockId, out answer))
            {
                answer = new ReviewAnswer();
                Blocks[blockId] = answer;
            }
            return answer;
        }

        public string Field(string fieldId)
        {
            string value;
            return fieldId != null && Fields.TryGetValue(fieldId, out value) ? value ?? "" : "";
        }

        public bool IsEmpty
        {
            get
            {
                foreach (var answer in Blocks.Values) if (!answer.IsEmpty) return false;
                return true;
            }
        }

        public ReviewAnswers Clone()
        {
            var copy = new ReviewAnswers();
            foreach (var pair in Blocks) copy.Blocks[pair.Key] = pair.Value.Clone();
            foreach (var pair in Fields) copy.Fields[pair.Key] = pair.Value;
            return copy;
        }
    }

    /// <summary>Ce qu'une fiche remplie donne à lire : la moyenne, les critères
    /// disqualifiants tombés, ce qui reste à remplir.</summary>
    public static class ReviewMath
    {
        /// <summary>La moyenne des critères notés, ramenée à l'échelle « scale »
        /// (chaque critère pèse pareil, quelle que soit sa propre échelle) ;
        /// null si rien n'est noté.</summary>
        public static double? Average(ReviewSheet sheet, ReviewAnswers answers, int scale)
        {
            if (sheet == null || answers == null) return null;
            var sum = 0.0;
            var count = 0;
            foreach (var block in sheet.Blocks)
            {
                if (block.Kind != ReviewBlockKind.Score) continue;
                var answer = answers.Of(block.Id);
                if (answer == null || answer.Score <= 0) continue;
                var own = ReviewBlock.ClampScale(block.Scale);
                sum += Math.Min(answer.Score, own) / (double)own;
                count++;
            }
            if (count == 0) return null;
            return sum / count * ReviewBlock.ClampScale(scale);
        }

        /// <summary>« 3,4 / 5 », ou « — » si rien n'est noté.</summary>
        public static string AverageText(ReviewSheet sheet, ReviewAnswers answers, int scale)
        {
            var average = Average(sheet, answers, scale);
            if (average == null) return "—";
            return average.Value.ToString("0.0", CultureInfo.GetCultureInfo("fr-FR")) + " / " + ReviewBlock.ClampScale(scale);
        }

        /// <summary>Combien de critères sont notés, sur combien.</summary>
        public static int Scored(ReviewSheet sheet, ReviewAnswers answers, out int total)
        {
            total = 0;
            var scored = 0;
            if (sheet == null) return 0;
            foreach (var block in sheet.Blocks)
            {
                if (block.Kind != ReviewBlockKind.Score) continue;
                total++;
                var answer = answers == null ? null : answers.Of(block.Id);
                if (answer != null && answer.Score > 0) scored++;
            }
            return scored;
        }

        /// <summary>Les critères disqualifiants qui ont reçu la note la plus
        /// basse : ils l'emportent sur la moyenne.</summary>
        public static List<ReviewBlock> Disqualified(ReviewSheet sheet, ReviewAnswers answers)
        {
            var list = new List<ReviewBlock>();
            if (sheet == null || answers == null) return list;
            foreach (var block in sheet.Blocks)
            {
                if (block.Kind != ReviewBlockKind.Score || !block.Disqualifying) continue;
                var answer = answers.Of(block.Id);
                if (answer != null && answer.Score == 1) list.Add(block);
            }
            return list;
        }

        /// <summary>Les blocs que le relecteur n'a pas remplis (l'en-tête et la
        /// moyenne ne se « remplissent » pas ; des signalements vides sont une
        /// réponse). Signalés au moment de rendre, jamais bloquants.</summary>
        public static List<ReviewBlock> Missing(ReviewSheet sheet, ReviewAnswers answers)
        {
            var list = new List<ReviewBlock>();
            if (sheet == null) return list;
            foreach (var block in sheet.Blocks)
            {
                var answer = answers == null ? null : answers.Of(block.Id);
                switch (block.Kind)
                {
                    case ReviewBlockKind.Text:
                        if (answer == null || (answer.Text ?? "").Trim().Length == 0) list.Add(block);
                        break;
                    case ReviewBlockKind.Score:
                        if (answer == null || answer.Score <= 0) list.Add(block);
                        break;
                    case ReviewBlockKind.Choice:
                        if (answer == null || answer.Choice < 0 || answer.Choice >= block.Options.Count) list.Add(block);
                        break;
                }
            }
            return list;
        }

        /// <summary>Le verdict : l'option choisie du premier bloc « choix », ou "".</summary>
        public static string Verdict(ReviewSheet sheet, ReviewAnswers answers)
        {
            if (sheet == null || answers == null) return "";
            var block = sheet.First(ReviewBlockKind.Choice);
            if (block == null) return "";
            var answer = answers.Of(block.Id);
            return answer != null && answer.Choice >= 0 && answer.Choice < block.Options.Count ? block.Options[answer.Choice] : "";
        }

        /// <summary>La valeur d'un champ d'en-tête tirée du manuscrit, ou null
        /// si le champ se remplit à la main.</summary>
        public static string FieldValue(string source, string title, string author, int signs, int words, int pages)
        {
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            switch (source ?? "")
            {
                case ReviewField.SourceTitle: return title ?? "";
                case ReviewField.SourceAuthor: return author ?? "";
                case ReviewField.SourceSigns: return signs.ToString("N0", fr);
                case ReviewField.SourceWords: return words.ToString("N0", fr);
                case ReviewField.SourcePages: return pages > 0 ? pages.ToString("N0", fr) : "";
                default: return null;
            }
        }

        /// <summary>Les pages estimées d'un manuscrit : 1 500 signes la page
        /// (le feuillet d'édition), au moins une.</summary>
        public static int EstimatedPages(int signs)
        {
            return signs <= 0 ? 0 : Math.Max(1, (int)Math.Ceiling(signs / 1500.0));
        }
    }

    // ================================================================ l'envoi, le retour

    /// <summary>Un écrit parti en relecture : qui, et sous quelle version.</summary>
    public class ReviewSentText
    {
        public string ItemId = "";
        public string Title = "";
        public string SnapshotId = "";
        public int Words;
    }

    /// <summary>Un envoi en relecture : ce que le projet retient d'un .beta
    /// exporté.</summary>
    public class ReviewSending
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Title = "";
        public string Date = "";        // "yyyy-MM-dd HH:mm"
        public string Deadline = "";    // "yyyy-MM-dd", "" = sans échéance
        public string Message = "";     // le mot de l'auteur aux relecteurs
        public bool AuthorHidden;
        public string BookId = "";      // le livre d'où partent les écrits, "" = des écrits épars
        public List<ReviewSentText> Texts = new List<ReviewSentText>();
        public ReviewSheet Sheet;       // la fiche jointe (une copie figée), null = aucune
        public List<string> Readers = new List<string>(); // un fichier par relecteur nommé ; vide = un fichier pour tous
        public bool Closed;

        public ReviewSentText Find(string itemId)
        {
            foreach (var text in Texts) if (text.ItemId == itemId) return text;
            return null;
        }

        public int Words
        {
            get { var total = 0; foreach (var text in Texts) total += text.Words; return total; }
        }
    }

    /// <summary>Une remarque d'un relecteur, à sa place dans le texte ENVOYÉ :
    /// du paragraphe Paragraph, caractère Start, au paragraphe EndParagraph,
    /// caractère End — et le passage cité (Quote), l'empreinte qui la
    /// retrouvera dans un texte qui a bougé.</summary>
    public class ReviewNote
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string ItemId = "";
        public int Paragraph, Start, EndParagraph, End;
        public string Quote = "";
        public string Text = "";
        public string Kind = "";
        public string Created = "";
    }

    /// <summary>Un retour : la relecture d'UN relecteur pour UN envoi.</summary>
    public class ReviewReturn
    {
        public const string SourceBeta = "beta";
        public const string SourceDocx = "docx";

        public string Id = Guid.NewGuid().ToString("N");
        public string SendingId = "";
        public string Reader = "";
        public string ReturnedAt = "";  // quand le relecteur a rendu ("" = pas rendue : un état d'étape)
        public string ImportedAt = "";
        public bool Rendered;
        public string Source = SourceBeta;
        public ReviewAnswers Answers;   // la fiche remplie, null = pas de fiche
        public List<ReviewNote> Notes = new List<ReviewNote>();
        public List<string> ReadItems = new List<string>(); // les écrits qu'il dit avoir lus

        public int NotesFor(string itemId)
        {
            var count = 0;
            foreach (var note in Notes) if (note.ItemId == itemId) count++;
            return count;
        }

        public string DisplayReader
        {
            get { return string.IsNullOrWhiteSpace(Reader) ? "Relecteur sans nom" : Reader.Trim(); }
        }
    }

    /// <summary>Le bilan d'un report sur le texte courant.</summary>
    public class ReviewReport
    {
        public int Placed;    // sur leur passage
        public int Fallback;  // sur le paragraphe de même rang, passage cité
        public int Lost;      // l'écrit n'existe plus, ou n'a plus de texte
        public int Already;   // déjà reportées
        public int Total { get { return Placed + Fallback + Lost + Already; } }

        public void Add(ReviewReport other)
        {
            if (other == null) return;
            Placed += other.Placed; Fallback += other.Fallback; Lost += other.Lost; Already += other.Already;
        }

        public string Describe()
        {
            var parts = new List<string>();
            if (Placed > 0) parts.Add(Plural(Placed, "posée sur son passage", "posées sur leur passage"));
            if (Fallback > 0) parts.Add(Plural(Fallback, "posée sur son paragraphe, le passage cité", "posées sur leur paragraphe, le passage cité"));
            if (Already > 0) parts.Add(Plural(Already, "déjà reportée", "déjà reportées"));
            if (Lost > 0) parts.Add(Plural(Lost, "sans texte où se poser", "sans texte où se poser"));
            return parts.Count == 0 ? "Aucune remarque à reporter." : string.Join(" ; ", parts.ToArray()) + ".";
        }

        private static string Plural(int count, string one, string many)
        {
            return count + " " + (count > 1 ? many : one);
        }
    }

    /// <summary>Les gestes des relectures qui ne touchent qu'au modèle.</summary>
    public static class ReviewFlow
    {
        public static string Now()
        {
            return DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        }

        // ------------------------------------------------------------ côté auteur : envoyer

        /// <summary>Le document tel qu'il part : une copie SANS les annotations
        /// de l'auteur (rien ne part qu'on n'ait choisi).</summary>
        public static TextDocument Outgoing(TextDocument document)
        {
            var copy = PivotEdit.Clone(document ?? new TextDocument());
            foreach (var paragraph in copy.Paragraphs)
                foreach (var run in paragraph.Runs) run.AnnotationId = null;
            copy.Annotations.Clear();
            foreach (var paragraph in copy.Paragraphs) PivotEdit.MergeAdjacent(paragraph);
            return copy;
        }

        /// <summary>Enregistre un envoi dans le projet : une version « Envoyé en
        /// relecture » par écrit (toujours prise, jamais dédoublonnée : c'est
        /// elle que les retours viseront), la fiche figée, la date.</summary>
        public static ReviewSending Send(Project project, IList<BinderItem> items, string title, ReviewSheet sheet,
            string message, string deadline, bool authorHidden, IList<string> readers, BinderItem book)
        {
            var sending = new ReviewSending
            {
                Title = (title ?? "").Trim(),
                Date = Now(),
                Deadline = deadline ?? "",
                Message = message ?? "",
                AuthorHidden = authorHidden,
                BookId = book == null ? "" : book.Id,
                Sheet = sheet == null ? null : sheet.Clone()
            };
            if (readers != null)
                foreach (var reader in readers)
                {
                    var name = (reader ?? "").Trim();
                    if (name.Length > 0 && !sending.Readers.Contains(name)) sending.Readers.Add(name);
                }
            foreach (var item in items)
            {
                if (item == null || item.Kind != ItemKind.Text) continue;
                var snapshot = Snapshot.Capture(item, "Envoyé en relecture — " + sending.Title, SnapshotOrigin.Review);
                project.Snapshots.Add(snapshot);
                sending.Texts.Add(new ReviewSentText { ItemId = item.Id, Title = item.Title, SnapshotId = snapshot.Id, Words = snapshot.Words });
            }
            project.ReviewSendings.Add(sending);
            return sending;
        }

        /// <summary>Retire un envoi : ses retours partent avec lui, ses versions
        /// d'envoi redeviennent des versions manuelles ordinaires.</summary>
        public static void RemoveSending(Project project, ReviewSending sending)
        {
            if (project == null || sending == null) return;
            foreach (var text in sending.Texts)
                foreach (var snapshot in project.Snapshots)
                    if (snapshot.Id == text.SnapshotId && snapshot.Origin == SnapshotOrigin.Review) snapshot.Origin = SnapshotOrigin.Manual;
            project.ReviewReturns.RemoveAll(delegate(ReviewReturn r) { return r.SendingId == sending.Id; });
            project.ReviewSendings.Remove(sending);
        }

        public static ReviewSending FindSending(Project project, string id)
        {
            if (project == null || string.IsNullOrEmpty(id)) return null;
            foreach (var sending in project.ReviewSendings) if (sending.Id == id) return sending;
            return null;
        }

        public static List<ReviewReturn> ReturnsOf(Project project, string sendingId)
        {
            var list = new List<ReviewReturn>();
            if (project == null) return list;
            foreach (var r in project.ReviewReturns) if (r.SendingId == sendingId) list.Add(r);
            return list;
        }

        public static Snapshot SnapshotOf(Project project, ReviewSentText text)
        {
            if (project == null || text == null) return null;
            foreach (var snapshot in project.Snapshots) if (snapshot.Id == text.SnapshotId) return snapshot;
            return null;
        }

        // ------------------------------------------------------------ les remarques ↔ le document

        /// <summary>Les remarques d'un document annoté (celui que le relecteur
        /// rend) : chaque annotation, avec sa place et le passage qu'elle porte.</summary>
        public static List<ReviewNote> ExtractNotes(TextDocument document, string itemId)
        {
            var notes = new List<ReviewNote>();
            if (document == null) return notes;
            foreach (var id in document.AnnotationOrder(false))
            {
                var annotation = document.FindAnnotation(id);
                if (annotation == null) continue;
                var note = new ReviewNote { Id = annotation.Id, ItemId = itemId ?? "", Text = annotation.Text ?? "", Kind = annotation.Kind ?? "", Created = annotation.Created ?? "" };
                var found = false;
                var quote = new StringBuilder();
                for (var p = 0; p < document.Paragraphs.Count; p++)
                {
                    var cursor = 0;
                    var any = false;
                    foreach (var run in document.Paragraphs[p].Runs)
                    {
                        var length = PivotEdit.IsElement(run) ? 1 : (run.Text ?? "").Length;
                        if (run.AnnotationId == id)
                        {
                            if (!found) { note.Paragraph = p; note.Start = cursor; found = true; }
                            note.EndParagraph = p;
                            note.End = cursor + length;
                            if (!PivotEdit.IsElement(run))
                            {
                                if (!any && quote.Length > 0) quote.Append('\n');
                                quote.Append(run.Text);
                                any = true;
                            }
                        }
                        cursor += length;
                    }
                }
                if (!found) continue;
                note.Quote = quote.ToString();
                notes.Add(note);
            }
            return notes;
        }

        /// <summary>L'annotation d'une remarque rapatriée.</summary>
        public static Annotation ToAnnotation(ReviewNote note, string reader, string sendingId)
        {
            return new Annotation
            {
                Id = note.Id,
                Text = note.Text ?? "",
                Kind = note.Kind ?? "",
                Created = string.IsNullOrEmpty(note.Created) ? Now() : note.Created,
                Author = string.IsNullOrWhiteSpace(reader) ? "Relecteur sans nom" : reader.Trim(),
                Source = sendingId ?? ""
            };
        }

        /// <summary>LE TEXTE ENVOYÉ, AVEC LES RETOURS : une copie du document de
        /// la version d'envoi où chaque remarque des retours donnés est posée à
        /// sa place exacte. Les annotations de l'auteur à l'envoi y restent.
        /// Le texte n'a pas bougé : rien ne peut tomber à côté — une remarque
        /// dont la place dépasserait (fichier rendu altéré) est bornée.</summary>
        public static TextDocument Overlay(TextDocument sent, string itemId, IList<ReviewReturn> returns, string sendingId)
        {
            var copy = PivotEdit.Clone(sent ?? new TextDocument());
            if (returns == null) return copy;
            foreach (var r in returns)
                foreach (var note in r.Notes)
                {
                    if (note.ItemId != itemId || copy.FindAnnotation(note.Id) != null) continue;
                    if (!PlaceExact(copy, note)) continue;
                    copy.Annotations.Add(ToAnnotation(note, r.Reader, sendingId));
                }
            return copy;
        }

        private static bool PlaceExact(TextDocument document, ReviewNote note)
        {
            var count = document.Paragraphs.Count;
            if (count == 0 || note.Paragraph < 0 || note.Paragraph >= count) return false;
            var last = Math.Max(note.Paragraph, Math.Min(note.EndParagraph, count - 1));
            var id = note.Id;
            var any = false;
            for (var p = note.Paragraph; p <= last; p++)
            {
                var paragraph = document.Paragraphs[p];
                var length = PivotEdit.FlatLength(paragraph);
                var from = p == note.Paragraph ? Math.Max(0, Math.Min(note.Start, length)) : 0;
                var to = p == last ? Math.Max(0, Math.Min(note.End, length)) : length;
                if (to <= from) continue;
                PivotEdit.ApplyFormat(paragraph, from, to, delegate(TextRun run) { run.AnnotationId = id; });
                any = true;
            }
            return any;
        }

        /// <summary>REPORTER les remarques d'un retour sur le document COURANT
        /// d'un écrit, qui a pu bouger : chaque remarque cherche son passage par
        /// empreinte (Exchange.CommentMerge) — même paragraphe d'abord, puis
        /// partout ; introuvable, elle se pose en tête du paragraphe de même
        /// rang, le passage cité. Une remarque déjà reportée ne l'est pas deux
        /// fois. Le document est modifié en place.</summary>
        public static ReviewReport Report(TextDocument document, string itemId, ReviewReturn r, string sendingId)
        {
            var report = new ReviewReport();
            if (r == null) return report;
            foreach (var note in r.Notes)
            {
                if (note.ItemId != itemId) continue;
                if (document == null) { report.Lost++; continue; }
                if (document.FindAnnotation(note.Id) != null) { report.Already++; continue; }
                var outcome = Exchange.CommentMerge.Place(document, note.Quote, note.Paragraph, ToAnnotation(note, r.Reader, sendingId));
                if (outcome == Exchange.CommentMerge.Placed) report.Placed++;
                else if (outcome == Exchange.CommentMerge.Fallback) report.Fallback++;
                else report.Lost++;
            }
            return report;
        }

        // ------------------------------------------------------------ côté auteur : rapatrier

        /// <summary>Un retour à ranger dans le projet. Un relecteur qui rend
        /// deux fois (une étape, puis sa relecture finie) REMPLACE son retour
        /// précédent pour cet envoi : même nom, même envoi. Rend le retour
        /// remplacé, ou null.</summary>
        public static ReviewReturn Store(Project project, ReviewReturn incoming)
        {
            if (project == null || incoming == null) return null;
            ReviewReturn replaced = null;
            foreach (var existing in project.ReviewReturns)
                if (existing.SendingId == incoming.SendingId
                    && string.Equals(existing.DisplayReader, incoming.DisplayReader, StringComparison.CurrentCultureIgnoreCase))
                { replaced = existing; break; }
            if (replaced != null)
            {
                incoming.Id = replaced.Id;
                project.ReviewReturns[project.ReviewReturns.IndexOf(replaced)] = incoming;
            }
            else project.ReviewReturns.Add(incoming);
            return replaced;
        }

        /// <summary>« 42 remarques, une fiche remplie » — le compte rendu d'un retour.</summary>
        public static string Describe(ReviewReturn r)
        {
            if (r == null) return "";
            var parts = new List<string>();
            parts.Add(r.Notes.Count == 0 ? "aucune remarque" : r.Notes.Count == 1 ? "1 remarque" : r.Notes.Count + " remarques");
            if (r.Answers != null && !r.Answers.IsEmpty) parts.Add("une fiche remplie");
            if (!r.Rendered) parts.Add("relecture en cours");
            return string.Join(", ", parts.ToArray());
        }

        /// <summary>Les natures présentes dans un retour, avec leur compte, dans
        /// l'ordre de ReviewKinds (les remarques sans nature en dernier, sous "").</summary>
        public static List<KeyValuePair<string, int>> KindCounts(IEnumerable<ReviewNote> notes)
        {
            var counts = new Dictionary<string, int>();
            foreach (var note in notes)
            {
                var kind = ReviewKinds.Known(note.Kind) ? note.Kind : "";
                int known;
                counts.TryGetValue(kind, out known);
                counts[kind] = known + 1;
            }
            var list = new List<KeyValuePair<string, int>>();
            foreach (var kind in ReviewKinds.All)
                if (counts.ContainsKey(kind)) list.Add(new KeyValuePair<string, int>(kind, counts[kind]));
            if (counts.ContainsKey("")) list.Add(new KeyValuePair<string, int>("", counts[""]));
            return list;
        }
    }
}
