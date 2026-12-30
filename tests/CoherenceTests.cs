using System;
using System.Collections.Generic;
using Marabook.Correction;
using Marabook.Model;

namespace Marabook.Tests
{
    /// <summary>C120 — la cohérence du livre (2.2.0, lot 6) : capitale, trait d'union, accent, nom voisin ;
    /// ce qui ne se montre pas ; l'autorité des fiches ; les paires gardées. Textes inventés.</summary>
    public static class CoherenceTests
    {
        public static void Run(Harness t)
        {
            t.Suite("C120 — cohérence du livre : capitale, trait d'union, accent, nom voisin (2.2.0)");
            Capital(t);
            Hyphen(t);
            Accent(t);
            Names(t);
            Direction(t);
            Kept(t);
            Harmony(t);
            GlossaryRules(t);
        }

        private static string Fixed(string text, params GlossaryEntry[] entries)
        {
            var findings = Glossary.Find(text, entries);
            findings.Sort(delegate(Finding x, Finding y) { return y.Start.CompareTo(x.Start); });
            foreach (var finding in findings) text = text.Substring(0, finding.Start) + finding.Suggestions[0] + text.Substring(finding.End);
            return text;
        }

        /// <summary>Le glossaire du livre (30/12) : « détente, pas gâchette ».</summary>
        private static void GlossaryRules(Harness t)
        {
            string error;
            var entry = Glossary.Parse("détente, pas gâchette", out error);
            t.Check(entry != null && entry.Right == "détente" && entry.Wrong == "gâchette" && error == null, "« détente, pas gâchette » se lit");
            var quoted = Glossary.Parse("« détente », pas « gâchette ».", out error);
            t.Check(quoted != null && quoted.Right == "détente" && quoted.Wrong == "gâchette", "…avec ses guillemets aussi");
            var arrow = Glossary.Parse("gâchette → détente", out error);
            t.Check(arrow != null && arrow.Right == "détente" && arrow.Wrong == "gâchette", "…et à la flèche");
            t.Check(Glossary.Parse("détente", out error) == null && error != null, "un seul mot : refusé, et dit pourquoi");
            t.Check(Glossary.Parse("détente, pas détente", out error) == null && error != null, "deux fois le même mot : refusé");
            t.Check(Glossary.Parse("", out error) == null && Glossary.Parse(null, out error) == null, "une ligne vide : refusée");
            if (entry == null) return;

            // Ce qui ne doit rien donner.
            var right = new[]
            {
                "Il pressa la détente.", "La détente était dure.", "Un moment de détente.", "Il n'y avait pas de gâchis.", "Elle gâcha tout.", "Le gâcheur de plâtre jura.",
                "Il lâcha prise.", "Les détentes étaient dures.", "La porte grinça.", "Il visa, puis tira.", "Rien ne pressait.", "Le gâchis était complet.",
                "Elle regarda l'arme.", "Le canon fumait encore.", "Il rechargea.", "Marthe baissa le fusil.", "Odalric ne dit rien.", "La culasse claqua.", "Il épaula.", "Le coup partit."
            };
            foreach (var sentence in right) t.Equal(0, Glossary.Find(sentence, new[] { entry }).Count, "glossaire, rien à dire : " + sentence);
            t.Equal("Il pressa la détente.", Fixed("Il pressa la gâchette.", entry), "le mot écarté devient le mot voulu");
            t.Equal("Les détentes étaient dures.", Fixed("Les gâchettes étaient dures.", entry), "…le pluriel suit");
            t.Equal("Détente dure, pensa-t-il. DÉTENTE !", Fixed("Gâchette dure, pensa-t-il. GÂCHETTE !", entry), "…la capitale et les capitales aussi");
            var found = Glossary.Find("Il pressa la gâchette.", new[] { entry });
            t.Check(found.Count == 1 && found[0].RuleId == Glossary.Rule && ProofProfile.FamilyOf(found[0]) == ProofFamily.Coherence && ProofGroups.IsExact(found[0])
                && Locutions.RuleLabel(found[0].RuleId) == "Glossaire du livre", "une règle « coherence-glossaire », de la famille Cohérence, que « Corriger les N » sait appliquer");
            var two = new GlossaryEntry { Right = "au travers", Wrong = "à travers" };
            t.Equal("Il passa au travers du bois.", Fixed("Il passa à travers du bois.", two), "une entrée en plusieurs mots");
            var capital = new GlossaryEntry { Right = "Guerre", Wrong = "guerre" };
            t.Equal("Il maudit la Guerre. La Guerre dura.", Fixed("Il maudit la guerre. La Guerre dura.", capital), "« Guerre, pas guerre » : la capitale seule compte");
            var checker = new GlossaryChecker { Entries = delegate { return new List<GlossaryEntry> { entry }; } };
            var paragraph = new TextParagraph();
            paragraph.Runs.Add(new TextRun { Text = "Il pressa la gâchette." });
            t.Equal(1, checker.CheckParagraph(paragraph, null).Count, "le vérificateur relève le mot écarté");
            t.Equal(0, new GlossaryChecker().CheckParagraph(paragraph, null).Count, "sans glossaire, rien");

            // Le glossaire l'emporte sur la cohérence : la fiche et le nombre s'effacent.
            var k = Knowledge("Capitainerie");
            var texts = new[] { "On le conduisit à la Capitainerie. Il attendit devant la Capitainerie.", "Le soir, la Capitainerie ferma.", "Il repassa devant la capitainerie." };
            t.Equal("capitale Capitainerie 3 / capitainerie 1", Show(Find(k, texts)), "sans glossaire : la fiche et le nombre");
            k.Glossary = new List<GlossaryEntry> { new GlossaryEntry { Right = "capitainerie", Wrong = "Capitainerie" } };
            t.Equal("capitale capitainerie 1 / Capitainerie 3", Show(Find(k, texts)), "avec « capitainerie, pas Capitainerie » : le glossaire l'emporte");
        }

        /// <summary>L'harmonisation (30/12) : orthographe de 1990 par famille, noms en plusieurs mots, nom à
        /// la fois lieu et peuple. Les phrases justes d'abord.</summary>
        private static void Harmony(Harness t)
        {
            var k = Knowledge();
            // ---- 1990 : ce qui ne doit rien donner
            var right = new[]
            {
                "Il était sûr de lui. Le chat dormait sur le mur.", "Le fruit était mûr. Il longea le mur.", "Il a dû partir. Il revint du port.",
                "Il fit un pas. Bien qu'il fît nuit, il sortit.", "Il fut surpris. Fût-il roi, il paierait.", "Elle eut peur. Qu'il eût tort ne changeait rien.",
                "Le jeune homme observait le jeûne.", "Il croit en elle. L'herbe croît vite.", "Il a cru bien faire. La rivière a crû.",
                "Il boite un peu. Elle ouvrit la boîte.", "La chose était faite. Il monta jusqu'au faîte du toit.", "Il vint tard. Il fallut qu'il vînt.",
                "Il entraîne ses chiens. Elle entraînait les siens.", "Il entraine ses chiens. Elle entrainait les siens.",
                "Le maître parla. La maîtresse aussi.", "Il goûta le vin. Le coût était élevé.", "Elle connaît la route. Il paraît que oui.",
                "L'île était loin. La chaîne tenait bon.", "Le dîner fut servi. Il brûlait de parler.", "La voûte était haute. La flûte se tut."
            };
            foreach (var paragraph in right)
                t.Equal("rien", Show(Find(k, paragraph)), "1990, rien à dire : " + paragraph);
            // ---- 1990 : une famille, un groupe
            var family = Find(k, "Il fallait entraîner les chiens. Elle les entraînait chaque matin.", "L'entraînement dura. Il voulait entrainer les siens.", "Elle connaît la route. Il marchait avec entrain.");
            t.Equal("orthographe-1990 entraînait, entraînement, entraîner 3 / entrainer 1", Show(family), "« entraîner » et « entrainer » : la famille en un groupe");
            t.Check(family.Count == 1 && family[0].Key == "orthographe-1990:entrain" && Coherence.FamilyLabel(family[0].Family) == "Orthographe de 1990", "…sous une clé stable et un nom lisible");
            t.Check(family.Count == 1 && Coherence.Unified(family[0], family[0].B.Passages[0]) == "entraîner", "…chaque passage sait ce qu'il devient");
            var both = Find(k, "Il fallait entraîner les chiens. Entrainer un chien prend du temps.", "Elle les entrainait. Il les entraînait aussi.");
            t.Check(both.Count == 1 && both[0].A.Count + both[0].B.Count == 4, "deux mots de la famille mêlés : un seul groupe, quatre passages — " + Show(both));
            if (both.Count == 1)
            {
                var reverse = new CoherencePair { Family = both[0].Family, A = both[0].B, B = both[0].A, Directed = true, Key = both[0].Key };
                var seen = new List<string>();
                foreach (var passage in both[0].B.Passages) seen.Add(passage.Text + ">" + Coherence.Unified(both[0], passage));
                foreach (var passage in reverse.B.Passages) seen.Add(passage.Text + ">" + Coherence.Unified(reverse, passage));
                seen.Sort(StringComparer.Ordinal);
                t.Equal("Entrainer>Entraîner, entrainait>entraînait, entraînait>entrainait, entraîner>entrainer", string.Join(", ", seen.ToArray()),
                    "…dans un sens comme dans l'autre, la capitale de début de phrase gardée");
            }
            t.Equal("rien", Show(Coherence.Find(new List<CoherenceText> { new CoherenceText { Id = "a", Title = "t", Paragraphs = new[] { "Il fallait entraîner les chiens.", "Il voulait entrainer les siens." } } },
                new Coherence.Knowledge { Known = k.Known, Kept = new HashSet<string> { "orthographe-1990:entrain" } })), "une famille gardée ne revient pas");
            t.Equal("orthographe-1990 goût 2 / gout 1 ; orthographe-1990 maître 2 / maitre 1",
                Show(Find(k, "Le maître avait du goût. Le maître parla.", "Un maitre sans gout, pensa-t-il. Quel goût étrange.")), "deux familles, deux groupes");

            // ---- les noms en plusieurs mots
            t.Equal("rien", Show(Find(k, "Il se souvenait de la guerre des Brumes. La guerre des Brumes avait tout pris.")), "un nom en plusieurs mots écrit d'une seule façon");
            t.Equal("rien", Show(Find(k, "Guerre des Brumes ou non, il partirait. Il parlait de la guerre des Brumes.")), "…et son début de phrase");
            var named = Find(k, "Il se souvenait de la guerre des Brumes.", "Après la Guerre des Brumes, tout changea. Il parlait de la guerre des Brumes.", "La guerre fut longue.");
            t.Equal("capitale guerre des Brumes 2 / Guerre des Brumes 1 (sans sens)", Show(named), "« la guerre des Brumes » et « la Guerre des Brumes » : un groupe, le nom entier");
            var typed = Find(k, "Il traversa le pont d\u2019Orlan.", "Il revit le Pont d\u2019Orlan. Il aimait le pont d\u2019Orlan.");
            t.Check(typed.Count == 1 && Coherence.Unified(new CoherencePair { Family = typed[0].Family, A = typed[0].B, B = typed[0].A }, typed[0].A.Passages[0]) == "Pont d\u2019Orlan",
                "…unifié, l'apostrophe de l'auteur reste — " + Show(typed));
            t.Equal("capitale Guerre 2 / guerre 1 ; capitale Guerre des Brumes 1 / guerre des Brumes 1",
                Show(Find(Knowledge("Guerre des Brumes"), "Il parlait de la guerre des Brumes. Après la Guerre des Brumes, tout changea.", "La Guerre dura. Il maudit la Guerre.", "Il haïssait la guerre.")),
                "la fiche du nom entier fait autorité ; le mot seul garde sa paire, sans les passages du nom");

            // ---- lieu et peuple
            var place = Knowledge("Orlan");
            t.Equal("capitale Orlan 2 / orlan 1", Show(Find(place, "Il arriva à Orlan. Il repartit vers Orlan.", "Il revint vers orlan. Plein d'entrain, il chanta.")),
                "le lieu seul : la fiche l'emporte");
            t.Equal("capitale Orlan 2 / orlan 1 (sans sens)", Show(Find(place, "Il arriva à Orlan. Il repartit vers Orlan.", "Un marchand orlan le salua. Il répondit en orlan.")),
                "l'adjectif et la langue : la capitale de la fiche ne s'impose pas");
            t.Equal("capitale Orlan 2 / orlan 1 (sans sens)", Show(Find(place, "Il arriva à Orlan. Les Orlans se méfiaient. Il repartit vers Orlan.", "Il répondit en orlan.")),
                "les habitants : pas davantage");
        }

        private static Coherence.Knowledge Knowledge(params string[] sheets)
        {
            var engine = SpellDictionary.Default;
            return new Coherence.Knowledge
            {
                Known = engine == null ? (Func<string, bool>)null : delegate(string word) { return engine.Accepts(word); },
                Sheets = new List<string>(sheets)
            };
        }

        private static List<CoherencePair> Find(Coherence.Knowledge knowledge, params string[] paragraphs)
        {
            return Coherence.Find(new List<CoherenceText> { new CoherenceText { Id = "a", Title = "Le port", Paragraphs = paragraphs } }, knowledge);
        }

        private static string Show(List<CoherencePair> pairs)
        {
            var parts = new List<string>();
            foreach (var pair in pairs)
                parts.Add(pair.Family + " " + pair.A.Form + " " + pair.A.Count + " / " + pair.B.Form + " " + pair.B.Count + (pair.Directed ? "" : " (sans sens)"));
            return parts.Count == 0 ? "rien" : string.Join(" ; ", parts.ToArray());
        }

        private static void Capital(Harness t)
        {
            var k = Knowledge();
            t.Equal("capitale Capitainerie 3 / capitainerie 1",
                Show(Find(k, "On le conduisit à la Capitainerie. Il attendit devant la Capitainerie.", "Le soir, la Capitainerie ferma.", "Il repassa devant la capitainerie.")),
                "« la Capitainerie » devient « la capitainerie »");
            t.Equal("rien", Show(Find(k, "Le Capitaine Marthe salua le capitaine du port.", "— Capitaine ! cria le mousse. Capitaine Marthe se retourna.")),
                "« Capitaine Marthe », « le capitaine », « Capitaine ! » : trois emplois, aucune alerte");
            t.Equal("rien", Show(Find(k, "Le panneau disait DANGER en rouge.", "Il sentit le danger.")), "un mot tout en capitales");
            t.Equal("rien", Show(Find(k, "— Oui, Capitaine. Bien, Capitaine, dit-il.", "Le capitaine sourit.")), "une apostrophe au personnage n'est pas un nom dans la phrase");
            t.Equal("rien", Show(Find(k, "Il cria : « Brume en vue ! » puis ajouta, « Brume partout ».", "La brume tombait.")), "une citation au milieu d'une phrase");
            t.Equal("capitale Ordre 2 / ordre 1", Show(Find(k, "Il servait l'Ordre. Les chevaliers de l'Ordre priaient.", "Il quitta l'ordre.")), "après une élision");
            t.Equal("rien", Show(Find(k, "La Capitainerie", "Il attendit devant la capitainerie.")), "un titre ne compte pas");
            t.Equal("rien", Show(Find(k, "Brume épaisse sur le port. La brume tombait.", "« Brume ! » dit-il. — Brume encore.")), "débuts de phrase, de réplique, de citation");
            t.Equal("rien", Show(Find(k, "Les Français aiment ce vin. Un vin français plaît toujours.", "Les Lyonnais et la cuisine lyonnaise.")), "le nom de peuple et son adjectif en -ais");
            // 30/12 : deux mots et non deux graphies ; et la minuscule plus fréquente n'impose pas son sens.
            t.Equal("rien", Show(Find(k, "Le train filait vers l'Est. Il venait de l'Est.", "Le vent tournait à l'est.")), "la région et le point cardinal");
            t.Equal("rien", Show(Find(k, "Il servait l'État.", "Il trouva la cale dans un état affreux.")), "le pays et la façon d'être");
            t.Equal("capitale raison 4 / Raison 1 (sans sens)",
                Show(Find(k, "Il avait la raison pour lui. La raison du retard ? Il perdit la raison.", "Elle chercha la raison.", "Ils adoraient la Raison.")), "un mot courant, une fois avec capitale : aucun sens imposé");
            var mixed = Find(k, "Elle vit la Brume monter, puis la Brume redescendre.", "Dans la brume, rien.");
            t.Check(mixed.Count == 1 && mixed[0].A.Passages[0].Excerpt.Contains("Brume monter") && mixed[0].B.Passages[0].ItemTitle == "Le port",
                "une paire porte ses passages : l'écrit et la phrase");
        }

        private static void Hyphen(Harness t)
        {
            var k = Knowledge();
            t.Equal("trait-union porte-clés 3 / porte clés 1",
                Show(Find(k, "Elle posa son porte-clés. Le porte-clés tinta, un vieux porte-clés.", "Il chercha son porte clés.")), "« porte-clés » et « porte clés »");
            t.Equal("trait-union grand-père 2 / grandpère 1", Show(Find(k, "Son grand-père riait. Le grand-père dormait.", "Elle aimait son grandpère.")), "le mot soudé");
            t.Equal("rien", Show(Find(k, "Que dit-il ? Il dit il y a longtemps.", "Peut-être viendra-t-elle. Cela peut être long.")), "l'inversion et « peut-être » ne sont pas des paires");
            t.Equal("rien", Show(Find(k, "Ce jour-là, il vit ce jour là-bas.")), "« -là » n'est pas un mot composé");
            t.Equal("rien", Show(Find(k, "Il sauta par-dessus le mur, puis par-dessus la haie.", "Il ôta son pardessus.")), "la préposition et le manteau (30/12)");
            // 30/12 : la capitale de début de phrase ne fait pas une seconde paire.
            t.Equal("trait-union porte-clés 3 / porte clés 1", Show(Find(k, "Le porte-clés tinta. Porte-clés en main, il sortit. Un vieux porte-clés.", "Il chercha son porte clés.")), "une paire par mot, quelle que soit la capitale");
            t.Equal("trait-union grand-père 3 / grandpère 2 (sans sens)", Show(Find(k, "Son grand-père riait. Grand-père dormait, le grand-père aussi.", "Elle aimait son grandpère. Grandpère souriait.")), "…le mot soudé aussi");
            var keptCapital = new Coherence.Knowledge { Known = k.Known, Kept = new HashSet<string> { Coherence.KeyOf(Coherence.FamilyHyphen, "Porte-clés", "porte clés") } };
            t.Equal("rien", Show(Find(keptCapital, "Le porte-clés tinta. Porte-clés en main, il sortit.", "Il chercha son porte clés.")), "une paire gardée sous sa capitale d'avant reste gardée");
            var pair = Find(k, "Elle posa son porte-clés. Le porte-clés tinta, un vieux porte-clés.", "Il chercha son porte clés.")[0];
            t.Check(pair.B.Passages[0].Text == "porte clés" && pair.B.Passages[0].Length == 10 && Coherence.Unified(pair, pair.B.Passages[0]) == "porte-clés",
                "le passage en deux mots couvre les deux mots, et s'unifie d'un seul tenant");
        }

        private static void Accent(Harness t)
        {
            var k = Knowledge();
            t.Equal("accent Almérine 3 / Almerine 1", Show(Find(k, "Il salua Almérine. Puis Almérine partit, et l'on revit Almérine.", "La lettre portait le nom d'Almerine.")),
                "un nom avec et sans accent, élision comprise");
            t.Equal("rien", Show(Find(k, "Il monta sur le toit, sûr de lui.", "Ce fut long, quoiqu'il fût prêt.", "Il a mangé, il mange encore.")), "les vraies paires de la langue");
            t.Equal("accent événement 2 / évènement 1", Show(Find(k, "Cet événement surprit. Un autre événement suivit.", "Quel évènement !")), "deux graphies admises du même mot");
        }

        private static void Names(Harness t)
        {
            var k = Knowledge();
            t.Equal("nom-voisin Tassegrain 4 / Tasegrain 1",
                Show(Find(k, "Le vieux Tassegrain parla. On écouta Tassegrain, puis Tassegrain se tut.", "Chez Tassegrain, rien. On appela Tasegrain en vain.")), "un nom à une lettre près");
            t.Equal("rien", Show(Find(k, "Elle vit Marine, puis Marina. Avec Marine vint Marina.", "Chez Marine et chez Marina. Pour Marine, pour Marina.")),
                "deux vrais prénoms proches, chacun fréquent");
            t.Equal("rien", Show(Find(Knowledge("Orvelin", "Orvelan"), "Il vit Orvelin et son frère Orvelan.")), "deux fiches : deux personnes");
            t.Equal("rien", Show(Find(k, "Il vit Orvelin. Les deux Orvelins riaient, les Orvelins du port.")), "le pluriel d'un nom");
            t.Equal("rien", Show(Find(k, "Elle salua Lina puis Lino.")), "un nom court à une lettre près");
            t.Equal("rien", Show(Find(k, "Il vit la Maison du port et la Raison du plus fort.")), "deux mots de la langue à capitale ne sont pas des noms voisins");
        }

        private static void Direction(Harness t)
        {
            var k = Knowledge();
            t.Equal("capitale Capitainerie 2 / capitainerie 2 (sans sens)",
                Show(Find(k, "Devant la Capitainerie, puis loin de la Capitainerie.", "Devant la capitainerie, puis loin de la capitainerie.")),
                "deux graphies presque aussi fréquentes : pas de sens imposé");
            var sheet = Find(Knowledge("Orvelin"), "On vit Orvelan au port. Avec Orvelan, chez Orvelan, pour Orvelan.", "Puis vint Orvelin, et encore Orvelin.");
            t.Check(sheet.Count == 1 && sheet[0].A.Form == "Orvelin" && sheet[0].A.HasSheet && sheet[0].Directed && sheet[0].B.Count == 4,
                "la graphie d'une fiche l'emporte sur le nombre (" + Show(sheet) + ")");
            var composed = Find(Knowledge("Almérine Vaubert"), "On vit Almerine au port. Avec Almerine, chez Almerine.", "Puis vint Almérine.");
            t.Check(composed.Count == 1 && composed[0].A.Form == "Almérine", "chaque mot du nom d'une fiche fait autorité (" + Show(composed) + ")");
            var two = Find(k, "Il servait la Guilde. On craignait la Guilde, on fuyait la Guilde.", "Il quitta la guilde.", "Il maudit la Guîlde.");
            t.Check(two.Count == 2, "un mot dans deux paires à la fois : " + Show(two));
            var pair = Find(k, "Il salua Almérine. Puis Almérine partit, et l'on revit Almérine.", "Almerine rit. On vit Almerine.")[0];
            t.Equal("Almérine", Coherence.Unified(pair, pair.B.Passages[0]), "unifier garde la graphie courante");
            var small = Find(k, "Cet événement surprit. Un autre événement suivit.", "Évènement rare ! Quel évènement !")[0];
            var head = small.B.Passages.Find(delegate(CoherencePassage p) { return p.Text == "Évènement"; });
            t.Check(head != null && Coherence.Unified(small, head) == "Événement", "…et la capitale de début de phrase, que le mot emmène avec lui");
        }

        private static void Kept(Harness t)
        {
            var k = Knowledge();
            var paragraphs = new[] { "On le conduisit à la Capitainerie. Il attendit devant la Capitainerie.", "Il repassa devant la capitainerie." };
            var pair = Find(k, paragraphs)[0];
            t.Equal("capitale:Capitainerie|capitainerie", pair.Key, "la clé d'une paire");
            t.Equal(Coherence.KeyOf("capitale", "capitainerie", "Capitainerie"), pair.Key, "la même dans les deux sens");
            k.Kept = new List<string> { pair.Key };
            t.Equal("rien", Show(Find(k, paragraphs)), "une paire gardée ne revient pas");
            var more = Coherence.Find(new List<CoherenceText>
            {
                new CoherenceText { Id = "a", Title = "Un", Paragraphs = paragraphs },
                new CoherenceText { Id = "b", Title = "Deux", Paragraphs = new[] { "Encore la capitainerie, toujours la Capitainerie." } }
            }, k);
            t.Equal("rien", Show(more), "…ni après l'ajout d'un écrit");
            t.Equal(0, Coherence.Find(new List<CoherenceText>(), null).Count, "un livre vide, sans dictionnaire");
            t.Equal("Capitale", Coherence.FamilyLabel(Coherence.FamilyCapital), "une famille a son nom");
        }
    }
}
