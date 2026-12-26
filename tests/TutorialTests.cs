using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Marabook.Model;

namespace Marabook.Tests
{
    /// <summary>C57 — l'aide (2.0.0, 21/12/2026) : le tutoriel n'est plus une visite guidée mais une
    /// suite de fenêtres d'aide illustrées. Le Markdown de Rémi se lit (sujets, étapes balisées
    /// T/1/2/3, images, blocs de raccourcis), les niveaux filtrent, et les trois fichiers embarqués
    /// (assets/tutoriel : Tutoriel.md, Aide.md, FAQ.md) tiennent debout : chaque page a son aide,
    /// chaque image citée existe, le tutoriel se termine par les raccourcis.</summary>
    public static class TutorialTests
    {
        private const string Sample =
            "Un chapeau pour l'auteur, ignoré.\n\n"
            + "# Les frises\n"
            + "(clé : frises)\n"
            + "(pages : frises, frise)\n"
            + "(résumé : Événements et filtres.)\n\n"
            + "* (T123) Bienvenue\n"
            + "  * (image pile.jpg : nav:writings ; highlight:pile)\n"
            + "  * (image rail.jpg : nav:chapter ; rail:open)\n"
            + "  * A gauche, **la pile** `Ctrl+1`.\n"
            + "  * Un second paragraphe (avec une parenthèse).\n"
            + "* (T23) Pour les éditeurs\n"
            + "  * Du texte.\n"
            + "* (3) Hors tutoriel\n"
            + "  * (image main.gif)\n"
            + "  * Du texte.\n"
            + "* Sans balise\n"
            + "  * (raccourcis)\n"
            + "  * Ctrl+K : Lien\n"
            + "  * F12 : Préférences\n"
            + "# Un autre sujet\n"
            + "* (1) Une étape\n"
            + "  * Du texte.\n";

        public static void Run(Harness t)
        {
            t.Suite("C57 — l'aide : fenêtres d'aide en Markdown, niveaux, fichiers embarqués");

            var topics = HelpParser.Parse(Sample);
            t.Equal(2, topics.Count, "deux sujets, le chapeau d'avant le premier titre est ignoré");
            var frises = topics[0];
            t.Equal("Les frises", frises.Title, "le titre du sujet");
            t.Equal("frises", frises.Key, "« (clé : … ) » donne la clé");
            t.Check(frises.Pages.Count == 2 && frises.Pages[0] == "frises" && frises.Pages[1] == "frise", "« (pages : a, b) » liste les pages de F1");
            t.Equal("Événements et filtres.", frises.Summary, "« (résumé : … ) » donne le résumé");
            t.Equal("un-autre-sujet", topics[1].Key, "sans clé écrite, elle se tire du titre");
            t.Equal(4, frises.Steps.Count, "quatre étapes");

            var first = frises.Steps[0];
            t.Equal("Bienvenue", first.Title, "le titre de l'étape, sans sa balise");
            t.Equal("T123", first.Levels, "…la balise gardée telle quelle");
            t.Check(first.InTutorial && first.For(1) && first.For(2) && first.For(3), "T123 : dans le tutoriel, à tous les niveaux");
            t.Equal(2, first.Images.Count, "deux images : une animation");
            t.Check(first.Images[0].File == "pile.jpg" && first.Images[0].Staging == "nav:writings ; highlight:pile", "l'image : son fichier, puis sa mise en scène");
            t.Check(string.Join("|", HelpParser.Actions(first.Images[0].Staging).ToArray()) == "nav:writings|highlight:pile", "la mise en scène se découpe en gestes");
            t.Equal(2, first.Paragraphs.Count, "deux paragraphes");
            t.Equal("A gauche, **la pile** `Ctrl+1`.", first.Paragraphs[0], "…le Markdown tel quel");
            t.Equal("Un second paragraphe (avec une parenthèse).", first.Paragraphs[1], "une parenthèse dans une phrase n'est pas une consigne");

            var second = frises.Steps[1];
            t.Check(second.InTutorial && !second.For(1) && second.For(2) && second.For(3), "T23 : pas pour l'Écrivain");
            var third = frises.Steps[2];
            t.Check(!third.InTutorial && !third.For(1) && !third.For(2) && third.For(3), "3 : hors tutoriel, Cinglé seulement");
            t.Check(third.Images.Count == 1 && third.Images[0].File == "main.gif" && third.Images[0].Staging == "", "une image sans mise en scène (posée à la main)");
            var last = frises.Steps[3];
            t.Check(last.Levels == "" && last.For(1) && last.For(2) && last.For(3) && !last.InTutorial, "sans balise : pour tout le monde, hors tutoriel");
            t.Check(last.Items.Count == 2 && last.Items[1] == "F12 : Préférences" && last.Paragraphs.Count == 0, "après « (raccourcis) », les sous-puces sont des blocs");

            t.Equal(2, frises.StepsFor(1).Count, "au niveau 1 : Bienvenue et Sans balise");
            t.Equal(3, frises.StepsFor(2).Count, "au niveau 2 : trois étapes");
            t.Equal(4, frises.StepsFor(3).Count, "au niveau 3 : tout");

            var book = HelpParser.Book(Sample, Sample, "# Rubrique\n* Une question ?\n  * Sa réponse.\n* (3) Une autre ?\n  * Réponse.\n");
            t.Equal(HelpBook.TutorialKey, book.Topics[0].Key, "les sujets du fichier du tutoriel prennent la clé du tutoriel");
            t.Check(book.Tutorial(1).Count == 2 && book.Tutorial(2).Count == 4 && book.Tutorial(3).Count == 4, "le tutoriel général : les étapes T de chaque niveau");
            t.Check(book.ForPage("frise") != null && book.ForPage("frise").Key == "frises" && book.ForPage("nulle-part") == null && book.ForPage(null) == null, "F1 : la page mène à son sujet");
            t.Check(book.TopicsFor(2).Count == 1 && book.TopicsFor(1).Count == 2, "le Centre d'aide ne liste que les sujets qui ont de quoi montrer au niveau");
            t.Check(book.Faq.Count == 1 && book.Faq[0].Steps.Count == 2 && book.Faq[0].Steps[0].Title == "Une question ?" && book.Faq[0].Steps[0].Paragraphs[0] == "Sa réponse.", "la FAQ : rubriques, questions, réponses");
            t.Equal(3, book.Images().Count, "les images citées, une fois chacune");

            t.Check(HelpLevels.Of("ecrivain") == 1 && HelpLevels.Of("editeur") == 2 && HelpLevels.Of("cingle") == 3 && HelpLevels.Of("perso") == 3 && HelpLevels.Of(null) == 3,
                "les niveaux : Écrivain 1, Éditeur 2, Cinglé 3 ; « Moi-même » et sans profil voient tout");
            t.Check(HelpParser.Parse(null).Count == 0 && HelpParser.Parse("").Count == 0, "un fichier vide ne casse rien");

            // — Les fichiers embarqués.
            var tutorialPath = FindAsset(Path.Combine("assets", Path.Combine("tutoriel", "Tutoriel.md")));
            var helpPath = FindAsset(Path.Combine("assets", Path.Combine("tutoriel", "Aide.md")));
            var faqPath = FindAsset(Path.Combine("assets", Path.Combine("tutoriel", "FAQ.md")));
            if (tutorialPath == null || helpPath == null || faqPath == null) { t.Check(false, "assets/tutoriel : Tutoriel.md, Aide.md ou FAQ.md introuvable depuis " + AppContext.BaseDirectory); return; }
            var real = HelpParser.Book(File.ReadAllText(tutorialPath, Encoding.UTF8), File.ReadAllText(helpPath, Encoding.UTF8), File.ReadAllText(faqPath, Encoding.UTF8));

            var all = real.Tutorial(3);
            t.Check(all.Count >= 12 && all.Count <= 18, "le tutoriel général reste court : " + all.Count + " étapes au niveau Cinglé");
            t.Check(real.Tutorial(1).Count < all.Count && real.Tutorial(2).Count < all.Count, "les niveaux Écrivain (" + real.Tutorial(1).Count + ") et Éditeur (" + real.Tutorial(2).Count + ") en voient moins");
            t.Check(all[0].Title == "Bienvenue dans Marabook" && all[1].Title == "Comment ça fonctionne", "il s'ouvre sur les deux étapes de Rémi");
            foreach (var level in new[] { 1, 2, 3 })
            {
                var steps = real.Tutorial(level);
                var end = steps[steps.Count - 1];
                t.Check(end.Items.Count >= 9 && end.Items.Exists(delegate(string item) { return item.StartsWith("Ctrl/Cmd+! :"); }), "niveau " + level + " : il finit par les raccourcis (" + end.Items.Count + ")");
            }
            var empty = new List<string>();
            foreach (var topic in real.Topics)
                foreach (var step in topic.Steps)
                    if (step.Title.Length == 0 || (step.Paragraphs.Count == 0 && step.Items.Count == 0)) empty.Add(topic.Key + " / " + step.Title);
            t.Check(empty.Count == 0, empty.Count == 0 ? "aucune étape vide" : "étapes vides : " + string.Join(" ; ", empty.ToArray()));

            // Chaque page de l'application d'où F1 se presse a son sujet.
            var missing = new List<string>();
            foreach (var page in new[] { "accueil", "ecrits", "livre", "editeur", "recherche", "fiches", "fiche", "dictionnaire", "plans", "plan", "frises", "frise", "astrolabe", "cartes", "carte", "graphe", "profiler", "atelier", "relectures", "corbeille", "centre-aide" })
                if (real.ForPage(page) == null) missing.Add(page);
            t.Check(missing.Count == 0, missing.Count == 0 ? "chaque page a sa fenêtre d'aide" : "pages sans aide : " + string.Join(", ", missing.ToArray()));
            var keys = new HashSet<string>();
            var doubles = new List<string>();
            foreach (var topic in real.Topics) if (!keys.Add(topic.Key)) doubles.Add(topic.Key);
            t.Check(doubles.Count == 0, doubles.Count == 0 ? "aucune clé de sujet en double" : "clés en double : " + string.Join(", ", doubles.ToArray()));
            t.Check(real.TopicsFor(1).Count >= 10 && real.TopicsFor(3).Count >= real.TopicsFor(1).Count, "le Centre d'aide : " + real.TopicsFor(1).Count + " sujets pour l'Écrivain, " + real.TopicsFor(3).Count + " pour le Cinglé");

            var questions = 0;
            foreach (var section in real.Faq) questions += section.Steps.Count;
            t.Check(real.Faq.Count >= 3 && questions >= 12, "la FAQ : " + real.Faq.Count + " rubriques, " + questions + " questions");

            // Chaque image citée est embarquée.
            var folder = Path.Combine(Path.GetDirectoryName(tutorialPath), "images");
            var absent = new List<string>();
            foreach (var image in real.Images()) if (!File.Exists(Path.Combine(folder, image.File))) absent.Add(image.File);
            t.Check(real.Images().Count >= 40, real.Images().Count + " images citées");
            t.Check(absent.Count == 0, absent.Count == 0 ? "toutes les images citées sont dans assets/tutoriel/images" : "images absentes : " + string.Join(", ", absent.ToArray()));
        }

        /// <summary>Remonte depuis le dossier de l'exécutable jusqu'à la racine du dépôt.</summary>
        private static string FindAsset(string relative)
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            for (var i = 0; i < 8 && dir != null; i++, dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, relative);
                if (File.Exists(candidate)) return candidate;
            }
            return null;
        }
    }
}
