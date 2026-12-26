using System;
using System.Collections.Generic;
using Marabook.Model;

namespace Marabook.Print
{
    /// <summary>Un constat du contrôle des images.</summary>
    public sealed class ImageIssue
    {
        public string Kind;     // ImagePreflight.Low…
        public int Level;       // ImagePreflight.Problem, Warning ou Info
        public BinderItem Item; // l'écrit qui porte l'image
        public TextRun Run;     // l'image elle-même (pour y aller)
        public string Name = "";
        public string Text = "";
        public int Page;        // le numéro de page dans l'écrit, 0 = inconnu
    }

    /// <summary>LE CONTRÔLE EN AMONT DES IMAGES (lot E des images, E2,
    /// 07/12/2026) : ce qui, dans les images des écrits, poserait un problème
    /// à l'impression ou à la publication — AVANT l'export, et image par
    /// image, de quoi aller la corriger. Six familles :
    /// — la résolution : sous 150 ppp (défaut), sous 300 ppp (avertissement) ;
    /// — l'image introuvable ou illisible (défaut) ;
    /// — la place dans la page : coupée au-delà du fond perdu, ou posée au
    ///   bord de la page sans aller jusqu'au fond perdu (un liseré blanc à
    ///   la coupe) ; un bloc de texte qui ne montre pas tout son texte ;
    /// — le texte alternatif manquant (EPUB, accessibilité) ;
    /// — le fichier lié modifié ou disparu ; l'emplacement resté vide ;
    /// — les couleurs : une image en RVB sera séparée en CMJN par le profil
    ///   de l'imprimeur (information).
    /// Deux passes : Scan lit le modèle, sans composer ; ScanPages lit une
    /// page composée (la place dans la page ne se connaît qu'ainsi).</summary>
    public static class ImagePreflight
    {
        public const int Problem = 2, Warning = 1, Info = 0;

        public const string Low = "low";            // moins de 150 ppp
        public const string Under = "under";        // entre 150 et 300 ppp
        public const string Missing = "missing";    // l'image n'est plus dans le projet, ou ne se lit pas
        public const string Cut = "cut";            // dépasse le fond perdu : coupée
        public const string Edge = "edge";          // au bord de la page sans fond perdu
        public const string Overset = "overset";    // bloc de texte en excès
        public const string Alt = "alt";            // pas de texte alternatif
        public const string LinkChanged = "link-changed";
        public const string LinkMissing = "link-missing";
        public const string Slot = "slot";          // emplacement vide
        public const string Rgb = "rgb";            // en RVB : séparée à l'export CMJN

        /// <summary>L'ordre des familles dans le rapport, et leur titre.</summary>
        public static readonly string[] Kinds = { Missing, Low, Cut, Under, Edge, Overset, LinkMissing, LinkChanged, Alt, Slot, Rgb };

        public static string Title(string kind, int count)
        {
            var many = count > 1;
            switch (kind)
            {
                case Missing: return many ? "Images introuvables" : "Image introuvable";
                case Low: return "Basse définition (moins de 150 ppp)";
                case Under: return "Sous les 300 ppp de l'impression";
                case Cut: return many ? "Images coupées par le bord de la page" : "Image coupée par le bord de la page";
                case Edge: return "Au bord de la page, sans fond perdu";
                case Overset: return many ? "Blocs de texte trop petits pour leur texte" : "Bloc de texte trop petit pour son texte";
                case LinkMissing: return many ? "Fichiers liés introuvables" : "Fichier lié introuvable";
                case LinkChanged: return many ? "Fichiers liés modifiés" : "Fichier lié modifié";
                case Alt: return "Sans texte alternatif";
                case Slot: return many ? "Emplacements d'image vides" : "Emplacement d'image vide";
                default: return "En RVB";
            }
        }

        /// <summary>Ce qu'il faut savoir d'une famille, et quoi faire.</summary>
        public static string Advice(string kind)
        {
            switch (kind)
            {
                case Missing: return "L'image n'est plus dans le projet, ou son fichier ne se lit pas : un cadre vide sortirait à sa place. Remplacez-la.";
                case Low: return "Les pixels se verront sur le papier. Réduisez l'image sur la page, ou remplacez-la par un fichier plus grand.";
                case Under: return "L'image s'imprimera un peu molle. Réduisez-la sur la page (« Ramener à 300 ppp » dans son panneau), ou remplacez-la par un fichier plus grand.";
                case Cut: return "L'image dépasse le fond perdu : ce qui dépasse ne s'imprimera pas. Ramenez-la dans la page, ou vérifiez que rien d'important n'est coupé.";
                case Edge: return "Une image qui touche le bord de la page doit le dépasser jusqu'au fond perdu, sans quoi un liseré blanc peut apparaître à la coupe. Les boutons « Fond perdu » de son panneau l'y étirent.";
                case Overset: return "Le bloc a une hauteur fixée, et son texte n'y tient pas : la fin ne s'imprimera pas. Agrandissez-le, ou repassez sa hauteur sur « Suit le texte ».";
                case LinkMissing: return "Le fichier d'origine n'est plus à sa place. L'image reste dans le projet telle qu'elle était ; reliez-la, ou retirez le lien.";
                case LinkChanged: return "Le fichier d'origine a changé depuis qu'il a été pris. Mettez l'image à jour pour reprendre la nouvelle version.";
                case Alt: return "Le texte alternatif dit ce que montre l'image à qui ne la voit pas : l'EPUB et les lecteurs d'écran le lisent. Il se saisit dans le panneau de l'image.";
                case Slot: return "Un emplacement vide ne s'imprime pas et ne s'exporte pas. Remplissez-le, ou supprimez-le.";
                default: return "Ces images sont en RVB : dans un PDF pour l'imprimeur (CMJN), leurs couleurs seront séparées par le profil ICC de l'export. Rien à faire si ce rendu vous convient ; un fichier préparé en CMJN (TIFF) garde ses encres telles quelles.";
            }
        }

        public static int LevelOf(string kind)
        {
            switch (kind)
            {
                case Missing: case Low: case Cut: return Problem;
                case Under: case Edge: case Overset: case LinkMissing: case LinkChanged: case Alt: return Warning;
                default: return Info;
            }
        }

        private static string NameOf(TextRun run)
        {
            if (run != null && run.IsTextBlock) return TextBlocks.KindName(run.Image == null ? null : run.Image.ActiveBlockKind);
            if (run != null && run.IsImageSlot) return "Emplacement";
            return run == null || run.Image == null || string.IsNullOrEmpty(run.Image.Name) ? "image sans nom" : run.Image.Name;
        }

        private static ImageIssue Issue(string kind, BinderItem item, TextRun run, string text)
        {
            return new ImageIssue { Kind = kind, Level = LevelOf(kind), Item = item, Run = run, Name = NameOf(run), Text = text ?? "" };
        }

        /// <summary>Les écrits que le contrôle regarde : ceux de la portée
        /// (un livre, un dossier, ou tout le projet si scope est null), hors
        /// corbeille, dans l'ordre de la Pile.</summary>
        public static List<BinderItem> Texts(Project project, BinderItem scope)
        {
            var texts = new List<BinderItem>();
            if (project == null) return texts;
            if (scope != null) Walk(scope, texts);
            else foreach (var root in project.Roots) Walk(root, texts);
            return texts;
        }

        private static void Walk(BinderItem item, List<BinderItem> texts)
        {
            if (item.IsCategory && item.CategoryKey == Project.KeyTrash) return;
            if (item.Kind == ItemKind.Text && HasImages(item)) texts.Add(item);
            foreach (var child in item.Children) Walk(child, texts);
        }

        private static bool HasImages(BinderItem item)
        {
            foreach (var paragraph in item.Document.Paragraphs)
                foreach (var run in paragraph.Runs)
                    if (run.ImageId != null) return true;
            return false;
        }

        /// <summary>Ce qui se voit SANS composer : résolution, image
        /// introuvable, texte alternatif, lien, emplacement vide, couleurs.</summary>
        public static List<ImageIssue> Scan(Project project, IList<BinderItem> texts)
        {
            var issues = new List<ImageIssue>();
            if (project == null || texts == null) return issues;
            var linkStates = new Dictionary<ProjectImage, int>();
            var colors = new Dictionary<ProjectImage, string>();
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var text in texts)
            {
                PageSetup setup = null;
                foreach (var paragraph in text.Document.Paragraphs)
                    foreach (var run in paragraph.Runs)
                    {
                        if (run.ImageId == null || run.IsTextBlock) continue;
                        if (run.IsImageSlot) { issues.Add(Issue(Slot, text, run, "")); continue; }
                        var stored = project.FindImage(run.ImageId);
                        int width = 0, height = 0;
                        var vector = false;
                        if (stored != null && stored.Length > 0)
                        {
                            stored.TryGetSize(out width, out height);
                            vector = stored.KnownVector;
                        }
                        if (stored == null || stored.Length == 0 || (!vector && width <= 0))
                        {
                            issues.Add(Issue(Missing, text, run, stored == null || stored.Length == 0 ? "Elle n'est plus dans le projet." : "Son fichier ne se lit pas."));
                            continue;
                        }
                        if (!vector)
                        {
                            if (setup == null) setup = ImageLibrary.PageOf(text, project);
                            var ppi = ImageLibrary.PpiOf(run.Image, width, height, setup);
                            var level = ImageQuality.Level(ppi);
                            if (level != ImageQuality.Good)
                            {
                                var max = ImageQuality.MaxWidthPxAtPrint(width) / PageSetup.PxPerMm / 10;
                                issues.Add(Issue(level == ImageQuality.Low ? Low : Under, text, run,
                                    ImageQuality.PpiLabel(ppi) + " — à 300 ppp, elle s'imprime jusqu'à " + max.ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")) + " cm de large."));
                            }
                        }
                        if (run.Image == null || string.IsNullOrWhiteSpace(run.Image.Alt)) issues.Add(Issue(Alt, text, run, ""));
                        if (stored.IsLinked)
                        {
                            int state;
                            if (!linkStates.TryGetValue(stored, out state)) linkStates[stored] = state = ImageLinks.StateOf(stored);
                            if (state == ImageLinks.Changed) issues.Add(Issue(LinkChanged, text, run, stored.LinkPath));
                            else if (state == ImageLinks.Missing) issues.Add(Issue(LinkMissing, text, run, stored.LinkPath));
                        }
                        string color;
                        if (!colors.TryGetValue(stored, out color)) colors[stored] = color = ColorNote(stored, vector);
                        if (color != null) issues.Add(Issue(Rgb, text, run, color));
                    }
            }
            return issues;
        }

        /// <summary>Ce qu'on dit des couleurs d'une image en RVB ; null si elle
        /// n'est pas concernée (ses encres sont déjà celles de l'imprimeur, ou
        /// elle est en gris : elle part sur le noir seul).</summary>
        private static string ColorNote(ProjectImage stored, bool vector)
        {
            if (stored.HasOriginal) return null; // un TIFF CMJN : ses encres d'origine
            if (vector) return "Dessin vectoriel en RVB.";
            byte[] bytes;
            try { bytes = stored.Data.Peek(); }
            catch (Exception) { bytes = null; }
            if (bytes == null) return null;
            var jpeg = ImageHeader.ReadJpeg(bytes);
            if (jpeg != null && (jpeg.Components == 4 || jpeg.Components == 1)) return null; // déjà en CMJN, ou en gris
            var profile = "";
            try { profile = ImageProfile.Label(bytes) ?? ""; }
            catch (Exception) { }
            return profile.Length > 0 ? profile : "RVB sans profil (lu comme du sRVB).";
        }

        /// <summary>Ce qui ne se voit que sur la page COMPOSÉE d'un écrit : une
        /// image coupée au-delà du fond perdu, une image au bord de la page
        /// sans fond perdu, un bloc de texte en excès. bleedMm : le fond perdu
        /// qu'attend l'imprimeur (celui du livre, 3 mm d'office).</summary>
        public static List<ImageIssue> ScanPages(BinderItem text, Composition composition, double bleedMm)
        {
            var issues = new List<ImageIssue>();
            if (text == null || composition == null) return issues;
            var pageWidth = composition.Setup.PageWidthPx;
            var pageHeight = composition.PageHeightPx;
            var bleed = Math.Max(0, bleedMm) * PageSetup.PxPerMm;
            var reach = ImageLayout.BleedPx; // jusqu'où Marabook laisse aller une image : toujours assez pour l'imprimeur
            const double slack = 0.75;       // un pixel d'écran de tolérance : les positions sont arrondies au centième
            for (var p = 0; p < composition.Pages.Count; p++)
            {
                var page = composition.Pages[p];
                foreach (var image in page.Images)
                {
                    if (image.Run == null) continue;
                    if (image.BlockOverset)
                    {
                        var overset = Issue(Overset, text, image.Run, "");
                        overset.Page = p + 1;
                        issues.Add(overset);
                    }
                    if (image.Block != null || image.Slot || image.Plate) continue; // une page hors-texte est posée par la composition, fond perdu compris
                    var box = image.Frame != null ? image.Frame.Bounds : image.Rect;
                    var outs = new[] { -box.X, -box.Y, box.Right - pageWidth, box.Bottom - pageHeight }; // de combien chaque côté sort de la page
                    var names = new[] { "à gauche", "en haut", "à droite", "en bas" };
                    var cut = new List<string>();
                    var edge = new List<string>();
                    for (var s = 0; s < 4; s++)
                    {
                        if (outs[s] > reach + slack) cut.Add(names[s]);
                        else if (outs[s] > -slack && outs[s] < bleed - slack) edge.Add(names[s]);
                    }
                    if (cut.Count > 0)
                    {
                        var issue = Issue(Cut, text, image.Run, "Elle dépasse le fond perdu " + string.Join(" et ", cut.ToArray()) + ".");
                        issue.Page = p + 1;
                        issues.Add(issue);
                    }
                    if (edge.Count > 0)
                    {
                        var issue = Issue(Edge, text, image.Run, "Elle touche le bord de la page " + string.Join(" et ", edge.ToArray())
                            + " sans atteindre les " + bleedMm.ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")) + " mm de fond perdu.");
                        issue.Page = p + 1;
                        issues.Add(issue);
                    }
                }
            }
            return issues;
        }

        /// <summary>Le fond perdu qu'attend l'imprimeur pour cet écrit : celui de son livre, 3 mm sinon.</summary>
        public static double BleedOf(BinderItem text)
        {
            var book = text == null || text.IsOutOfBook ? null : text.EnclosingBook();
            return book != null && book.Book != null && book.Book.BleedMm > 0 ? book.Book.BleedMm : 3;
        }

        /// <summary>Les constats rangés : par famille (dans l'ordre de Kinds), puis dans l'ordre où ils ont été trouvés.</summary>
        public static List<KeyValuePair<string, List<ImageIssue>>> Group(IList<ImageIssue> issues)
        {
            var groups = new List<KeyValuePair<string, List<ImageIssue>>>();
            foreach (var kind in Kinds)
            {
                var list = new List<ImageIssue>();
                foreach (var issue in issues) if (issue.Kind == kind) list.Add(issue);
                if (list.Count > 0) groups.Add(new KeyValuePair<string, List<ImageIssue>>(kind, list));
            }
            return groups;
        }

        /// <summary>« 2 défauts, 5 avertissements, 12 informations » ; « Rien à signaler » sans constat.</summary>
        public static string Summary(IList<ImageIssue> issues)
        {
            int problems = 0, warnings = 0, infos = 0;
            foreach (var issue in issues)
            {
                if (issue.Level == Problem) problems++;
                else if (issue.Level == Warning) warnings++;
                else infos++;
            }
            if (problems + warnings + infos == 0) return "Rien à signaler";
            var parts = new List<string>();
            if (problems > 0) parts.Add(problems + (problems > 1 ? " défauts" : " défaut"));
            if (warnings > 0) parts.Add(warnings + (warnings > 1 ? " avertissements" : " avertissement"));
            if (infos > 0) parts.Add(infos + (infos > 1 ? " informations" : " information"));
            return string.Join(", ", parts.ToArray());
        }
    }
}
