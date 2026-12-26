using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Marabook.Model
{
    /// <summary>L'AIDE (2.0.0, 21/12/2026, Rémi) — le modèle pur. Le tutoriel n'est plus une visite
    /// guidée : c'est une suite de FENÊTRES D'AIDE illustrées (captures, animations), en une ou
    /// plusieurs étapes. Trois fichiers Markdown de assets/tutoriel les portent :
    ///
    ///  — Tutoriel.md : le tutoriel général, court, qui survole chaque section ;
    ///  — Aide.md : une fenêtre d'aide par page (celle que F1 ouvre), plus détaillée ;
    ///  — FAQ.md : la foire aux questions du Centre d'aide.
    ///
    /// L'écriture (celle de Rémi) :
    ///
    ///     # Le titre du sujet
    ///     (clé : frises)
    ///     (pages : frises, frise)
    ///     (résumé : une phrase pour le Centre d'aide)
    ///
    ///     * (T123) Le titre de l'étape
    ///       * (image pile.jpg : nav:writings ; highlight:pile)
    ///       * Un paragraphe, avec du **gras**, de l'*italique* et des `Ctrl+1`.
    ///       * (raccourcis)
    ///       * Ctrl+K : Insérer un lien vers une fiche
    ///
    /// La balise de l'étape : T = elle passe dans le tutoriel général ; 1, 2, 3 = elle se montre en
    /// difficulté Écrivain, Éditeur, Cinglé. Sans balise, l'étape vaut pour tout le monde. Après
    /// « (image fichier : mise en scène) », la mise en scène ne sert qu'à FABRIQUER l'image
    /// (Marabook --images-aide) : l'application installée ne lit que le nom du fichier. Plusieurs
    /// images dans une étape s'enchaînent comme une animation.</summary>
    public sealed class HelpImage
    {
        public string File = "";
        /// <summary>Les gestes qui posent l'écran avant la photo, séparés par « ; ».</summary>
        public string Staging = "";
    }

    public sealed class HelpStep
    {
        public HelpTopic Topic;
        public string Title = "";
        /// <summary>La balise telle qu'écrite (« T123 », « 23 »…), vide = pour tout le monde.</summary>
        public string Levels = "";
        public readonly List<string> Paragraphs = new List<string>();
        /// <summary>Les lignes « raccourci : ce qu'il fait », en petits blocs.</summary>
        public readonly List<string> Items = new List<string>();
        public readonly List<HelpImage> Images = new List<HelpImage>();

        public bool InTutorial { get { return Levels.IndexOf('T') >= 0; } }

        /// <summary>L'étape se montre-t-elle à ce niveau (1, 2 ou 3) ?</summary>
        public bool For(int level)
        {
            var any = false;
            foreach (var c in Levels)
            {
                if (c < '1' || c > '3') continue;
                any = true;
                if (c - '0' == level) return true;
            }
            return !any;
        }
    }

    public sealed class HelpTopic
    {
        public string Key = "";
        public string Title = "";
        public string Summary = "";
        /// <summary>Les pages de l'application d'où F1 ouvre ce sujet.</summary>
        public readonly List<string> Pages = new List<string>();
        public readonly List<HelpStep> Steps = new List<HelpStep>();

        public List<HelpStep> StepsFor(int level)
        {
            var list = new List<HelpStep>();
            foreach (var step in Steps) if (step.For(level)) list.Add(step);
            return list;
        }
    }

    /// <summary>Tout ce que l'aide sait : les sujets (tutoriel général compris) et la FAQ.</summary>
    public sealed class HelpBook
    {
        public const string TutorialKey = "tutoriel";
        public readonly List<HelpTopic> Topics = new List<HelpTopic>();
        /// <summary>La FAQ : chaque « sujet » est une rubrique, chaque « étape » une question.</summary>
        public readonly List<HelpTopic> Faq = new List<HelpTopic>();

        public HelpTopic Topic(string key)
        {
            foreach (var topic in Topics) if (topic.Key == key) return topic;
            return null;
        }

        /// <summary>Le sujet que F1 ouvre depuis cette page, ou null.</summary>
        public HelpTopic ForPage(string page)
        {
            if (string.IsNullOrEmpty(page)) return null;
            foreach (var topic in Topics) if (topic.Key != TutorialKey && topic.Pages.Contains(page)) return topic;
            return null;
        }

        /// <summary>Le tutoriel général à ce niveau : les étapes balisées T, dans l'ordre.</summary>
        public List<HelpStep> Tutorial(int level)
        {
            var list = new List<HelpStep>();
            foreach (var topic in Topics)
                foreach (var step in topic.Steps)
                    if (step.InTutorial && step.For(level)) list.Add(step);
            return list;
        }

        /// <summary>Les sujets d'aide (hors tutoriel) qui ont de quoi montrer à ce niveau.</summary>
        public List<HelpTopic> TopicsFor(int level)
        {
            var list = new List<HelpTopic>();
            foreach (var topic in Topics)
                if (topic.Key != TutorialKey && topic.StepsFor(level).Count > 0) list.Add(topic);
            return list;
        }

        /// <summary>Toutes les images citées, une fois chacune (la fabrique d'images, les tests).</summary>
        public List<HelpImage> Images()
        {
            var list = new List<HelpImage>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var topic in Topics)
                foreach (var step in topic.Steps)
                    foreach (var image in step.Images)
                        if (seen.Add(image.File)) list.Add(image);
            return list;
        }
    }

    public static class HelpLevels
    {
        public const int Writer = 1, Publisher = 2, Everything = 3;

        /// <summary>Le niveau d'un profil : Écrivain 1, Éditeur 2, Cinglé 3. « Moi-même » et
        /// l'absence de profil voient tout (3) : on ne sait pas ce qu'ils ont coché.</summary>
        public static int Of(string profileKey)
        {
            if (profileKey == "ecrivain") return Writer;
            if (profileKey == "editeur") return Publisher;
            return Everything;
        }

        public static string Name(int level)
        {
            return level == Writer ? "Écrivain·e" : level == Publisher ? "Éditeur·ice" : "Cinglé·e";
        }
    }

    public static class HelpParser
    {
        private static readonly Regex Tag = new Regex(@"^\(\s*(T?[123]{0,3})\s*\)\s*(.*)$");
        private static readonly Regex Directive = new Regex(@"^\(\s*([^:()]+?)\s*(?::\s*(.*?))?\s*\)$");

        /// <summary>Lit un fichier d'aide et ajoute ses sujets à la liste.</summary>
        public static List<HelpTopic> Parse(string markdown)
        {
            var topics = new List<HelpTopic>();
            if (string.IsNullOrEmpty(markdown)) return topics;
            HelpTopic topic = null;
            HelpStep step = null;
            var items = false; // après « (raccourcis) » : les sous-puces sont des blocs
            foreach (var raw in markdown.Replace("\r\n", "\n").Split('\n'))
            {
                var line = raw.TrimEnd();
                var trimmed = line.Trim();
                if (trimmed.Length == 0) continue;
                if (trimmed.StartsWith("# ", StringComparison.Ordinal))
                {
                    topic = new HelpTopic { Title = trimmed.Substring(2).Trim() };
                    topic.Key = TutorialParser.Fold(topic.Title).Replace(' ', '-');
                    topics.Add(topic);
                    step = null;
                    continue;
                }
                if (topic == null) continue; // un chapeau avant le premier titre : pour l'auteur
                var indented = line.Length > 0 && (line[0] == ' ' || line[0] == '\t');
                var bullet = trimmed.StartsWith("* ", StringComparison.Ordinal) || trimmed.StartsWith("- ", StringComparison.Ordinal);
                var body = bullet ? trimmed.Substring(2).Trim() : trimmed;
                if (!bullet)
                {
                    // Une ligne « (clé : valeur) » sous le titre règle le sujet.
                    var directive = Directive.Match(trimmed);
                    if (directive.Success && step == null) ApplyDirective(topic, TutorialParser.Fold(directive.Groups[1].Value), directive.Groups[2].Value.Trim());
                    else if (step != null && !directive.Success) step.Paragraphs.Add(trimmed); // un paragraphe hors puce, sous une étape
                    continue;
                }
                if (!indented)
                {
                    step = new HelpStep { Topic = topic };
                    var tag = Tag.Match(body);
                    if (tag.Success && tag.Groups[1].Value.Length > 0) { step.Levels = tag.Groups[1].Value; body = tag.Groups[2].Value.Trim(); }
                    step.Title = body;
                    topic.Steps.Add(step);
                    items = false;
                    continue;
                }
                if (step == null) continue;
                var sub = Directive.Match(body);
                if (sub.Success)
                {
                    var name = TutorialParser.Fold(sub.Groups[1].Value);
                    if (name == "raccourcis" || name == "liste") { items = true; continue; }
                    if (name.StartsWith("image", StringComparison.Ordinal))
                    {
                        var file = sub.Groups[1].Value.Trim().Substring(5).Trim();
                        if (file.Length > 0) step.Images.Add(new HelpImage { File = file, Staging = sub.Groups[2].Value.Trim() });
                        continue;
                    }
                }
                if (items) step.Items.Add(body); else step.Paragraphs.Add(body);
            }
            return topics;
        }

        private static void ApplyDirective(HelpTopic topic, string name, string value)
        {
            if (name == "cle") topic.Key = value;
            else if (name == "resume") topic.Summary = value;
            else if (name == "pages" || name == "page")
                foreach (var page in value.Split(','))
                    if (page.Trim().Length > 0) topic.Pages.Add(page.Trim());
        }

        /// <summary>Le livre entier : tutoriel, aides des pages, FAQ (chacun peut manquer).</summary>
        public static HelpBook Book(string tutorial, string help, string faq)
        {
            var book = new HelpBook();
            foreach (var topic in Parse(tutorial)) { topic.Key = HelpBook.TutorialKey; book.Topics.Add(topic); }
            book.Topics.AddRange(Parse(help));
            book.Faq.AddRange(Parse(faq));
            return book;
        }

        /// <summary>Les gestes d'une mise en scène : « nav:book ; book-tab:Styles ; highlight:center ».</summary>
        public static List<string> Actions(string staging)
        {
            var list = new List<string>();
            foreach (var part in (staging ?? "").Split(';'))
                if (part.Trim().Length > 0) list.Add(part.Trim());
            return list;
        }
    }

    /// <summary>Ce qui reste du premier tutoriel (1.1.0) : le pliage des textes, que d'autres emploient.</summary>
    public static class TutorialParser
    {
        /// <summary>Minuscules sans accents, pour comparer.</summary>
        public static string Fold(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var decomposed = text.ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(decomposed.Length);
            foreach (var c in decomposed)
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c == '’' ? '\'' : c);
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }

        /// <summary>Les mots en gras du texte (« **Livre** » → Livre), dans l'ordre.</summary>
        public static List<string> BoldWords(string text)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(text)) return list;
            foreach (Match match in Regex.Matches(text, @"\*\*(.+?)\*\*")) list.Add(match.Groups[1].Value.Trim());
            return list;
        }
    }
}
