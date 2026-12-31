using System;
using System.Collections.Generic;
using Marabook.Correction;
using Marabook.Model;

namespace Marabook.Tests
{
    /// <summary>C117 — les dialogues à la norme de la maison (2.2.0, lot 3) : le reconnaisseur d'incise, le
    /// vérificateur des dialogues et la passe qui applique ses corrections. Toutes les phrases sont
    /// inventées, noms compris. Les insécables s'écrivent ici « ~ » pour se lire.</summary>
    public static class DialogueProofTests
    {
        public static void Run(Harness t)
        {
            t.Suite("C117 — dialogues : incise, guillemets, dernière réplique, deux-points, capitale (2.2.0)");
            Incises(t);
            LastLine(t);
            Quotes(t);
            Commas(t);
            Colons(t);
            Capitals(t);
            Endings(t);
            RightAsWritten(t);
            Pass(t);
            Blocks(t);
        }

        /// <summary>« ~ » → espace insécable.</summary>
        private static string N(string text) { return text.Replace('~', '\u00A0'); }

        private static string Show(string text) { return text.Replace('\u00A0', '~').Replace('\u202F', '~'); }

        private static List<DialogueIssue> Issues(DialogueQuote norm, params string[] lines)
        {
            var texts = new string[lines.Length];
            for (var i = 0; i < lines.Length; i++) texts[i] = N(lines[i]);
            return DialogueProof.Analyze(texts, new TypographyOptions(), norm);
        }

        private static string Rules(List<DialogueIssue> issues)
        {
            var names = new List<string>();
            foreach (var issue in issues) names.Add(issue.Rule.Substring("dialogue-".Length));
            return names.Count == 0 ? "rien" : string.Join(", ", names.ToArray());
        }

        /// <summary>Le texte une fois TOUTES les corrections appliquées, de la fin vers le début.</summary>
        private static string Fixed(DialogueQuote norm, params string[] lines)
        {
            var texts = new string[lines.Length];
            for (var i = 0; i < lines.Length; i++) texts[i] = N(lines[i]);
            var issues = DialogueProof.Analyze(texts, new TypographyOptions(), norm);
            for (var i = issues.Count - 1; i >= 0; i--)
            {
                var issue = issues[i];
                var text = texts[issue.Paragraph];
                texts[issue.Paragraph] = text.Substring(0, issue.Start) + issue.Replacement + text.Substring(issue.Start + issue.Length);
            }
            return Show(string.Join(" | ", texts));
        }

        private static void Expect(Harness t, DialogueQuote norm, string rules, string result, string label, params string[] lines)
        {
            t.Equal(rules, Rules(Issues(norm, lines)), label);
            if (result != null) t.Equal(result, Fixed(norm, lines), "…et la correction proposée est exacte");
        }

        // ------------------------------------------------------------ le reconnaisseur

        private static void Incises(Harness t)
        {
            t.Check(Incise.VerbCount >= 150, "la liste des verbes de parole est livrée à côté des tests (" + Incise.VerbCount + " verbes)");
            Func<string, string> at = delegate(string text)
            {
                var match = Incise.At(text, 0);
                return match == null ? "non" : match.Verb + (match.Inverted ? " inversé" : " nom") + (match.Sure ? "" : " incertain") + " " + text.Substring(match.Start, match.End - match.Start);
            };
            t.Equal("dire inversé dit-il", at("dit-il."), "« dit-il »");
            t.Equal("lancer inversé lança-t-elle", at(" lança-t-elle en riant."), "« lança-t-elle », après un blanc, verbe en ç");
            t.Equal("écrier inversé s'écria-t-il", at("s'écria-t-il."), "« s'écria-t-il » : le pronom réfléchi fait partie de l'incise");
            t.Equal("écrier inversé s’écria-t-il", at("s’écria-t-il."), "…avec l'apostrophe courbe");
            t.Equal("répondre nom répondit la jeune", at("répondit la jeune femme."), "« répondit la jeune femme » : un nom sujet");
            t.Equal("murmurer nom murmura Odalric", at("murmura Odalric."), "« murmura Odalric » : un nom propre");
            t.Equal("demander inversé lui demanda-t-elle", at("lui demanda-t-elle."), "« lui demanda-t-elle » : un pronom devant le verbe");
            t.Equal("étonner inversé s'en étonna-t-il", at("s'en étonna-t-il."), "« s'en étonna-t-il » : deux pronoms");
            t.Equal("dire inversé a-t-il dit", at("a-t-il dit."), "« a-t-il dit » : le temps composé");
            t.Equal("répondre nom avait répondu Maëlle", at("avait répondu Maëlle."), "« avait répondu Maëlle »");
            t.Equal("répéter inversé répète-t-il", at("répète-t-il."), "« répète-t-il » : le é qui s'ouvre au présent");
            t.Equal("songer inversé songeait-elle", at("songeait-elle."), "« songeait-elle » : le e après g");
            t.Equal("dire inversé dis-je", at("dis-je."), "« dis-je »");
            t.Equal("demander nom incertain demande Odalric", at("demande Odalric."), "« demande Odalric » : une incise possible, mais peut-être un impératif");
            t.Equal("non", at("fais-moi une place."), "« fais-moi une place » : un impératif, pas une incise");
            t.Equal("non", at("demande la permission."), "« demande la permission » : un impératif possible devant un nom commun");
            t.Equal("non", at("dis la vérité."), "« dis la vérité » : une première personne n'a pas de nom sujet");
            t.Equal("non", at("marcha-t-il."), "« marcha-t-il » : pas un verbe de parole");
            t.Equal("non", at("dit-il-même."), "un trait d'union de plus : pas un pronom sujet");
            t.Equal("non", at("le chat dormait."), "un déterminant sans verbe de parole");
            t.Equal("lance, lancent, lances, lancèrent, lancé, lança, lançai, lançaient, lançais, lançait",
                string.Join(", ", Incise.FormsOfLine("lancer\t-").ToArray()), "les formes fabriquées d'un verbe en -cer");
            t.Check(Incise.AnnouncesWith("ajouta") && Incise.AnnouncesWith("dit") && !Incise.AnnouncesWith("murmura") && !Incise.AnnouncesWith("dis"),
                "« ajouta », « dit » annoncent une réplique ; « murmura » non ; « dis » est une première personne");
        }

        // ------------------------------------------------------------ la dernière réplique

        private static void LastLine(Harness t)
        {
            Expect(t, DialogueQuote.Before, "derniere-replique", "«~Je descends au port,~» dit Odalric.",
                "norme « avant » : « …, dit Odalric. » est hors norme", "«~Je descends au port, dit Odalric.~»");
            Expect(t, DialogueQuote.Before, "rien", null,
                "norme « avant » : « …, » dit Odalric. est juste", "«~Je descends au port,~» dit Odalric.");
            Expect(t, DialogueQuote.After, "derniere-replique", "«~Je descends au port, dit Odalric.~»",
                "norme « après » : « …, » dit Odalric. est hors norme", "«~Je descends au port,~» dit Odalric.");
            Expect(t, DialogueQuote.After, "derniere-replique", "«~Je descends au port, dit Odalric.~»",
                "norme « après » : « … », dit Odalric. aussi, la virgule rentre", "«~Je descends au port~», dit Odalric.");
            Expect(t, DialogueQuote.After, "rien", null,
                "norme « après » : « …, dit Odalric. » est juste", "«~Je descends au port, dit Odalric.~»");
            Expect(t, DialogueQuote.None, "rien", null, "sans choix : la forme « après » ne se relève pas", "«~Je descends au port, dit Odalric.~»");
            Expect(t, DialogueQuote.None, "rien", null, "sans choix : la forme « avant » non plus", "«~Je descends au port,~» dit Odalric.");
            Expect(t, DialogueQuote.Before, "derniere-replique", "«~Tu viens ?~» demanda-t-elle en posant son panier.",
                "norme « avant » : après « ? », incise longue", "«~Tu viens ? demanda-t-elle en posant son panier.~»");
            Expect(t, DialogueQuote.Before, "derniere-replique", "«~Bonsoir. | — Bonsoir,~» répondit la meunière.",
                "norme « avant » : la dernière réplique d'un bloc à tirets", "«~Bonsoir.", "— Bonsoir, répondit la meunière.~»");
            Expect(t, DialogueQuote.After, "derniere-replique", "«~Bonsoir. | — Bonsoir, répondit la meunière.~»",
                "norme « après » : la même, dans l'autre sens", "«~Bonsoir.", "— Bonsoir,~» répondit la meunière.");
            Expect(t, DialogueQuote.After, "rien", null,
                "norme « après » : le récit continue après l'incise, on ne déplace rien", "«~Assez~», dit Odalric. Il se leva et quitta la salle.");
            Expect(t, DialogueQuote.After, "rien", null,
                "norme « après » : la réplique rouvre après l'incise", "«~Assez,~» dit Odalric, «~je n'irai pas.~»");
        }

        // ------------------------------------------------------------ les guillemets

        private static void Quotes(Harness t)
        {
            Expect(t, DialogueQuote.None, "guillemet-ouvert", "«~La marée monte.~» | Le vent tourna.",
                "un guillemet jamais fermé : le fermant se pose à la fin de la réplique", "«~La marée monte.", "Le vent tourna.");
            Expect(t, DialogueQuote.Before, "guillemet-ouvert", "«~La marée monte,~» dit le passeur. | Le vent tourna.",
                "…avant l'incise, à la norme « avant »", "«~La marée monte, dit le passeur.", "Le vent tourna.");
            Expect(t, DialogueQuote.After, "guillemet-ouvert", "«~La marée monte, dit le passeur.~» | Le vent tourna.",
                "…après l'incise, à la norme « après »", "«~La marée monte, dit le passeur.", "Le vent tourna.");
            Expect(t, DialogueQuote.None, "guillemet-ouvert", "«~Tu restes ? | — Non. | — Alors adieu.~» | Elle partit.",
                "un bloc à tirets jamais fermé : le fermant va à la dernière réplique", "«~Tu restes ?", "— Non.", "— Alors adieu.", "Elle partit.");
            Expect(t, DialogueQuote.None, "guillemet-ferme", "— Tu restes ? | — Non.",
                "un fermant sans ouvrant : il s'en va, avec son blanc", "— Tu restes ?", "— Non.~»");
            Expect(t, DialogueQuote.None, "guillemets-imbriques", "«~Il a crié «~au feu~» et il est sorti.~»",
                "des guillemets imbriqués mal fermés", "«~Il a crié «~au feu~» et il est sorti.");
            Expect(t, DialogueQuote.None, "guillemets-imbriques", "«~Il a crié “au feu et il est sorti.”~»",
                "un guillemet anglais ouvert dans une citation et jamais fermé", "«~Il a crié “au feu et il est sorti.~»");
            Expect(t, DialogueQuote.None, "rien", null, "des guillemets imbriqués bien fermés", "«~Il a crié «~au feu~» et il est sorti.~»");
            Expect(t, DialogueQuote.None, "guillemet-ouvert", "«~Tu restes ?~» | «~Non~», dit-elle.",
                "une réplique neuve après un guillemet oublié n'est pas un guillemet de suite", "«~Tu restes ?", "«~Non~», dit-elle.");
            Expect(t, DialogueQuote.None, "rien", null, "une citation sur trois paragraphes, guillemets de suite",
                "Elle lut la lettre : «~Cher Odalric,", "«~je ne reviendrai pas avant l'hiver.", "«~Garde la maison.~»");
            Expect(t, DialogueQuote.None, "rien", null, "une citation sur trois paragraphes, sans guillemets de suite",
                "Elle lut la lettre : «~Cher Odalric,", "je ne reviendrai pas avant l'hiver.", "Garde la maison.~»");
            // 30/12 : une lettre citée en entier dépasse douze paragraphes ; la borne passe à DialoguePass.QuoteReach.
            Expect(t, DialogueQuote.None, "rien", null, "une lettre citée sur quatorze paragraphes se referme",
                "Elle lut : «~Cher Odalric,", "un.", "deux.", "trois.", "quatre.", "cinq.", "six.", "sept.", "huit.", "neuf.", "dix.", "onze.", "douze.", "treize.~»");
            var endless = new List<string> { "Elle lut : «~Cher Odalric," };
            for (var i = 0; i < DialoguePass.QuoteReach; i++) endless.Add("encore une ligne.");
            endless.Add("fin.~»");
            Expect(t, DialogueQuote.None, "guillemet-ouvert, guillemet-ferme", null, "une citation qui ne se referme pas dans la borne : jamais fermée, et son fermant n'a plus d'ouvrant",
                endless.ToArray());
        }

        // ------------------------------------------------------------ la virgule

        private static void Commas(Harness t)
        {
            Expect(t, DialogueQuote.Before, "virgule-incise", "«~Je descends au port,~» dit Odalric.",
                "pas de virgule avant l'incise, norme « avant » : elle va dans le guillemet", "«~Je descends au port~» dit Odalric.");
            Expect(t, DialogueQuote.None, "virgule-incise", "«~Je descends au port~», dit Odalric.",
                "…sans choix : après le guillemet", "«~Je descends au port~» dit Odalric.");
            Expect(t, DialogueQuote.Before, "virgule-incise", "«~Je descends au port,~» dit Odalric.",
                "un point devant l'incise : une virgule", "«~Je descends au port.~» dit Odalric.");
            Expect(t, DialogueQuote.Before, "virgule-incise", "«~Je descends au port,~» dit-il.",
                "…et la capitale de l'incise tombe avec", "«~Je descends au port.~» Dit-il.");
            Expect(t, DialogueQuote.Before, "rien", null, "« ! » avant l'incise : pas de virgule à ajouter", "«~Descends !~» cria Odalric.");
            Expect(t, DialogueQuote.Before, "derniere-replique", "«~Descends,~» dit Odalric.",
                "norme « avant » : la virgule posée après le guillemet rentre dans la réplique", "«~Descends~», dit Odalric.");
            Expect(t, DialogueQuote.Before, "derniere-replique", "«~Descends !~» cria Odalric.",
                "…et après « ! », elle tombe", "«~Descends !~», cria Odalric.");
            Expect(t, DialogueQuote.None, "rien", null, "sans choix : la virgule après le guillemet est admise", "«~Descends~», dit Odalric.");
            Expect(t, DialogueQuote.None, "virgule-incise", "— Je descends au port, dit-il. | — Bien.",
                "dans une réplique au tiret : « … dit-il » sans virgule", "— Je descends au port dit-il.", "— Bien.");
            Expect(t, DialogueQuote.None, "rien", null, "une question à sujet inversé n'est pas une incise", "— Que dit-il ?", "— Rien.");
            Expect(t, DialogueQuote.None, "rien", null, "« Peut-être pensait-elle… » non plus", "— Peut-être pensait-elle à son frère.", "— Sans doute.");
            Expect(t, DialogueQuote.None, "rien", null, "« Ton frère répondit-il à la lettre ? » non plus", "— Ton frère répondit-il à la lettre ?", "— Jamais.");
        }

        // ------------------------------------------------------------ les deux-points

        private static void Colons(Harness t)
        {
            Expect(t, DialogueQuote.None, "deux-points", "Odalric répondit~: «~Je n'irai pas.~»",
                "un verbe de parole devant une réplique, sans deux-points", "Odalric répondit «~Je n'irai pas.~»");
            Expect(t, DialogueQuote.None, "deux-points", "Odalric répondit~: «~Je n'irai pas.~»",
                "…avec une virgule à la place", "Odalric répondit, «~Je n'irai pas.~»");
            Expect(t, DialogueQuote.None, "rien", null, "avec les deux-points", "Odalric répondit~: «~Je n'irai pas.~»");
            Expect(t, DialogueQuote.None, "deux-points", "Il se tourna vers la meunière~: «~Tu ne viens pas ?~»",
                "sans verbe de parole : une réplique entière après un mot appelle aussi les deux-points", "Il se tourna vers la meunière «~Tu ne viens pas ?~»");
            Expect(t, DialogueQuote.None, "rien", null, "un titre entre guillemets", "Elle fredonnait une chanson intitulée «~Marées~» en lavant le linge.");
            Expect(t, DialogueQuote.None, "rien", null, "un surnom entre guillemets", "Le passeur, que tout le port surnommait «~l'Ancien~», se taisait.");
            Expect(t, DialogueQuote.None, "rien", null, "un lieu-dit", "Ils habitaient au lieu-dit «~La Combe~» depuis toujours.");
            Expect(t, DialogueQuote.None, "rien", null, "un mot cité après « dit », sans ponctuation de parole", "Ce que le notaire dit «~Raisonnable~» ne l'était guère.");
            Expect(t, DialogueQuote.None, "deux-points", "Puis elle ajouta~: | — Tu ne reviendras pas.",
                "en fin de paragraphe, devant une réplique", "Puis elle ajouta", "— Tu ne reviendras pas.");
            Expect(t, DialogueQuote.None, "deux-points", "Puis elle ajouta~: | — Tu ne reviendras pas.",
                "…avec un point", "Puis elle ajouta.", "— Tu ne reviendras pas.");
            Expect(t, DialogueQuote.None, "rien", null, "un verbe qui n'annonce pas : « Elle soupira. » puis une réplique", "Elle soupira.", "— Tu ne reviendras pas.");
            Expect(t, DialogueQuote.None, "rien", null, "« ajouta » en fin de paragraphe, sans réplique derrière", "Puis elle ajouta.", "Le vent tourna.");
        }

        // ------------------------------------------------------------ le point final, le fermant posé trop tôt

        private static void Endings(Harness t)
        {
            Expect(t, DialogueQuote.None, "point-final", "Il répondit~: «~Je n'irai pas.~»",
                "une phrase entière annoncée par deux-points garde son point", "Il répondit~: «~Je n'irai pas~».");
            Expect(t, DialogueQuote.None, "point-final", "«~Je n'irai pas.~»",
                "…seule dans son paragraphe aussi", "«~Je n'irai pas~».");
            Expect(t, DialogueQuote.None, "point-final", "«~Je n'irai pas !~» Il sortit.",
                "une ponctuation finale dans le guillemet, un point de trop après", "«~Je n'irai pas !~». Il sortit.");
            Expect(t, DialogueQuote.None, "point-final", "«~Tu restes ? | — Non. | — Alors adieu.~»",
                "le point final de la dernière réplique d'un bloc", "«~Tu restes ?", "— Non.", "— Alors adieu~».");
            Expect(t, DialogueQuote.None, "rien", null, "un surnom en fin de phrase garde son point dehors", "Tout le port l'appelait «~l'Ancien~».");
            Expect(t, DialogueQuote.None, "rien", null, "un titre à capitale, en cours de phrase", "Elle chantait «~Marées du soir~».");
            Expect(t, DialogueQuote.None, "guillemet-tot", "«~Tu restes ? | — Non. | — Alors adieu.",
                "un fermant posé avant la fin du dialogue : il s'en va", "«~Tu restes ?~»", "— Non.", "— Alors adieu.");
            Expect(t, DialogueQuote.None, "rien", null, "un dialogue aux guillemets seuls, réplique par réplique", "«~Tu restes ?~»", "«~Non.~»");
            t.Equal("rien", Rules(DialogueProof.Analyze(new[] { N("«~Tu restes ?~»"), "— Non.", "— Alors adieu." }, new TypographyOptions { DialogueOpen = "cadratin" }, DialogueQuote.None)),
                "à la norme du tiret, un guillemet fermé avant les tirets ne se relève pas");
        }

        // ------------------------------------------------------------ la capitale d'incise

        private static void Capitals(Harness t)
        {
            Expect(t, DialogueQuote.None, "capitale-incise", "— Jamais ! ricana-t-il. | — Jamais.",
                "une capitale en tête d'incise après « ! »", "— Jamais ! Ricana-t-il.", "— Jamais.");
            Expect(t, DialogueQuote.None, "capitale-incise", "— Tu viens ? s'impatienta-t-elle. | — Oui.",
                "…après « ? », avec un pronom réfléchi", "— Tu viens ? S'impatienta-t-elle.", "— Oui.");
            Expect(t, DialogueQuote.None, "capitale-incise", "«~Assez…~» soupira le passeur.",
                "…après « … » et le guillemet fermant", "«~Assez…~» Soupira le passeur.");
            Expect(t, DialogueQuote.None, "rien", null, "une phrase neuve après « ! » : pas une incise", "— Jamais ! Il sortit en claquant la porte.", "— Bien.");
            Expect(t, DialogueQuote.None, "rien", null, "un impératif après « ! »", "— Attends ! Demande la permission.", "— À qui ?");
            Expect(t, DialogueQuote.None, "rien", null, "une question après « ! »", "— Assez ! Dit-il seulement la vérité ?", "— Jamais.");
            Expect(t, DialogueQuote.None, "rien", null, "une incise sans capitale", "— Jamais ! ricana-t-il.", "— Jamais.");
        }

        // ------------------------------------------------------------ ce qui est juste

        private static void RightAsWritten(Harness t)
        {
            Expect(t, DialogueQuote.Before, "rien", null, "la réplique qui reprend après l'incise", "«~Donne-la-moi, dit-elle. Tout de suite.~»");
            Expect(t, DialogueQuote.After, "rien", null, "…à la norme « après » aussi", "«~Donne-la-moi, dit-elle. Tout de suite.~»");
            // 30/12, sur un roman entier : la virgule aussi fait reprendre la parole, le pronom d'un verbe
            // pronominal n'est pas la fin de la réplique, l'épigraphe signée n'est pas un dialogue.
            Expect(t, DialogueQuote.Before, "rien", null, "la parole reprend après une virgule", "«~Messieurs, dit-il à l'équipage, demain on lève l'ancre !~»");
            Expect(t, DialogueQuote.Before, "rien", null, "« se résigna-t-il » : pas de virgule après « se »", "«~Bien, se résigna-t-il. Je descends au port.~»");
            Expect(t, DialogueQuote.Before, "rien", null, "une parole citée dans la phrase du narrateur", "Il lança un «~Bonsoir !~» sonore.");
            Expect(t, DialogueQuote.Before, "rien", null, "une épigraphe et sa signature", "«~La mer rend toujours ce qu'elle prend.~»", "— Odalric Vannier, Les Marées");
            Expect(t, DialogueQuote.Before, "rien", null, "l'impératif n'est pas une incise", "«~Attends, fais-moi une place.~»");
            Expect(t, DialogueQuote.Before, "rien", null, "un dialogue au tiret seul", "— Tu restes ?", "— Non, répondit-elle.", "— Alors adieu.");
            Expect(t, DialogueQuote.Before, "rien", null, "un dialogue au demi-cadratin", "– Tu restes ?", "– Non, répondit-elle.");
            Expect(t, DialogueQuote.Before, "rien", null, "un dialogue aux guillemets seuls", "«~Tu restes ?~»", "«~Non.~»");
            Expect(t, DialogueQuote.Before, "rien", null, "un bloc ouvert, repris au tiret, fermé à la norme",
                "«~Tu restes ?", "— Non, répondit-elle.", "— Alors adieu,~» dit Odalric.");
            Expect(t, DialogueQuote.Before, "rien", null, "un dialogue interrompu par un paragraphe de récit",
                "«~Tu restes ?~»", "Elle regarda la mer.", "«~Non,~» dit-elle enfin.");
            Expect(t, DialogueQuote.Before, "rien", null, "une incise longue, avec une virgule et une relative",
                "«~Tu restes ?~» demanda le passeur, qui n'avait pas levé les yeux de son filet.");
            Expect(t, DialogueQuote.Before, "rien", null, "du récit sans dialogue", "Le vent tourna. La marée, dit-on, ne pardonne rien.");
        }

        // ------------------------------------------------------------ la passe

        private static string Passed(DialogueQuote norm, TypographyOptions options, params string[] lines)
        {
            var document = TextDocument.FromPlainText(N(string.Join("\n", lines)));
            var result = DialoguePass.Run(document, options, norm);
            var texts = new List<string>();
            foreach (var paragraph in result.Paragraphs) texts.Add(PivotEdit.FlatText(paragraph));
            return string.Join("\n", texts.ToArray());
        }

        private static void Pass(Harness t)
        {
            var french = new TypographyOptions();
            var dashes = new TypographyOptions { DialogueOpen = "cadratin" };
            var half = new TypographyOptions { DialogueOpen = "demi", DialogueReprise = "demi" };
            var samples = new[]
            {
                new[] { "— Tu restes ?", "— Non, répondit-elle.", "— Alors adieu, dit Odalric." },
                new[] { "«~Tu restes ?~»", "«~Non~» répondit-elle.", "«~Alors adieu.~» Dit Odalric." },
                new[] { "«~Tu restes ? Demanda-t-il.", "— Non.", "Elle regarda la mer.", "«~Jamais, dit-elle enfin.~»" },
                new[] { "Odalric répondit «~Je n'irai pas.~»", "Puis il ajouta", "— Ni demain." },
                new[] { "– Tu restes ?", "– Non ! Ricana-t-elle.", "Le vent tourna." },
                new[] { "«~La marée monte dit le passeur.", "— Alors partons.~»" }
            };
            foreach (var norm in new[] { DialogueQuote.Before, DialogueQuote.After })
                foreach (var options in new[] { french, dashes, half })
                    foreach (var sample in samples)
                    {
                        var label = "norme « " + (norm == DialogueQuote.Before ? "avant" : "après") + " », ouverture « " + options.DialogueOpen + " », « " + Show(sample[0]) + " »";
                        var once = Passed(norm, options, sample);
                        var left = DialogueProof.Analyze(once.Split('\n'), options, norm);
                        t.Equal("rien", Rules(left), label + " : la passe puis le vérificateur, zéro alerte (" + Show(once.Replace("\n", " | ")) + ")");
                        t.Equal(Show(once), Show(Passed(norm, options, once.Split('\n'))), label + " : la passe une seconde fois ne change rien");
                    }
            t.Equal("«~Tu restes ?\n— Non, répondit-elle.\n— Alors adieu,~» dit Odalric.",
                Show(Passed(DialogueQuote.Before, french, "— Tu restes ?", "— Non, répondit-elle.", "— Alors adieu, dit Odalric.")),
                "norme « avant » : la passe ferme le guillemet avant l'incise de la dernière réplique");
            t.Equal("«~Tu restes ?\n— Non, répondit-elle.\n— Alors adieu, dit Odalric.~»",
                Show(Passed(DialogueQuote.After, french, "— Tu restes ?", "— Non, répondit-elle.", "— Alors adieu, dit Odalric.")),
                "norme « après » : après l'incise");
            t.Equal(Show(Passed(DialogueQuote.After, french, "— Tu restes ?", "— Non, répondit-elle.", "— Alors adieu, dit Odalric.")),
                Show(PlainPass(french, "— Tu restes ?", "— Non, répondit-elle.", "— Alors adieu, dit Odalric.")),
                "sans choix de l'auteur, la passe fait ce qu'elle faisait");
            t.Equal("«~Jamais ! Ricana-t-il.~»", Show(PlainPass(french, "— Jamais ! Ricana-t-il.")),
                "…et n'applique aucune correction du vérificateur");
        }

        private static string PlainPass(TypographyOptions options, params string[] lines)
        {
            var document = TextDocument.FromPlainText(N(string.Join("\n", lines)));
            var result = DialoguePass.Run(document, options);
            var texts = new List<string>();
            foreach (var paragraph in result.Paragraphs) texts.Add(PivotEdit.FlatText(paragraph));
            return string.Join("\n", texts.ToArray());
        }

        // ------------------------------------------------------------ les blocs

        private static void Blocks(Harness t)
        {
            var blocks = DialoguePass.Blocks(new[] { N("«~Tu restes ?"), "— Non.", "Elle partit.", "Le vent tourna.", N("«~Adieu.~»") });
            t.Equal(2, blocks.Count, "un guillemet oublié n'avale plus le récit qui suit : deux blocs");
            t.Equal(2, blocks.Count > 0 ? blocks[0].Count : 0, "…le premier s'arrête à sa dernière réplique");
            blocks = DialoguePass.Blocks(new[] { N("«~Elle chantait :"), "la mer est haute,", N("le vent se lève.~»"), "Il écoutait." });
            t.Equal(1, blocks.Count, "une citation qui se referme garde ses paragraphes");
            t.Equal(3, blocks.Count > 0 ? blocks[0].Count : 0, "…tous les trois");
            var checker = new DialogueProofChecker { Norm = DialogueQuote.Before };
            var findings = checker.Check(TextDocument.FromPlainText(N("«~Je descends au port, dit Odalric.~»")), null);
            t.Check(findings.Count == 1 && findings[0].RuleId == DialogueProof.RuleLast && findings[0].Suggestions.Count == 1
                && ProofProfile.FamilyOf(findings[0]) == ProofFamily.Dialogue, "le vérificateur rend l'alerte, sa correction unique, dans la famille des dialogues");
            foreach (var rule in DialogueProof.Rules)
                t.Check(DialogueProof.Label(rule) != null && Bench.HomeRules.Contains(rule), "la règle « " + rule + " » a un nom et figure au banc");
        }
    }
}
