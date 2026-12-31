using System;
using System.Collections.Generic;
using System.IO;
using Marabook.Correction;
using Marabook.Model;
using Marabook.Persistence;
using Marabook.Settings;

namespace Marabook.Tests
{
    /// <summary>C115 — le profil de correction (2.2.0, lot 1) : la fonction du niveau, la table des conflits,
    /// la reprise des options d'avant, la lecture tolérante, l'aller et retour dans le .plot et dans les
    /// réglages, et le filtre du pilote — une règle coupée par le profil n'efface jamais une règle tue.</summary>
    public static class ProofProfileTests
    {
        public static void Run(Harness t)
        {
            t.Suite("C115 — profil de correction : niveaux, conflits, reprise, .plot (2.2.0)");
            Levels(t);
            Conflicts(t);
            Legacy(t);
            Reading(t);
            Plot(t);
            Settings(t);
            Host(t);
        }

        private static Finding F(FindingCategory category, string rule, params string[] suggestions)
        {
            var finding = new Finding { Category = category, RuleId = rule, Length = 3 };
            finding.Suggestions.AddRange(suggestions);
            return finding;
        }

        private static void Levels(Harness t)
        {
            var roman = ProofProfile.Roman();
            t.Equal(ProofLevel.Fault, roman.LevelOf(F(FindingCategory.Spelling, "spelling")), "Roman : un mot inconnu est une faute");
            t.Equal(ProofLevel.Fault, roman.LevelOf(F(FindingCategory.Grammar, "gv2__conj_les_nom__b1_a3_1", "jouaient")),
                "un accord fautif, une seule correction possible : une faute");
            t.Equal(ProofLevel.Verify, roman.LevelOf(F(FindingCategory.Grammar, "g3__gn_leur_1m__b3_a1_1", "Leurs", "Leur parent")),
                "plusieurs accords possibles : à vérifier, c'est à l'auteur de trancher");
            t.Equal(ProofLevel.Verify, roman.LevelOf(F(FindingCategory.Grammar, "g2__maj_gentilés__b1_a1_1")),
                "aucune correction proposée : à vérifier");
            t.Equal(ProofLevel.Verify, roman.LevelOf(F(FindingCategory.Typography, "typo_points_suspension1", "…")), "la typographie : à vérifier");
            t.Equal(ProofLevel.Style, roman.LevelOf(F(FindingCategory.Style, "repetition")), "une répétition : du style");
            t.Equal(ProofLevel.Style, roman.LevelOf(F(FindingCategory.Style, "style-adverb")), "un adverbe : du style");
            t.Equal(ProofLevel.None, roman.LevelOf(F(FindingCategory.Familiar, "familiar")), "Roman ne relève pas le familier");
            t.Equal(ProofLevel.None, roman.LevelOf(F(FindingCategory.Neologism, "neologism")), "ni les néologismes");
            t.Equal(ProofLevel.Fault, roman.LevelOf(F(FindingCategory.Grammar, "dialogue-guillemet-ouvert", "»")), "une règle « dialogue- » suit la famille Dialogues");
            t.Equal(ProofLevel.Fault, roman.LevelOf(F(FindingCategory.Grammar, "locution-fort-interieur", "for intérieur", "for")),
                "une règle « locution- » suit sa famille : pas de doute d'accord, même avec deux propositions");
            t.Equal(ProofFamily.Coherence, ProofProfile.FamilyOf(F(FindingCategory.Style, "coherence-capitale")), "« coherence- » : la cohérence du livre");
            t.Equal(ProofLevel.None, roman.LevelOf(null), "pas de signalement, pas de niveau");

            var only = ProofProfile.SpellingOnly();
            t.Check(only.SpellingOn && !only.GrammarOn && !only.TypographyOn && !only.StyleOn && !only.FamiliarOn && !only.NeologismsOn && !only.DialogueOn,
                "Orthographe seule : un seul vérificateur allumé");
            t.Equal(ProofLevel.None, only.LevelOf(F(FindingCategory.Grammar, "g2__conj_tu__b1_a1_1", "as")), "…et la grammaire n'y a pas de niveau");
            t.Check(!only.NothingOn, "une famille allumée : le profil relève quelque chose");
            only.SetLevel(ProofFamily.Spelling, ProofLevel.None);
            t.Check(only.NothingOn, "toutes les familles à « Rien » : le profil le sait");

            var house = ProofProfile.House();
            house.SetLevel(ProofFamily.Grammar, ProofLevel.Verify);
            t.Equal(ProofLevel.Verify, house.LevelOf(F(FindingCategory.Grammar, "g2__conj_tu__b1_a1_1", "as")), "une famille descendue à « À vérifier » y range tout");
            house.SetLevel(ProofFamily.StyleMarks, ProofLevel.Fault);
            t.Equal(ProofLevel.Style, house.Level(ProofFamily.StyleMarks), "une remarque de style ne devient pas une faute : niveau refusé");
            house.SetLevel(ProofFamily.Familiar, ProofLevel.Style);
            house.SetOff(ProofProfile.SubFamiliar, true);
            t.Check(!house.FamiliarOn && house.NeologismsOn, "le familier se coupe sans couper les néologismes");
            t.Equal(3, ProofProfile.BuiltIn().Count, "trois profils d'office");
            t.Check(ProofProfile.IsBuiltIn("roman") && ProofProfile.IsBuiltIn("maison") && ProofProfile.IsBuiltIn("orthographe") && !ProofProfile.IsBuiltIn("mes-reglages"),
                "Roman, Ma maison d'édition, Orthographe seule");
            foreach (var family in ProofProfile.Families)
                t.Check(ProofProfile.FamilyLabel(family).Length > 0 && Array.IndexOf(ProofProfile.LevelsFor(family), ProofLevel.None) >= 0,
                    "la famille « " + ProofProfile.FamilyLabel(family) + " » peut toujours se couper");
        }

        private static void Conflicts(Harness t)
        {
            const string comma = "g0__virg_fin_dialogue__b2_a1_1";
            var profile = ProofProfile.Roman();
            t.Check(profile.Cuts(comma), "guillemet AVANT l'incise : « virg_fin_dialogue », qui dit l'inverse, est coupée");
            t.Equal(ProofLevel.None, profile.LevelOf(F(FindingCategory.Grammar, comma, "»,")), "…et n'a pas de niveau");
            profile.Quote = DialogueQuote.None;
            t.Check(profile.Cuts(comma), "« ne rien relever » la coupe aussi");
            profile.Quote = DialogueQuote.After;
            t.Check(!profile.Cuts(comma), "guillemet APRÈS l'incise : la règle parle");
            t.Equal(ProofLevel.Fault, profile.LevelOf(F(FindingCategory.Grammar, comma, "»,")), "…au niveau de la famille Dialogues");
            t.Check(!profile.Cuts("g0__virg_virgules_manquantes__b1_a1_1"), "les autres règles de virgules ne sont pas touchées");
            t.Check(!profile.Cuts("eepi_écriture_épicène_pluriel_e"), "point médian : les règles d'écriture épicène parlent");
            profile.Inclusive = InclusiveWriting.Dot;
            t.Check(profile.Cuts("eepi_écriture_épicène_pluriel_e"), "écriture inclusive au point : elles sont coupées, elles proposent le point médian");
            profile.Inclusive = InclusiveWriting.Absent;
            t.Check(profile.Cuts("eepi_écriture_épicène_pluriel_e"), "pas d'écriture inclusive : coupées aussi");
            t.Equal(1, profile.Conflicts().Count, "la table dit quel choix coupe quelle règle (" + profile.Conflicts().Count + " ligne)");
            t.Check(!profile.Cuts("") && !profile.Cuts(null), "pas de règle, pas de coupe");
        }

        private static void Legacy(Harness t)
        {
            // Les réglages d'office d'avant la 2.2.
            var d = AppSettings.DefaultCorrection();
            t.Check(d.SpellingOn && d.GrammarOn && d.FamiliarOn && d.NeologismsOn && !d.TypographyOn && !d.StyleOn,
                "reprise des réglages d'office : orthographe, grammaire, familier et néologismes ; ni typographie ni style");
            t.Check(!d.IsOff(ProofProfile.SubRepetitions) && !d.IsOff(ProofProfile.SubAdverbs) && !d.IsOff(ProofProfile.SubDullVerbs) && !d.IsOff(ProofProfile.SubDialogueVerbs),
                "…et les quatre sous-réglages du style restent cochés pour le jour où il s'allume");
            t.Check(d.Cuts("g0__virg_fin_dialogue__b2_a1_1") && !d.Cuts("eepi_x"), "…« virg_fin_dialogue » reste jetée, l'écriture épicène reste relevée : comme avant");
            // Chaque ancienne option, une à une : rien ne se rallume, rien ne s'éteint.
            for (var bit = 0; bit < 10; bit++)
            {
                var on = new bool[10];
                for (var i = 0; i < 10; i++) on[i] = i != bit;
                var p = ProofProfile.FromLegacy(on[0], on[1], on[2], on[3], on[4], on[5], on[6], on[7], on[8], on[9], 77, new List<string> { "faire" },
                    new Dictionary<string, bool> { { "virg", false } });
                var back = new[]
                {
                    p.SpellingOn, p.GrammarOn, p.TypographyOn, p.StyleOn, p.FamiliarOn, p.NeologismsOn,
                    p.RepetitionsOn, p.AdverbsOn, p.DullVerbsOn, p.DialogueVerbsOn
                };
                var same = true;
                for (var i = 0; i < 10; i++)
                {
                    // Un sous-réglage du style suit aussi son interrupteur maître, comme avant.
                    var expected = i >= 6 ? on[i] && on[3] : on[i];
                    if (back[i] != expected) same = false;
                }
                // 77 mots retenus d'avant → 160 mots du texte (× 2,1, à la dizaine) depuis le 30/12.
                t.Check(same && p.RepetitionRadius == 160 && p.DullVerbs.Count == 1 && p.GrammarOptions.Count == 1,
                    "reprise, option n° " + (bit + 1) + " éteinte : elle seule l'est dans le profil");
            }
            var both = ProofProfile.FromLegacy(true, true, false, false, false, false, true, true, true, true, 5, null, null);
            t.Check(!both.FamiliarOn && !both.NeologismsOn && both.Level(ProofFamily.Familiar) == ProofLevel.None, "familier et néologismes éteints : la famille est à « Rien »");
            t.Equal(20, both.RepetitionRadius, "un rayon hors bornes est ramené dans les siennes");
            t.Check(both.DullVerbs.Count > 0, "une liste de verbes ternes vide reprend celle d'office");

            // Les anciens noms des réglages lisent et écrivent le profil en vigueur.
            var appBefore = AppSettings.AppCorrection;
            var projectBefore = AppSettings.ProjectCorrection;
            try
            {
                AppSettings.ProjectCorrection = null;
                AppSettings.AppCorrection = AppSettings.DefaultCorrection();
                AppSettings.StyleEnabled = true;
                AppSettings.StyleAdverbs = false;
                AppSettings.NeologismsEnabled = false;
                AppSettings.RepetitionRadius = 9000;
                var app = AppSettings.AppCorrection;
                t.Check(app.StyleOn && !app.AdverbsOn && app.RepetitionsOn && app.FamiliarOn && !app.NeologismsOn && app.RepetitionRadius == 500,
                    "AppSettings.StyleEnabled, StyleAdverbs, NeologismsEnabled, RepetitionRadius écrivent dans le profil de l'application");
                AppSettings.FamiliarEnabled = false;
                t.Equal(ProofLevel.None, app.Level(ProofFamily.Familiar), "les deux moitiés éteintes : la famille passe à « Rien »");
                AppSettings.FamiliarEnabled = true;
                t.Check(app.FamiliarOn && !app.NeologismsOn, "…et une moitié rallumée ne rallume pas l'autre");
                // Un projet qui a son profil : c'est lui qui est en vigueur, l'application ne bouge pas.
                AppSettings.ProjectCorrection = ProofProfile.SpellingOnly();
                t.Check(!AppSettings.GrammarEnabled && AppSettings.SpellEnabled && !AppSettings.StyleEnabled, "avec un projet à profil, les réglages lus sont les siens");
                AppSettings.GrammarEnabled = true;
                t.Check(AppSettings.ProjectCorrection.GrammarOn && app.StyleOn, "…et un changement va au projet, pas à l'application");
            }
            finally
            {
                AppSettings.AppCorrection = appBefore;
                AppSettings.ProjectCorrection = projectBefore;
            }
        }

        private static void Reading(Harness t)
        {
            var house = ProofProfile.House();
            house.Name = "Éditions de l'Essai";
            house.SetOff(ProofProfile.SubDullVerbs, true);
            house.GrammarOptions["nbsp"] = true;
            house.GrammarOptions["virg"] = false;
            house.DullVerbs = new List<string> { "faire", "mettre" };
            var back = ProofProfile.FromJson(Json.Parse(Json.Write(house.ToJson())));
            t.Check(back != null && back.SameSettings(house) && back.Name == house.Name && back.Id == house.Id, "un profil fait l'aller et retour en JSON, champ par champ");
            t.Check(house.Clone().SameSettings(house) && !ReferenceEquals(house.Clone().Levels, house.Levels), "une copie a les mêmes réglages, dans ses propres listes");
            var changed = house.Clone();
            changed.SetLevel(ProofFamily.Typography, ProofLevel.None);
            t.Check(!changed.SameSettings(house), "un niveau changé : les réglages diffèrent");

            t.Check(ProofProfile.FromJson(null) == null && ProofProfile.FromJson("roman") == null && ProofProfile.FromJson(12.0) == null
                && ProofProfile.FromJson(new List<object>()) == null, "ce qui n'est pas un objet n'est pas un profil");
            // Un profil d'une version plus récente, ou abîmé : ce qui se lit est gardé, le reste prend sa valeur d'office.
            var odd = ProofProfile.FromJson(Json.Parse("{\"nom\":\"Venu d'ailleurs\",\"niveaux\":{\"orthographe\":\"rien\",\"grammaire\":\"catastrophe\",\"astrologie\":\"faute\",\"style\":\"faute\"},"
                + "\"guillemet\":\"de travers\",\"inclusive\":12,\"accents1990\":\"rectifies\",\"coupes\":[\"adverb\",7,null],\"rayon\":\"beaucoup\","
                + "\"verbesTernes\":\"faire\",\"grammalecte\":{\"virg\":\"oui\",\"nbsp\":true},\"inconnu\":{\"a\":1}}"));
            t.Check(odd != null && odd.Name == "Venu d'ailleurs", "un profil abîmé se lit quand même");
            t.Check(odd != null && odd.Level(ProofFamily.Spelling) == ProofLevel.None && odd.Level(ProofFamily.Grammar) == ProofLevel.Fault
                && odd.Level(ProofFamily.StyleMarks) == ProofLevel.Style, "niveau inconnu ou refusé : celui d'office ; famille inconnue : ignorée");
            t.Check(odd != null && odd.Quote == DialogueQuote.Before && odd.Inclusive == InclusiveWriting.MiddleDot && odd.Accents == Accents1990.Rectified,
                "valeur inconnue : celle d'office ; valeur connue : gardée");
            t.Check(odd != null && odd.Off.Count == 1 && odd.RepetitionRadius == ProofProfile.DefaultRadius && odd.DullVerbs.Count > 1 && odd.GrammarOptions.Count == 1 && odd.GrammarOptions["nbsp"],
                "listes et nombres abîmés : seules les entrées lisibles sont reprises");
            // Le rayon change d'unité le 30/12 : l'ancienne clé se convertit, la nouvelle se lit telle quelle.
            t.Equal(40, ProofProfile.ConvertRadius(100), "l'ancien rayon d'office (100) devient le nouveau (40)");
            t.Equal(70, ProofProfile.ConvertRadius(35), "un rayon choisi : × 2,1, arrondi à la dizaine (35 → 70)");
            t.Equal(500, ProofProfile.ConvertRadius(400), "…dans les bornes");
            t.Equal(70, ProofProfile.FromJson(Json.Parse("{\"rayon\":35}")).RepetitionRadius, "un profil enregistré avec l'ancienne clé est converti");
            t.Equal(35, ProofProfile.FromJson(Json.Parse("{\"rayonMots\":35,\"rayon\":35}")).RepetitionRadius, "la nouvelle clé l'emporte, sans conversion");
            var twice = ProofProfile.FromJson(Json.Parse(Json.Write(ProofProfile.FromJson(Json.Parse("{\"rayon\":35}")).ToJson())));
            t.Equal(70, twice.RepetitionRadius, "enregistré puis relu : converti une seule fois");
            t.Equal(100, ProofProfile.LegacyRadius(40), "la clé relue par un Marabook d'avant : le défaut reste le défaut");
            t.Equal(33, ProofProfile.LegacyRadius(70), "…un rayon choisi revient dans l'ancienne unité");
            // Les mots courants : absents = la liste d'office ; présents, même vides = le choix de l'auteur.
            t.Equal(ProofProfile.DefaultCommonWords.Length, ProofProfile.FromJson(Json.Parse("{\"rayonMots\":40}")).CommonWords.Count, "sans liste enregistrée : celle d'office");
            t.Equal(0, ProofProfile.FromJson(Json.Parse("{\"motsCourants\":[]}")).CommonWords.Count, "une liste vidée reste vide");
            var own = ProofProfile.FromJson(ProofProfile.FromJson(Json.Parse("{\"motsCourants\":[\"Plus\",\"plus\",7,\" donc \"]}")).Clone().ToJson());
            t.Equal("plus,donc", string.Join(",", own.CommonWords.ToArray()), "une liste de l'auteur : repliée, sans doublon, gardée par la copie et l'enregistrement");
            t.Equal("plus,bien", string.Join(",", ProofProfile.ParseCommonWords(" Plus,  bien ; plus\n").ToArray()), "la liste tapée dans la page");
            var empty = ProofProfile.FromJson(new Dictionary<string, object>());
            t.Check(empty != null && empty.Name.Length > 0 && empty.SpellingOn, "un objet vide : un profil d'office, nommé");
        }

        private static string Temp(string name)
        {
            return Path.Combine(Path.GetTempPath(), "marabook-profil-" + Guid.NewGuid().ToString("N").Substring(0, 8) + "-" + name);
        }

        private static void Delete(string path)
        {
            foreach (var file in new[] { path, path + ".bak", path + ".tmp" })
                try { if (File.Exists(file)) { File.SetAttributes(file, FileAttributes.Normal); File.Delete(file); } } catch { }
        }

        private static void Plot(Harness t)
        {
            var path = Temp("projet.plot");
            try
            {
                // — Un projet d'AVANT : ignorés, règles tues, dictionnaire — et pas de profil.
                var project = Project.CreateNew();
                project.ProofIgnored.Add("marabout");
                project.IgnoredRules.Add("g2__conf_a_à_verbe");
                project.Lexicon.Add(new LexiconEntry { Word = "Vernoux" });
                var writings = project.Category(Project.KeyWritings);
                var text = new BinderItem { Kind = ItemKind.Text, Title = "Chapitre d'essai", Document = new TextDocument(), Parent = writings };
                var paragraph = new TextParagraph();
                paragraph.Runs.Add(new TextRun { Text = "Un paragraphe inventé pour l'essai." });
                text.Document.Paragraphs.Add(paragraph);
                text.ProofIgnored.Add("tezte");
                text.ProofIgnored.Add("règle:virg_fin_dialogue");
                writings.Children.Add(text);
                PlotFile.Save(project, path);
                var old = PlotFile.Load(path);
                t.Check(old.ProofProfile == null, "un .plot sans profil : le projet suit l'application");
                t.Check(old.ProofIgnored.Count == 1 && old.ProofIgnored[0] == "marabout" && old.IgnoredRules.Count == 1 && old.IgnoredRules[0] == "g2__conf_a_à_verbe"
                    && old.Lexicon.Count == 1 && old.Lexicon[0].Word == "Vernoux", "…ses ignorés, ses règles tues et son dictionnaire sont là, champ par champ");
                BinderItem oldText = null;
                foreach (var item in old.AllItems()) if (item.Title == "Chapitre d'essai") oldText = item;
                t.Check(oldText != null && oldText.ProofIgnored.Count == 2 && oldText.ProofIgnored[0] == "tezte" && oldText.ProofIgnored[1] == "règle:virg_fin_dialogue",
                    "…et les ignorés de l'écrit aussi");

                // — Le même, avec un profil : aller et retour ; les listes de l'auteur ne bougent pas.
                old.ProofProfile = ProofProfile.House();
                old.ProofProfile.SetLevel(ProofFamily.Grammar, ProofLevel.None);
                old.ProofProfile.Quote = DialogueQuote.After;
                PlotFile.Save(old, path);
                var back = PlotFile.Load(path);
                t.Check(back.ProofProfile != null && back.ProofProfile.SameSettings(old.ProofProfile) && back.ProofProfile.Name == old.ProofProfile.Name,
                    "un .plot avec profil fait l'aller et retour");
                t.Check(back.ProofIgnored.Count == 1 && back.IgnoredRules.Count == 1 && back.IgnoredRules[0] == "g2__conf_a_à_verbe" && back.Lexicon.Count == 1,
                    "…un profil qui coupe la grammaire n'efface pas la règle que l'auteur a tue");
                // — Revenir au profil de l'application : la clé disparaît du fichier.
                back.ProofProfile = null;
                PlotFile.Save(back, path);
                t.Check(PlotFile.Load(path).ProofProfile == null, "un projet qui suit de nouveau l'application n'écrit plus de profil");
                // — Un modèle de projet emporte le profil ; les textes, non.
                old.ProofProfile = ProofProfile.SpellingOnly();
                var skeleton = ProjectTemplates.Skeleton(old);
                t.Check(skeleton.ProofProfile != null && skeleton.ProofProfile.SameSettings(old.ProofProfile), "un modèle de projet emporte le profil de correction");
            }
            finally { Delete(path); }
        }

        private static void Settings(Harness t)
        {
            var path = Temp("reglages.json");
            var overrideBefore = AppSettings.PathOverride;
            var appBefore = AppSettings.AppCorrection;
            var projectBefore = AppSettings.ProjectCorrection;
            var savedBefore = AppSettings.CorrectionProfiles;
            try
            {
                // — Des réglages d'AVANT la 2.2 : le style allumé sans les adverbes, la grammaire éteinte, une option fine.
                File.WriteAllText(path, "{\"grammarEnabled\":false,\"spellEnabled\":true,\"styleEnabled\":true,\"styleAdverbs\":false,\"typographyEnabled\":true,"
                    + "\"familiarEnabled\":false,\"repetitionRadius\":60,\"dullVerbs\":[\"faire\",\"dire\"],\"grammarOptions\":{\"virg\":false}}");
                AppSettings.PathOverride = path;
                AppSettings.Load();
                var p = AppSettings.AppCorrection;
                t.Check(!p.GrammarOn && p.SpellingOn && p.StyleOn && !p.AdverbsOn && p.RepetitionsOn && p.TypographyOn && !p.FamiliarOn && p.NeologismsOn,
                    "premier lancement de la 2.2 : les options d'avant deviennent le profil, une à une");
                // Un rayon de 60 mots retenus → 130 mots du texte.
                t.Check(p.RepetitionRadius == 130 && p.DullVerbs.Count == 2 && p.GrammarOptions.Count == 1 && !p.GrammarOptions["virg"], "…avec le rayon, les verbes ternes et les réglages fins");
                t.Equal("Mes réglages", p.Name, "…sous le nom « Mes réglages »");
                // — Enregistrés puis relus : le profil, et les clés d'avant en miroir pour une 2.1.1.
                p.Quote = DialogueQuote.After;
                AppSettings.CorrectionProfiles.Add(ProofProfile.House());
                AppSettings.ProjectCorrection = ProofProfile.SpellingOnly(); // un projet ouvert ne doit pas déteindre sur l'application
                AppSettings.Save();
                var written = Json.AsObject(Json.Parse(File.ReadAllText(path)));
                t.Check(written != null && Json.Field(written, "correctionProfile") != null && Json.AsBool(Json.Field(written, "grammarEnabled"), true) == false
                    && Json.AsBool(Json.Field(written, "styleEnabled"), false) && Json.AsBool(Json.Field(written, "styleAdverbs"), true) == false
                    && Json.AsBool(Json.Field(written, "typographyEnabled"), false),
                    "les réglages écrivent le profil ET les clés d'avant, tirées du profil de l'application (pas de celui du projet ouvert)");
                AppSettings.Load();
                var again = AppSettings.AppCorrection;
                t.Check(again.SameSettings(p) && again.Quote == DialogueQuote.After && AppSettings.CorrectionProfiles.Count == 1
                    && AppSettings.CorrectionProfiles[0].Name == "Ma maison d'édition" && AppSettings.ProjectCorrection == null,
                    "relus : le profil enregistré l'emporte sur les clés d'avant, et le profil enregistré par l'auteur est là");
                // — Un profil abîmé dans les réglages : ils se lisent quand même.
                File.WriteAllText(path, "{\"spellEnabled\":false,\"correctionProfile\":\"n'importe quoi\",\"correctionProfiles\":[3,{\"nom\":\"Lisible\"},null]}");
                AppSettings.Load();
                t.Check(!AppSettings.AppCorrection.SpellingOn && AppSettings.CorrectionProfiles.Count == 1 && AppSettings.CorrectionProfiles[0].Name == "Lisible",
                    "un profil abîmé dans les réglages : les clés d'avant servent, les profils lisibles sont gardés");
            }
            finally
            {
                AppSettings.PathOverride = overrideBefore;
                AppSettings.AppCorrection = appBefore;
                AppSettings.ProjectCorrection = projectBefore;
                AppSettings.CorrectionProfiles = savedBefore;
                Delete(path);
            }
        }

        /// <summary>Rend ce qu'on lui a dit de rendre, par paragraphe : le pilote seul est à l'essai.</summary>
        private sealed class FixedChecker : IChecker
        {
            public List<Finding> Findings = new List<Finding>();
            public int Calls;
            public string Id { get { return "essai-fixe"; } }
            public string Label { get { return "Essai"; } }
            public FindingCategory Category { get { return FindingCategory.Grammar; } }
            public CheckerScope Scope { get { return CheckerScope.ParagraphLocal; } }
            public List<Finding> Check(TextDocument document, StyleSheet styles) { throw new NotSupportedException(); }

            public List<Finding> CheckParagraph(TextParagraph paragraph, StyleSheet styles)
            {
                Calls++;
                var copy = new List<Finding>();
                foreach (var finding in Findings) copy.Add(finding.CloneForParagraph(0));
                return copy;
            }
        }

        private static void Host(Harness t)
        {
            var document = new TextDocument();
            var paragraph = new TextParagraph();
            paragraph.Runs.Add(new TextRun { Text = "« Viens, » dit-il en poussant la grille du jardin." });
            document.Paragraphs.Add(paragraph);
            var checker = new FixedChecker();
            checker.Findings.Add(new Finding { Start = 0, Length = 3, Category = FindingCategory.Grammar, RuleId = "g0__virg_fin_dialogue__b2_a1_1", CheckerId = "essai-fixe", Suggestions = new List<string> { "»," } });
            checker.Findings.Add(new Finding { Start = 10, Length = 4, Category = FindingCategory.Grammar, RuleId = "g2__conj_tu__b1_a1_1", CheckerId = "essai-fixe", Suggestions = new List<string> { "as" } });
            checker.Findings.Add(new Finding { Start = 20, Length = 4, Category = FindingCategory.Typography, RuleId = "typo_essai", CheckerId = "essai-fixe" });
            var host = new CheckerHost();
            host.Add(checker);
            var styles = new StyleSheet();

            t.Equal(3, host.Run(document, styles).Count, "sans profil, le pilote rend tout (les tests d'avant ne changent pas)");
            var profile = ProofProfile.Roman();
            host.Profile = profile;
            var found = host.Run(document, styles);
            t.Check(found.Count == 2 && found[0].RuleId == "g2__conj_tu__b1_a1_1" && found[0].Level == ProofLevel.Fault && found[1].Level == ProofLevel.Verify,
                "avec le profil : la règle coupée par la norme du dialogue se tait, chaque signalement porte son niveau");
            profile.Quote = DialogueQuote.After;
            t.Equal(3, host.Run(document, styles).Count, "norme changée : la règle reparaît SANS nouvelle vérification (filtrée après le cache)");
            t.Equal(1, checker.Calls, "…le vérificateur n'a tourné qu'une fois");
            // Une règle TUE par l'auteur et une famille coupée par le profil sont deux choses.
            host.IgnoreRule("g2__conj_tu__b1_a1_1");
            profile.SetLevel(ProofFamily.Grammar, ProofLevel.None);
            t.Equal(2, host.Run(document, styles).Count, "grammaire à « Rien » : il reste le dialogue et la typographie");
            profile.SetLevel(ProofFamily.Grammar, ProofLevel.Fault);
            var after = host.Run(document, styles);
            t.Check(after.Count == 2 && host.IgnoredRules.Count == 1 && host.IgnoredRules[0] == "g2__conj_tu__b1_a1_1",
                "grammaire rallumée : la règle tue par l'auteur l'est toujours — changer de profil ne l'a pas effacée");
            foreach (var family in ProofProfile.Families) profile.SetLevel(family, ProofLevel.None);
            t.Equal(0, host.Run(document, styles).Count, "tout à « Rien » : aucun signalement");
            t.Check(profile.NothingOn, "…et le profil sait dire pourquoi : rien n'est relevé, ce n'est pas un texte propre");
            // « Ignorer ici » pendant la session : la clé porte l'écrit, elle ne déborde pas sur un autre.
            host.Profile = null;
            host.IgnoredRules.Clear();
            var writingA = new object();
            var writingB = new object();
            host.Owner = writingA;
            var all = host.Run(document, styles);
            host.IgnoreHere(all[1], writingA, "essai");
            t.Equal(2, host.Run(document, styles).Count, "« Ignorer ici » tait le signalement dans son écrit");
            host.Owner = writingB;
            t.Equal(3, host.Run(document, styles).Count, "…et pas le signalement de même place dans un AUTRE écrit");
            host.Owner = writingA;
            t.Equal(2, host.Run(document, styles).Count, "…de retour dans le premier, il est toujours tu");
        }
    }
}
