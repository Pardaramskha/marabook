using System;
using System.Collections.Generic;
using Marabook.Correction;
using Marabook.Model;

namespace Marabook.Tests
{
    /// <summary>C118 — les locutions et les petits signes (2.2.0, lot 4) : le format de dict/locutions-fr.tsv,
    /// la recherche, les cinq règles de signes, « une faute, une alerte ». Toutes les phrases sont inventées.</summary>
    public static class LocutionsTests
    {
        public static void Run(Harness t)
        {
            t.Suite("C118 — locutions et petits signes : fichier, variantes, exceptions, signes (2.2.0)");
            Format(t);
            Shipped(t);
            Dressing(t);
            Exceptions(t);
            Euphonic(t);
            Doubled(t);
            Hyphens(t);
            YesNo(t);
            Checker(t);
            Vocatives(t);
            StyleLevel(t);
            OneFaultOneAlert(t);
            Speed(t);
        }

        /// <summary>Ni le lancement ni la frappe ne ralentissent : la lecture du fichier, puis un paragraphe
        /// de roman (six cents signes) relu mille fois.</summary>
        private static void Speed(Harness t)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var list = Locutions.Parse(System.IO.File.ReadAllLines(Locutions.DataPath, System.Text.Encoding.UTF8));
            var load = watch.ElapsedMilliseconds;
            var sentence = "Elle traversa la cour sans se presser, salua le boulanger d'un signe et poussa la grille du jardin. ";
            var paragraph = sentence + sentence + sentence + sentence + sentence + sentence;
            var checker = new LocutionChecker { List = list };
            var block = new TextParagraph();
            block.Runs.Add(new TextRun { Text = paragraph });
            checker.CheckParagraph(block, new StyleSheet()); // la première passe paie la préparation des motifs
            var first = watch.ElapsedMilliseconds - load;
            watch.Restart();
            var found = 0;
            for (var i = 0; i < 1000; i++) found += checker.CheckParagraph(block, new StyleSheet()).Count;
            var each = watch.Elapsed.TotalMilliseconds / 1000.0;
            t.Info("locutions : fichier lu en " + load + " ms, première passe " + first + " ms, puis "
                + each.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " ms par paragraphe de " + paragraph.Length + " signes");
            t.Equal(0, found, "un paragraphe sans faute ne relève rien");
            t.Check(load < 400 && each < 2.0, "le fichier se lit en moins de 400 ms et un paragraphe se relit en moins de 2 ms");
        }

        private static Locutions Small(params string[] lines) { return Locutions.Parse(lines); }

        private static string Fixed(Locutions list, string text)
        {
            var findings = list.Find(text);
            findings.Sort(delegate(Finding a, Finding b) { return b.Start.CompareTo(a.Start); });
            foreach (var finding in findings)
                text = text.Substring(0, finding.Start) + finding.Suggestions[0] + text.Substring(finding.End);
            return text;
        }

        private static string Signs(string text)
        {
            var names = new List<string>();
            foreach (var finding in SmallSigns.Find(text)) names.Add(finding.RuleId.Substring("signe-".Length));
            return names.Count == 0 ? "rien" : string.Join(", ", names.ToArray());
        }

        private static string SignFixed(string text)
        {
            var findings = SmallSigns.Find(text);
            for (var i = findings.Count - 1; i >= 0; i--)
                text = text.Substring(0, findings[i].Start) + findings[i].Suggestions[0] + text.Substring(findings[i].End);
            return text;
        }

        private static void Format(Harness t)
        {
            var list = Small(
                "# un commentaire",
                "",
                "nez-à-nez\tnez à nez\tSans traits d'union.",
                "hoch* de la tête\t{1} la tête\tSans « de ».\t\tfaute",
                "une ligne sans tabulation",
                "malgré que\tbien que\tCritiqué.\t\tà vérifier",
                "truc\tmachin\t\t\tgravissime",
                "mot seul\t{3} ailleurs",
                "\tforme juste seule");
            t.Equal(3, list.Entries.Count, "trois lignes lisibles sur sept : les lignes abîmées sont ignorées");
            t.Equal(4, list.Errors.Count, "et chacune est signalée");
            t.Check(list.Errors[0].StartsWith("ligne 5 :", StringComparison.Ordinal), "l'erreur dit sa ligne (" + list.Errors[0] + ")");
            t.Check(list.Errors[1].IndexOf("gravissime", StringComparison.Ordinal) > 0, "un niveau inconnu est nommé (" + list.Errors[1] + ")");
            t.Check(list.Errors[2].IndexOf("{3}", StringComparison.Ordinal) > 0, "un rang qui ne désigne rien est nommé (" + list.Errors[2] + ")");
            t.Equal("locution-nez-a-nez", list.Entries[0].Id, "l'identifiant se tire de la forme juste, sans accents");
            t.Equal("locution-la-tete", list.Entries[1].Id, "le rang « {1} » n'entre pas dans l'identifiant");
            t.Equal("locution-palli-a", Small("palli* à\t{1}").Entries[0].Id, "une forme juste faite de rangs seuls : le nom vient de la forme fautive");
            var head = Small("^ et bien,\teh {2}\tInterjection.");
            t.Equal("Eh bien, partons. — Eh bien, soit.", Fixed(head, "Et bien, partons. — Et bien, soit."), "« ^ » : en tête de phrase ou de réplique");
            t.Equal("Il mange vite et bien, puis il sort.", Fixed(head, "Il mange vite et bien, puis il sort."), "ailleurs : rien");
            var twice = Small("toute à l'heure\ttout à l'heure", "à toute\tà tout");
            t.Equal(1, twice.Find("Je passe à toute à l'heure.").Count, "deux lignes sur le même passage : une seule alerte");
            t.Check(!list.Entries[0].Doubtful && list.Entries[2].Doubtful, "le niveau « à vérifier » est lu");
            t.Equal("Elle hochait la tête.", Fixed(list, "Elle hochait de la tête."), "« hoch* » : le verbe garde sa conjugaison");
            t.Equal("Ils hochèrent la tête.", Fixed(list, "Ils hochèrent de la tête."), "à toute personne");
            t.Equal("Il hocha lentement de la tête.", Fixed(list, "Il hocha lentement de la tête."), "un mot intercalé : la forme n'est plus celle du fichier, rien");
            t.Equal(0, Small().Find("Un texte quelconque.").Count, "une liste vide ne relève rien");
            t.Equal(0, list.Find("").Count, "un paragraphe vide ne relève rien");
        }

        /// <summary>Le fichier livré : lisible en entier, chaque règle a son nom.</summary>
        private static void Shipped(Harness t)
        {
            var list = Locutions.Default;
            t.Check(list.Entries.Count >= 100, "dict/locutions-fr.tsv : au moins cent entrées (" + list.Entries.Count + ")");
            t.Equal(0, list.Errors.Count, "aucune ligne abîmée dans le fichier livré" + (list.Errors.Count > 0 ? " (" + list.Errors[0] + ")" : ""));
            var unnamed = 0;
            foreach (var entry in list.Entries)
                if (entry.Why.Length == 0 || Locutions.RuleLabel(entry.Id) == null) unnamed++;
            t.Equal(0, unnamed, "chaque entrée porte une explication et un nom");
            t.Equal("Mot de liaison doublé", Locutions.RuleLabel(SmallSigns.RuleDoubled), "les petits signes ont un nom");
            t.Check(Locutions.RuleLabel("g3__gn_les_1m") == null, "une règle d'ailleurs n'a pas de nom ici");
            t.Equal(ProofFamily.Locutions, ProofProfile.FamilyOf(new Finding { RuleId = "locution-nez-a-nez", Category = FindingCategory.Grammar }), "une locution va à sa famille");
            t.Equal(ProofFamily.Locutions, ProofProfile.FamilyOf(new Finding { RuleId = SmallSigns.RuleHyphen, Category = FindingCategory.Grammar }), "un petit signe aussi");
        }

        private static void Dressing(Harness t)
        {
            var list = Locutions.Default;
            t.Equal("Nez à nez avec le facteur.", Fixed(list, "Nez-à-nez avec le facteur."), "la capitale initiale est rendue");
            t.Equal("NEZ À NEZ AVEC LE FACTEUR.", Fixed(list, "NEZ-À-NEZ AVEC LE FACTEUR."), "tout en capitales");
            t.Equal("Le chiffre d\u2019affaires monte.", Fixed(list, "Le chiffre d\u2019affaire monte."), "l'apostrophe courbe est rendue");
            t.Equal("Le chiffre d'affaires monte.", Fixed(list, "Le chiffre d'affaire monte."), "l'apostrophe droite aussi");
            t.Equal("Elle hocha la tête.", Fixed(list, "Elle hocha de\u00A0la tête."), "une espace insécable vaut une espace");
            t.Equal("Elle hocha la tête.", Fixed(list, "Elle hocha  de la  tête."), "deux espaces aussi");
            t.Equal("De temps à autre, il neige.", Fixed(list, "De temps à autres, il neige."), "en tête de phrase");
            t.Equal("Je viendrai s'il fait beau.", Fixed(list, "Je viendrai si il fait beau."), "« si il » → « s'il »");
            t.Equal("Un silence s'ensuivit.", Fixed(list, "Un silence s'en suivit."), "un rang collé : « s'en{2} »");
            t.Equal("Il resta à mi-chemin.", Fixed(list, "Il resta à mi chemin."), "« à mi-{3} »");
            t.Equal("Il pleuvait ce soir-là.", Fixed(list, "Il pleuvait ce soir là."), "« ce soir-là »");
            t.Equal(0, list.Find("Ils se retrouvèrent nez à nez.").Count, "la forme juste ne relève rien");
            t.Equal(0, list.Find("Le chanteur a de la voix et du coffre.").Count, "des mots voisins ne relèvent rien");
            var finding = list.Find("Elle hocha de la tête.")[0];
            t.Check(finding.Suggestions.Count == 1 && finding.Detail.Length > 0 && finding.Message.Length > 0,
                "une alerte de locution porte une correction exacte et son explication");
            t.Equal("locutions", finding.CheckerId, "elle dit son vérificateur");
        }

        private static void Exceptions(Harness t)
        {
            var list = Locutions.Default;
            t.Equal(1, list.Find("Il monta les marches quatre par quatre.").Count, "« quatre par quatre » après « monter »");
            t.Equal(1, list.Find("Elle dévalait l'escalier quatre par quatre.").Count, "après « dévaler »");
            t.Equal(0, list.Find("Les soldats avançaient quatre par quatre.").Count, "sans verbe d'escalier : rien");
            t.Equal(0, list.Find("Il monta. Les élèves se rangèrent quatre par quatre.").Count, "le verbe d'une autre phrase ne compte pas");
            t.Equal(1, list.Find("Elle lisait d'avantage que lui.").Count, "« d'avantage que »");
            t.Equal(0, list.Find("Il n'y a pas d'avantage en nature.").Count, "« pas d'avantage en » : un vrai avantage");
            t.Equal(0, list.Find("C'est autant pour moi que pour toi.").Count, "« autant pour moi que pour toi » est juste");
            var doubtful = list.Find("Autant pour moi, je me suis trompé.");
            t.Check(doubtful.Count == 1 && doubtful[0].Doubtful, "« autant pour moi » : relevé, mais douteux");
            var profile = ProofProfile.Roman();
            t.Equal(ProofLevel.Verify, profile.LevelOf(doubtful[0]), "une locution discutée n'est jamais une « Faute »");
            t.Equal(ProofLevel.Fault, profile.LevelOf(list.Find("Elle hocha de la tête.")[0]), "une locution nette en est une");
            t.Equal(0, list.Find("Cela peut être long.").Count, "« peut être » seul n'est pas corrigé à l'aveugle");
            t.Equal(1, list.Find("C'est peut être trop tard.").Count, "« c'est peut être » l'est");
        }

        private static void Euphonic(Harness t)
        {
            t.Equal("— Où ? demanda-t-elle.", SignFixed("— Où ? demanda-telle."), "« demanda-telle »");
            t.Equal("— Où ? demanda-t-il.", SignFixed("— Où ? demanda-til."), "« demanda-til »");
            t.Equal("— Non, fit-il.", SignFixed("— Non, fit-t-il."), "« fit-t-il » : pas de t après un t");
            t.Equal("Que prend-elle ?", SignFixed("Que prend-t-elle ?"), "« prend-t-elle » : pas de t après un d");
            t.Equal("Où va-t-il ?", SignFixed("Où va-il ?"), "le t oublié");
            t.Equal("A-t-on sonné ?", SignFixed("A-on sonné ?"), "en tête de phrase");
            t.Equal("Y a-t-il du pain ?", SignFixed("Y a t'il du pain ?"), "« a t'il »");
            t.Equal("Y a-t-il du pain ?", SignFixed("Y a-t'il du pain ?"), "« a-t'il »");
            t.Equal("Y a-t-il du pain ?", SignFixed("Y a t-il du pain ?"), "« a t-il »");
            t.Equal("OÙ VA-T-IL ?", SignFixed("OÙ VA-TIL ?"), "tout en capitales");
            t.Equal("rien", Signs("Demanda-t-elle enfin son chemin ?"), "la forme juste");
            t.Equal("rien", Signs("Va-t'en, dit-elle."), "« va-t'en »");
            t.Equal("rien", Signs("Entre-elles, rien ne se disait."), "« entre » n'est pas un verbe ici");
            t.Equal("rien", Signs("Le chef-d'œuvre est celle-là."), "des composés sans rapport");
            t.Equal("rien", Signs("Dit-il vrai ? Répond-elle ? Vient-on ?"), "verbe fini par t ou d : pas de t");
        }

        private static void Doubled(Harness t)
        {
            t.Equal("Elle rit lorsqu'il entra.", SignFixed("Elle rit lorsque lorsqu'il entra."), "« lorsque lorsqu'il »");
            t.Equal("Lorsqu\u2019il entra, elle rit.", SignFixed("Lorsque lorsqu\u2019il entra, elle rit."), "en tête, apostrophe courbe");
            t.Equal("Je sais qu'elle dort.", SignFixed("Je sais que qu'elle dort."), "« que qu' »");
            t.Equal("Il vient d'un village.", SignFixed("Il vient de d'un village."), "« de d' »");
            t.Equal("Je n'ai rien vu.", SignFixed("Je ne n'ai rien vu."), "« ne n' »");
            t.Equal("Je viendrai s'il pleut.", SignFixed("Je viendrai si s'il pleut."), "« si s'il »");
            t.Equal("rien", Signs("Nous nous verrons demain. Vous vous trompez."), "« nous nous », « vous vous »");
            t.Equal("rien", Signs("Il faut faire faire un devis."), "« faire faire »");
            t.Equal("rien", Signs("— Bof bof, répondit-elle."), "« bof bof »");
            t.Equal("rien", Signs("Le livre de d'Alembert est là."), "un nom à particule");
            t.Equal("rien", Signs("Ce que j'aime, c'est qu'il rit."), "« que j' » : deux mots différents");
        }

        private static void Hyphens(Harness t)
        {
            t.Equal("Quand pars-tu ?", SignFixed("Quand pars tu ?"), "« pars tu ? »");
            t.Equal("Que veux-tu de plus ?", SignFixed("Que veux tu de plus ?"), "« veux tu »");
            t.Equal("Que fait-il là ?", SignFixed("Que fait il là ?"), "« fait il »");
            t.Equal("Où vont-elles ?", SignFixed("Où vont elles ?"), "« vont elles »");
            t.Equal("rien", Signs("Si tu pars tu verras."), "sans question : rien");
            t.Equal("rien", Signs("Si tu pars tu le regretteras, non ?"), "le sujet déjà dit, même dans une question");
            t.Equal("rien", Signs("Puis tu reviendras ?"), "« puis » n'est pas un verbe");
            t.Equal("rien", Signs("Mais il dort ?"), "« mais » non plus");
            t.Equal("rien", Signs("Le chat dort. Tu viens ?"), "une autre phrase");
            t.Equal("Sers-toi.", SignFixed("Sers toi."), "« sers toi »");
            t.Equal("Allez, assieds-toi.", SignFixed("Allez, assieds toi."), "après une virgule");
            t.Equal("Écoute-moi bien.", SignFixed("Écoute moi bien."), "« écoute moi »");
            t.Equal("Voulez-vous du thé ?", SignFixed("Voulez vous du thé ?"), "« voulez vous »");
            t.Equal("Et taisez-vous.", SignFixed("Et taisez vous."), "après « et »");
            t.Equal("Allons-nous dîner ?", SignFixed("Allons nous dîner ?"), "« allons nous »");
            t.Equal("rien", Signs("Entre toi et moi, tout va bien."), "« entre toi et moi »");
            t.Equal("rien", Signs("Comme toi, je reste."), "« comme toi »");
            t.Equal("rien", Signs("Il pense à toi."), "au milieu d'une proposition");
            t.Equal("rien", Signs("Vous prenez vous-même le train."), "« vous-même » : déjà un trait d'union");
            t.Equal("Est-ce que tu viens ?", SignFixed("Est ce que tu viens ?"), "« est ce que »");
            t.Equal("Qu'est-ce que tu dis ?", SignFixed("Qu'est ce que tu dis ?"), "« qu'est ce que »");
            t.Equal("C'est ce que je dis.", SignFixed("C'est-ce que je dis."), "« c'est-ce que »");
            t.Equal("rien", Signs("C'est ce que je dis."), "« c'est ce que » : juste");
            t.Equal("rien", Signs("Qu'est-ce que c'est ?"), "« qu'est-ce que » : juste");
            t.Equal("rien", Signs("Tout est ce qu'il doit être."), "« est ce qu' » après un sujet");
        }

        private static void YesNo(Harness t)
        {
            t.Equal("— Oui, je viens.", SignFixed("— Oui je viens."), "« — Oui je viens »");
            t.Equal("— Non, elle dort.", SignFixed("— Non elle dort."), "« — Non elle dort »");
            t.Equal("« Oui, c'est moi. »", SignFixed("« Oui c'est moi. »"), "entre guillemets");
            t.Equal("rien", Signs("— Oui, je viens."), "la virgule y est");
            t.Equal("rien", Signs("— Oui."), "seul");
            t.Equal("rien", Signs("— Non merci."), "« non merci »");
            t.Equal("rien", Signs("— Non pas que je doute."), "« non pas »");
            t.Equal("rien", Signs("— Oui ou non ?"), "« oui ou non »");
            t.Equal("rien", Signs("— Si tu veux."), "« si » ouvre une condition : jamais");
            t.Equal("rien", Signs("Oui je viens."), "hors réplique : rien");
            t.Equal("rien", Signs("— Je crois que oui je viens."), "pas en tête : rien");
        }

        private static TextDocument Doc(params string[] lines)
        {
            var document = new TextDocument();
            document.Paragraphs.Clear();
            foreach (var line in lines)
            {
                var paragraph = new TextParagraph();
                paragraph.Runs.Add(new TextRun { Text = line });
                document.Paragraphs.Add(paragraph);
            }
            return document;
        }

        /// <summary>Le niveau « style » et l'exception « hors-dialogue » (30/12).</summary>
        private static void StyleLevel(Harness t)
        {
            var list = Locutions.Default;
            var found = list.Find("Il lui lança un regard concerné.");
            t.Check(found.Count == 1 && found[0].RuleId == "tour-inquiet" && found[0].Category == FindingCategory.Style && found[0].Severity == FindingSeverity.Hint,
                "un calque est une alerte de style, sous une règle « tour-… »");
            t.Check(found.Count == 1 && ProofProfile.FamilyOf(found[0]) == ProofFamily.StyleMarks && new ProofProfile().LevelOf(found[0]) == ProofLevel.Style,
                "…dans la famille du style, jamais en Faute");
            t.Check(Locutions.RuleLabel("tour-inquiet") != null, "…et elle a un nom");
            t.Equal(1, list.Find("Il avait quitté le port il y a dix ans de cela.").Count, "« il y a dix ans de cela » dans le récit");
            t.Equal(0, list.Find("— Je l'ai vu il y a dix ans de cela.").Count, "…pas dans une réplique au tiret");
            t.Equal(0, list.Find("Elle dit : «\u00A0Je l'ai vu il y a dix ans de cela.\u00A0»").Count, "…ni entre guillemets");
            t.Equal(1, list.Find("«\u00A0Viens\u00A0», dit-elle. Il était parti il y a dix ans de cela.").Count, "…mais après le guillemet fermant, oui");
            var odd = Locutions.Parse(new[] { "chat perché\tchat-perché\tExemple.\t\tbizarre" });
            t.Check(odd.Entries.Count == 0 && odd.Errors.Count == 1 && odd.Errors[0].Contains("style"), "un niveau inconnu est refusé, et le message nomme les trois niveaux");
        }

        /// <summary>La virgule d'apostrophe (30/12) : vingt phrases justes d'abord, puis les fautives.</summary>
        private static void Vocatives(Harness t)
        {
            var names = RepetitionChecker.NameSet(new[] { "Marthe", "Odalric Vannier", "la Capitainerie" });
            var right = new[]
            {
                "— Désolée, Marthe.", "— C'est pas Marthe qui l'a dit.", "— Merci Marthe pour le pain.", "— Regarde Marthe !", "— Écoute Odalric, il a raison.",
                "— Pardon, Odalric, je sors.", "— Allez, ma grande !", "Désolée Marthe sortit sans un mot.", "Il dit merci Marthe.", "— Bonjour madame.",
                "— Merci Fulbert.", "— J'ai vu Marthe.", "— Dis-le à Odalric.", "— Bien sûr que Marthe viendra.", "— Tiens, voilà Odalric.",
                "— Allez mon garçon de course au port.", "— Merci, Odalric Vannier.", "— Marthe, pardon.", "— Non Marthe ne viendra pas.", "— Bonsoir à Marthe.",
                "— Si Marthe, Odalric ou un autre vient, préviens-moi.", "— Tu n'as pas envie de revoir Marthe, je me trompe ?", "— Il fait nuit Marthe, rentre."
            };
            var wrongRight = 0;
            foreach (var text in right)
                if (SmallSigns.Find(text, names).Exists(delegate(Finding f) { return f.RuleId == SmallSigns.RuleVocative; })) { wrongRight++; t.Check(false, "phrase juste relevée : " + text); }
            t.Equal(0, wrongRight, "vingt phrases justes : aucune virgule d'apostrophe réclamée");
            t.Equal("— Désolée, Marthe.", FixSigns("— Désolée Marthe.", names), "après un mot de politesse, devant la fin de la réplique");
            t.Equal("— Pardon, Odalric, je sors.", FixSigns("— Pardon Odalric, je sors.", names), "…devant une virgule");
            t.Equal("— Allez, ma grande !", FixSigns("— Allez ma grande !", names), "« ma grande » : une apostrophe sans nom propre");
            t.Equal("« Merci, Odalric Vannier ! » dit-elle.", FixSigns("« Merci Odalric Vannier ! » dit-elle.", names), "entre guillemets, un nom en deux mots");
            t.Equal("— Oui, merci, Marthe.", FixSigns("— Oui, merci Marthe.", names), "après une virgule");
            t.Equal("— Au revoir, Marthe.", FixSigns("— Au revoir Marthe.", names), "« au revoir »");
            t.Equal("— Désolée Marthe.", FixSigns("— Désolée Marthe.", null), "sans les noms du projet, rien");
            var doubt = SmallSigns.Find("— Désolée Marthe.", names);
            t.Check(doubt.Count == 1 && doubt[0].Doubtful && new ProofProfile().LevelOf(doubt[0]) == ProofLevel.Verify, "la règle est « à vérifier », jamais une faute d'office");
            t.Equal("Virgule avant le nom de la personne à qui l'on parle", Locutions.RuleLabel(SmallSigns.RuleVocative), "la règle a un nom");
        }

        private static string FixSigns(string text, ICollection<string> names)
        {
            var findings = SmallSigns.Find(text, names);
            for (var i = findings.Count - 1; i >= 0; i--)
                text = text.Substring(0, findings[i].Start) + findings[i].Suggestions[0] + text.Substring(findings[i].Start + findings[i].Length);
            return text;
        }

        private static void Checker(Harness t)
        {
            var checker = new LocutionChecker();
            t.Equal(CheckerScope.ParagraphLocal, checker.Scope, "le vérificateur travaille par paragraphe, sous le cache du pilote");
            var host = new CheckerHost();
            host.Add(checker);
            var document = Doc("Elle hocha de la tête. Où va-il ?", "Rien à dire ici.");
            var findings = host.Run(document, new StyleSheet());
            t.Equal(2, findings.Count, "une locution et un petit signe dans le même paragraphe");
            t.Check(findings[0].RuleId == "locution-la-tete" && findings[1].RuleId == SmallSigns.RuleEuphonic, "dans l'ordre du texte");

            // Une locution coupée par un changement de style : deux segments, une seule alerte, à la bonne place.
            var split = new TextDocument();
            split.Paragraphs.Clear();
            var cut = new TextParagraph();
            cut.Runs.Add(new TextRun { Text = "Elle hocha de " });
            cut.Runs.Add(new TextRun { Text = "la tête", Bold = true });
            cut.Runs.Add(new TextRun { Text = " sans un mot." });
            split.Paragraphs.Add(cut);
            var across = host.Run(split, new StyleSheet());
            t.Check(across.Count == 1 && across[0].Start == 5 && across[0].Length == 16, "une locution coupée par du gras est relevée d'un seul tenant");

            // Tue par l'auteur : la règle se tait, les autres parlent.
            host.IgnoreRule("locution-la-tete");
            t.Equal(1, host.Run(document, new StyleSheet()).Count, "une locution tue ne revient pas");

            // Une liste à soi.
            var own = new LocutionChecker { List = Locutions.Parse(new[] { "chat perché\tchat-perché\tExemple." }) };
            var other = new CheckerHost();
            other.Add(own);
            t.Equal(1, other.Run(Doc("Ils jouaient à chat perché."), new StyleSheet()).Count, "le vérificateur prend la liste qu'on lui donne");
        }

        private static void OneFaultOneAlert(Harness t)
        {
            var home = new Finding { ParagraphIndex = 0, Start = 10, Length = 8, RuleId = "locution-la-tete", CheckerId = "locutions" };
            var grammar = new Finding { ParagraphIndex = 0, Start = 12, Length = 3, RuleId = "g2__conf_x__b1_a1_1", CheckerId = "grammar" };
            var spelling = new Finding { ParagraphIndex = 0, Start = 14, Length = 4, RuleId = "", CheckerId = "spelling", Word = "tete" };
            var elsewhere = new Finding { ParagraphIndex = 0, Start = 30, Length = 4, RuleId = "g2__conf_y__b1_a1_1", CheckerId = "grammar" };
            var otherParagraph = new Finding { ParagraphIndex = 1, Start = 10, Length = 8, RuleId = "g2__conf_z__b1_a1_1", CheckerId = "grammar" };
            var style = new Finding { ParagraphIndex = 0, Start = 10, Length = 8, RuleId = "repetition", CheckerId = "repetition" };
            var findings = new List<Finding> { home, grammar, spelling, elsewhere, otherParagraph, style };
            CheckerHost.DropDoubles(findings);
            t.Check(findings.Count == 4 && !findings.Contains(grammar) && !findings.Contains(spelling),
                "une faute, une alerte : la règle de Marabook l'emporte sur la grammaire et l'orthographe du même passage");
            t.Check(findings.Contains(elsewhere) && findings.Contains(otherParagraph) && findings.Contains(style),
                "ailleurs, dans un autre paragraphe, ou d'une autre nature : rien n'est retiré");
            var alone = new List<Finding> { grammar, spelling };
            CheckerHost.DropDoubles(alone);
            t.Equal(2, alone.Count, "sans règle de Marabook, rien ne bouge");
        }
    }
}
