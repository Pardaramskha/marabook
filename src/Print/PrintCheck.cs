using System;
using System.Collections.Generic;
using Marabook.Model;

namespace Marabook.Print
{
    /// <summary>Un point du contrôle avant impression.</summary>
    public sealed class PrintPoint
    {
        public string Kind;        // PrintCheck.LoneTitle…
        public int Level;          // PrintCheck.Fault, Verify ou Unverified
        public BinderItem Item;    // l'écrit concerné, null = le livre
        public int Page;           // la page dans l'écrit (1 = la première), 0 = sans objet
        public int Paragraph = -1; // le paragraphe où aller, -1 = sans objet
        public string Text = "";   // le constat
        public string Advice = ""; // quoi faire
        public string Key = "";    // ce qui le reconnaît d'un contrôle à l'autre (points écartés)
    }

    /// <summary>LE CONTRÔLE AVANT IMPRESSION (2.2.0, lot 9) : un dernier regard sur le livre composé, pour
    /// ce que rien d'autre ne signale. Cinq contrôles seulement — le format des pages, l'enchaînement, les
    /// images, les polices et les métadonnées ont déjà le leur (check-list du livre, contrôle des images,
    /// vérifications de l'export) et ne sont pas refaits ici.
    ///   titre seul en bas de page ; page vide au milieu d'un écrit ; mot coupé d'une page à l'autre ;
    ///   numéro de page imprimé sur une page « sans folio » ; mentions légales (clé de l'ISBN, textes
    ///   d'exemple restés en place, dépôt légal et imprimeur introuvables).
    /// Neuf contrôles de plus le 30/12, tous « À vérifier » : ligne aux espaces quatre fois trop larges ;
    /// fin de paragraphe réduite à un bout de mot ; ornement seul en bas de page ; folio ou titre courant
    /// sur une page blanche ; dernière page d'un écrit de moins de trois lignes ; nombre de pages qui n'est
    /// pas un multiple de quatre ; police des pages de titre autre que celle du corps ; image codée en
    /// couleur ; espaces fines et insécables mêlées dans les guillemets.
    /// Il prévient, il ne bloque rien. Une information qui manque donne « non vérifié », jamais « correct ».
    /// Un point écarté le reste, pour ce livre (BookInfo.PrintDismissed).</summary>
    public static class PrintCheck
    {
        public const int Fault = 2, Verify = 1, Unverified = 0;

        public const string LoneTitle = "titre-bas-de-page";
        public const string EmptyPage = "page-vide";
        public const string SplitWord = "mot-coupe";
        public const string Folio = "numero-sans-folio";
        public const string Legal = "mentions";
        public const string NotComposed = "non-compose";
        public const string LooseLine = "ligne-lache";
        public const string Runt = "bout-de-mot";
        public const string LoneOrnament = "ornement-bas-de-page";
        public const string BlankDecor = "decor-page-blanche";
        public const string ShortEnd = "fin-courte";
        public const string Sheets = "multiple-de-quatre";
        public const string TitleFont = "police-page-de-titre";
        public const string ColorImage = "image-couleur";
        public const string MixedSpaces = "espaces-guillemets";

        /// <summary>Au-delà, les espaces d'une ligne justifiée sautent aux yeux : quatre fois leur largeur normale.</summary>
        public const double LooseLimit = 4.0;

        /// <summary>Les textes d'exemple que posent les modèles de pages (ExtraPages) : à remplacer avant l'imprimeur.</summary>
        public static readonly string[] Placeholders =
        {
            "000-0-0000000-0-0", "Imprimerie Exemple", "Nom de l'éditeur", "Titre d'un autre ouvrage"
        };

        /// <summary>LES CATÉGORIES (31/12/2026, Rémi) : la liste du contrôle se range par famille, pour qu'un
        /// roman de 500 pages ne rende pas une liste sans fin. L'ordre est celui de l'affichage.</summary>
        public static readonly string[] Categories =
        {
            "Bas et fins de page", "Lignes et coupures", "Folios et titres courants", "Polices et images", "Livre et mentions légales"
        };

        /// <summary>La catégorie d'un contrôle. Un contrôle inconnu va à la dernière : il se voit toujours.</summary>
        public static string CategoryOf(string kind)
        {
            switch (kind)
            {
                case LoneTitle: case LoneOrnament: case EmptyPage: case ShortEnd: return Categories[0];
                case SplitWord: case LooseLine: case Runt: case MixedSpaces: return Categories[1];
                case Folio: case BlankDecor: return Categories[2];
                case TitleFont: case ColorImage: return Categories[3];
                default: return Categories[4];
            }
        }

        public static string LevelLabel(int level)
        {
            return level == Fault ? "Faute" : level == Verify ? "À vérifier" : "Non vérifié";
        }

        /// <summary>Le contrôle d'un livre. compose rend la composition d'un écrit, ou null s'il n'a pu être
        /// composé (l'écrit est alors dit « non vérifié »). Les points écartés du livre sont rendus aussi :
        /// à l'appelant de les ranger (IsDismissed).</summary>
        public static List<PrintPoint> Run(BinderItem book, Project project, Func<BinderItem, Composition> compose)
        {
            var points = new List<PrintPoint>();
            if (book == null) return points;
            var texts = new List<BinderItem>();
            BookFlow.Texts(book, texts);
            var pages = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var text in texts) points.AddRange(RunText(text, project, compose, pages));
            points.AddRange(ScanLegal(book, texts));
            points.AddRange(ScanBook(book, project, texts, pages));
            return points;
        }

        /// <summary>Les points d'UN écrit du livre (l'interface les demande écrit par écrit, pour ne pas figer).</summary>
        public static List<PrintPoint> RunText(BinderItem text, Project project, Func<BinderItem, Composition> compose)
        {
            return RunText(text, project, compose, null);
        }

        /// <summary>…et le nombre de pages de l'écrit est noté dans pages (par identifiant), pour le contrôle du livre.</summary>
        public static List<PrintPoint> RunText(BinderItem text, Project project, Func<BinderItem, Composition> compose, IDictionary<string, int> pages)
        {
            var points = new List<PrintPoint>();
            Composition composition = null;
            try { composition = compose == null ? null : compose(text); }
            catch (Exception) { composition = null; }
            if (composition == null)
            {
                points.Add(new PrintPoint
                {
                    Kind = NotComposed, Level = Unverified, Item = text,
                    Text = "« " + text.Title + " » n'a pas pu être mis en pages : ses pages ne sont pas contrôlées.",
                    Advice = "Ouvrez l'écrit en vue Page, puis relancez le contrôle.",
                    Key = NotComposed + "|" + text.Id
                });
                return points;
            }
            if (pages != null) pages[text.Id] = composition.Pages.Count;
            points.AddRange(ScanPages(text, composition));
            points.AddRange(ScanLayout(text, project, composition));
            var folio = ScanFolio(text, project, composition.Pages.Count);
            if (folio != null) points.Add(folio);
            return points;
        }

        /// <summary>Un paragraphe de titre : un style « Titre… », ou un style que l'auteur a voulu solidaire du suivant.</summary>
        public static bool IsTitle(ParagraphStyle style)
        {
            if (style == null) return false;
            if (style.KeepNextLines > 0) return true;
            var id = style.Id ?? "";
            var name = style.Name ?? "";
            return id.StartsWith("title", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Titre", StringComparison.OrdinalIgnoreCase);
        }

        private static string Excerpt(TextDocument source, int paragraph)
        {
            if (source == null || paragraph < 0 || paragraph >= source.Paragraphs.Count) return "";
            var text = (source.Paragraphs[paragraph].ToPlainText() ?? "").Trim();
            return text.Length > 60 ? text.Substring(0, 60).TrimEnd() + "…" : text;
        }

        private static bool Blank(TextDocument source, int paragraph)
        {
            return source == null || paragraph >= source.Paragraphs.Count
                || (source.Paragraphs[paragraph].ToPlainText() ?? "").Trim().Length == 0;
        }

        /// <summary>La dernière ligne d'une page dans l'ordre de lecture : la colonne la plus à droite, puis la plus basse.</summary>
        private static bool LastLine(ComposedPageLayout page, out PlacedLine last)
        {
            last = default(PlacedLine);
            var found = false;
            foreach (var placed in page.Lines)
            {
                if (placed.Line == null) continue;
                if (!found || placed.Column > last.Column || (placed.Column == last.Column && placed.Y >= last.Y)) { last = placed; found = true; }
            }
            return found;
        }

        /// <summary>Ce qui se voit sur les pages composées d'un écrit : titre seul en bas de page, page vide
        /// au milieu, mot coupé d'une page à l'autre.</summary>
        public static List<PrintPoint> ScanPages(BinderItem text, Composition composition)
        {
            var points = new List<PrintPoint>();
            if (text == null || composition == null) return points;
            var source = composition.Source;
            var title = text.Title ?? "";
            var pages = composition.Pages;
            var emptyRank = 0;
            for (var i = 0; i < pages.Count; i++)
            {
                var page = pages[i];
                // Une page vide qui porte des lignes (vides) : posée par des sauts de page. La dernière de
                // l'écrit est celle d'« Unifier » — voulue. Une page sans aucune ligne est un verso d'imposition.
                if (page.Lines.Count > 0 && !page.IsPlate && composition.IsEmptyPage(i))
                {
                    emptyRank++;
                    if (i < pages.Count - 1)
                        points.Add(new PrintPoint
                        {
                            Kind = EmptyPage, Level = Verify, Item = text, Page = i + 1, Paragraph = page.Lines[0].ParagraphIndex,
                            Text = "« " + title + " », page " + (i + 1) + " : la page est vide.",
                            Advice = "Si elle n'est pas voulue, retirez le saut de page ou les lignes vides qui la créent.",
                            Key = EmptyPage + "|" + text.Id + "|" + emptyRank
                        });
                    continue;
                }
                if (i >= pages.Count - 1) continue;
                PlacedLine last;
                if (!LastLine(page, out last)) continue;
                var paragraph = last.ParagraphIndex;
                if (source == null || paragraph < 0 || paragraph >= composition.Paragraphs.Count || paragraph >= source.Paragraphs.Count) continue;
                // Le mot coupé d'une page à l'autre.
                if (last.Line.Hyphenated && !last.Line.EndsParagraph)
                {
                    points.Add(new PrintPoint
                    {
                        Kind = SplitWord, Level = Verify, Item = text, Page = i + 1, Paragraph = paragraph,
                        Text = "« " + title + " », page " + (i + 1) + " : un mot est coupé entre cette page et la suivante.",
                        Advice = "Passage : « " + Excerpt(source, paragraph) + " ». Resserrez ou allongez le paragraphe, ou interdisez la césure du mot.",
                        Key = SplitWord + "|" + text.Id + "|" + KeyOf(source, paragraph)
                    });
                    continue;
                }
                // Le titre seul en bas de page : sa dernière ligne ferme la page, le texte qu'il annonce
                // commence à la suivante — sans saut de page demandé.
                var layout = composition.Paragraphs[paragraph];
                if (!last.Line.EndsParagraph || layout == null || !IsTitle(layout.Style) || Blank(source, paragraph)) continue;
                var next = paragraph + 1;
                while (next < source.Paragraphs.Count && Blank(source, next) && !source.Paragraphs[next].PageBreakBefore) next++;
                if (next >= source.Paragraphs.Count || source.Paragraphs[next].PageBreakBefore) continue;
                // Une page qui ne porte que des titres (une page de partie) est voulue.
                var onlyTitles = true;
                foreach (var placed in page.Lines)
                {
                    var p = placed.ParagraphIndex;
                    if (p < 0 || p >= composition.Paragraphs.Count || Blank(source, p)) continue;
                    if (composition.Paragraphs[p] == null || !IsTitle(composition.Paragraphs[p].Style)) { onlyTitles = false; break; }
                }
                if (onlyTitles) continue;
                points.Add(new PrintPoint
                {
                    Kind = LoneTitle, Level = Verify, Item = text, Page = i + 1, Paragraph = paragraph,
                    Text = "« " + title + " », page " + (i + 1) + " : le titre « " + Excerpt(source, paragraph) + " » reste seul en bas de page.",
                    Advice = "Posez un saut de page devant ce titre, ou retouchez le texte qui le précède pour qu'il passe à la page suivante.",
                    Key = LoneTitle + "|" + text.Id + "|" + KeyOf(source, paragraph)
                });
            }
            return points;
        }

        // ------------------------------------------------------------ les contrôles du 30/12

        /// <summary>La ligne porte-t-elle de l'encre : un caractère visible, un filet ?</summary>
        private static bool HasInk(ComposedLine line)
        {
            if (line == null) return false;
            foreach (var piece in line.Pieces)
            {
                if (piece.IsSpace || piece.IsAnchor) continue;
                if (piece.IsRule) return true;
                if (piece.Text != null) { if (piece.Text.Trim().Length > 0) return true; }
                else if (piece.IsGlyphs) return true;
            }
            return false;
        }

        /// <summary>Le texte d'une ligne, ses espaces compris.</summary>
        private static string TextOf(ComposedLine line)
        {
            var text = new System.Text.StringBuilder();
            foreach (var piece in line.Pieces)
            {
                if (piece.IsAnchor || piece.IsRule) continue;
                if (piece.IsSpace) text.Append(' ');
                else if (piece.Text != null) text.Append(piece.Text);
            }
            return text.ToString().Trim();
        }

        /// <summary>Les lignes d'une page dans l'ordre de lecture : colonne, puis hauteur.</summary>
        private static List<PlacedLine> Ordered(ComposedPageLayout page)
        {
            var lines = new List<PlacedLine>();
            foreach (var placed in page.Lines) if (placed.Line != null) lines.Add(placed);
            lines.Sort(delegate(PlacedLine a, PlacedLine b) { return a.Column != b.Column ? a.Column.CompareTo(b.Column) : a.Y.CompareTo(b.Y); });
            return lines;
        }

        /// <summary>Ce qui se voit encore sur les pages composées d'un écrit (30/12) : une ligne aux espaces
        /// quatre fois trop larges, une fin de paragraphe réduite à un bout de mot, un ornement seul en bas
        /// de page, un folio ou un titre courant sur une page blanche, une dernière page de moins de trois lignes.</summary>
        public static List<PrintPoint> ScanLayout(BinderItem text, Project project, Composition composition)
        {
            var points = new List<PrintPoint>();
            if (text == null || composition == null) return points;
            var source = composition.Source;
            var title = text.Title ?? "";
            var pages = composition.Pages;
            var french = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
            var loose = new HashSet<int>();
            var hyphenated = false; // la ligne d'avant, dans le même paragraphe, finit par une césure
            var previousParagraph = -1;
            var lastInked = -1;
            for (var i = 0; i < pages.Count; i++)
            {
                var page = pages[i];
                if (page.IsPlate) continue;
                var lines = Ordered(page);
                PlacedLine? bottom = null;
                foreach (var placed in lines)
                {
                    var line = placed.Line;
                    var paragraph = placed.ParagraphIndex;
                    var known = source != null && paragraph >= 0 && paragraph < source.Paragraphs.Count;
                    if (paragraph != previousParagraph) hyphenated = false;
                    if (HasInk(line)) { bottom = placed; lastInked = i; }
                    // Une ligne justifiée dont les espaces dépassent quatre fois la normale : un point par paragraphe.
                    if (known && line.LooseRatio >= LooseLimit && !line.EndsParagraph && loose.Add(paragraph))
                        points.Add(new PrintPoint
                        {
                            Kind = LooseLine, Level = Verify, Item = text, Page = i + 1, Paragraph = paragraph,
                            Text = "« " + title + " », page " + (i + 1) + " : une ligne a des espaces " + line.LooseRatio.ToString("0.#", french) + " fois plus larges que la normale.",
                            Advice = "Passage : « " + Excerpt(source, paragraph) + " ». Autorisez la césure du paragraphe, ou retouchez la phrase pour qu'un mot remonte.",
                            Key = LooseLine + "|" + text.Id + "|" + KeyOf(source, paragraph)
                        });
                    // La dernière ligne d'un paragraphe réduite à la fin d'un mot coupé.
                    if (known && line.EndsParagraph && hyphenated)
                    {
                        var tail = TextOf(line);
                        if (tail.Length > 0 && tail.IndexOf(' ') < 0)
                            points.Add(new PrintPoint
                            {
                                Kind = Runt, Level = Verify, Item = text, Page = i + 1, Paragraph = paragraph,
                                Text = "« " + title + " », page " + (i + 1) + " : la dernière ligne d'un paragraphe n'est qu'un bout de mot (« " + tail + " »).",
                                Advice = "Passage : « " + Excerpt(source, paragraph) + " ». Resserrez ou allongez le paragraphe, ou interdisez la césure de ce mot.",
                                Key = Runt + "|" + text.Id + "|" + KeyOf(source, paragraph)
                            });
                    }
                    hyphenated = line.Hyphenated && !line.EndsParagraph;
                    previousParagraph = paragraph;
                }
                // L'ornement (le séparateur de scène) seul en bas de page : la scène qu'il ouvre commence à la suivante.
                if (bottom != null && i < pages.Count - 1 && source != null)
                {
                    var paragraph = bottom.Value.ParagraphIndex;
                    if (paragraph >= 0 && paragraph < source.Paragraphs.Count && Scenes.IsSeparator(source.Paragraphs[paragraph]))
                    {
                        var next = paragraph + 1;
                        while (next < source.Paragraphs.Count && Blank(source, next) && !source.Paragraphs[next].PageBreakBefore) next++;
                        var rank = 0;
                        for (var p = 0; p <= paragraph; p++) if (Scenes.IsSeparator(source.Paragraphs[p])) rank++;
                        if (next < source.Paragraphs.Count && !source.Paragraphs[next].PageBreakBefore)
                            points.Add(new PrintPoint
                            {
                                Kind = LoneOrnament, Level = Verify, Item = text, Page = i + 1, Paragraph = paragraph,
                                Text = "« " + title + " », page " + (i + 1) + " : l'ornement qui sépare deux scènes reste seul en bas de page.",
                                Advice = "Retouchez le texte qui le précède pour qu'il passe à la page suivante, avec la scène qu'il ouvre.",
                                Key = LoneOrnament + "|" + text.Id + "|" + rank
                            });
                    }
                }
            }
            // La dernière page d'un écrit de moins de trois lignes, quand le texte y a coulé de lui-même
            // (une page ouverte par un saut de page est voulue).
            if (lastInked > 0 && source != null)
            {
                var lines = Ordered(pages[lastInked]);
                var inked = 0;
                var first = -1;
                var continued = false;
                foreach (var placed in lines)
                {
                    if (!HasInk(placed.Line)) continue;
                    if (first < 0) { first = placed.ParagraphIndex; continued = placed.Line.Start > 0; }
                    inked++;
                }
                var wanted = first >= 0 && first < source.Paragraphs.Count && source.Paragraphs[first].PageBreakBefore && !continued;
                if (inked > 0 && inked < 3 && !wanted && pages[lastInked].Images.Count == 0)
                    points.Add(new PrintPoint
                    {
                        Kind = ShortEnd, Level = Verify, Item = text, Page = lastInked + 1, Paragraph = first,
                        Text = "« " + title + " » : sa dernière page ne porte que " + (inked == 1 ? "une ligne" : "deux lignes") + ".",
                        Advice = "Resserrez un paragraphe pour faire remonter " + (inked == 1 ? "cette ligne" : "ces lignes") + ", ou allongez le texte pour étoffer la page.",
                        Key = ShortEnd + "|" + text.Id
                    });
            }
            var decor = ScanBlankDecor(text, project, composition);
            if (decor != null) points.Add(decor);
            return points;
        }

        /// <summary>Un folio ou un titre courant qui s'imprime sur une page blanche de l'écrit.</summary>
        public static PrintPoint ScanBlankDecor(BinderItem text, Project project, Composition composition)
        {
            if (text == null || composition == null) return null;
            var decor = PageDecor.For(text, project);
            var setup = composition.Setup;
            var first = -1;
            var count = 0;
            var header = false;
            var footer = false;
            for (var i = 0; i < composition.Pages.Count; i++)
            {
                if (composition.Pages[i].IsPlate || !composition.IsEmptyPage(i)) continue;
                var head = !decor.HeaderHideEmpty && !(decor.HeaderHideFirst && i == 0)
                    && ((decor.HeaderRecto != null && !decor.HeaderRecto.IsEmpty) || (decor.HeaderVerso != null && !decor.HeaderVerso.IsEmpty));
                var own = (decor.FooterRecto != null && !decor.FooterRecto.IsEmpty) || (decor.FooterVerso != null && !decor.FooterVerso.IsEmpty);
                var foot = !decor.FooterHideEmpty && !(decor.FooterHideFirst && i == 0)
                    && (own || (setup != null && setup.FooterPageNumbers && !decor.SuppressFolio));
                if (!head && !foot) continue;
                if (first < 0) first = i;
                count++;
                header |= head;
                footer |= foot;
            }
            if (first < 0) return null;
            var what = header && footer ? "l'en-tête et le pied de page s'impriment" : header ? "l'en-tête s'imprime" : "le pied de page (le numéro) s'imprime";
            return new PrintPoint
            {
                Kind = BlankDecor, Level = Verify, Item = text, Page = first + 1,
                Paragraph = composition.Pages[first].Lines.Count > 0 ? composition.Pages[first].Lines[0].ParagraphIndex : -1,
                Text = "« " + text.Title + " », page " + (first + 1) + (count > 1 ? " et " + (count - 1) + " autre" + (count > 2 ? "s" : "") : "") + " : " + what + " sur une page blanche.",
                Advice = "Une page blanche ne porte d'ordinaire ni numéro ni titre courant. Dans le gabarit de cet écrit, onglet « Pages », faites-les se taire sur les pages vides.",
                Key = BlankDecor + "|" + text.Id
            };
        }

        /// <summary>Ce qui se juge sur le livre entier (30/12) : le nombre de pages, la police des pages de
        /// titre, les images codées en couleur, les espaces des guillemets. pages : le nombre de pages de
        /// chaque écrit composé, par identifiant (RunText le remplit).</summary>
        public static List<PrintPoint> ScanBook(BinderItem book, Project project, IList<BinderItem> texts, IDictionary<string, int> pages)
        {
            var points = new List<PrintPoint>();
            if (book == null || texts == null) return points;
            // ---- un multiple de quatre
            if (pages != null && pages.Count > 0)
            {
                var complete = true;
                foreach (var text in texts) if (!pages.ContainsKey(text.Id)) complete = false;
                var total = BookFlow.Analyse(texts, delegate(BinderItem text) { int count; return pages.TryGetValue(text.Id, out count) ? count : 0; }).Total;
                if (complete && total > 0 && total % 4 != 0)
                {
                    var missing = 4 - total % 4;
                    points.Add(new PrintPoint
                    {
                        Kind = Sheets, Level = Verify,
                        Text = "Le livre fait " + total + " pages : ce n'est pas un multiple de quatre.",
                        Advice = "Un livre se plie en feuillets de quatre pages : l'imprimeur ajoutera " + (missing == 1 ? "une page blanche" : missing + " pages blanches")
                            + " à la fin, ou vous les demandera. Vous pouvez les placer vous-même (Textes › Nouvelle page de fin).",
                        Key = Sheets
                    });
                }
            }
            // ---- la police des pages de titre
            if (project != null)
                foreach (var text in texts)
                {
                    if (text.ExtraKind != ExtraPages.KindTitle || text.Document == null) continue;
                    var styles = project.Styles.EffectiveFor(text);
                    var body = styles.Body == null ? null : styles.Body.FontFamily;
                    if (string.IsNullOrEmpty(body)) continue;
                    var others = new List<string>();
                    var where = -1;
                    for (var p = 0; p < text.Document.Paragraphs.Count; p++)
                    {
                        var paragraph = text.Document.Paragraphs[p];
                        var style = styles.Find(paragraph.StyleId);
                        foreach (var run in paragraph.Runs)
                        {
                            if (run.ImageId != null || run.IsRule || string.IsNullOrWhiteSpace(run.Text)) continue;
                            var font = run.FontFamily ?? (style == null ? null : style.FontFamily);
                            if (string.IsNullOrEmpty(font) || string.Equals(font, body, StringComparison.OrdinalIgnoreCase)) continue;
                            if (!others.Exists(delegate(string known) { return string.Equals(known, font, StringComparison.OrdinalIgnoreCase); })) others.Add(font);
                            if (where < 0) where = p;
                        }
                    }
                    if (others.Count == 0) continue;
                    points.Add(new PrintPoint
                    {
                        Kind = TitleFont, Level = Verify, Item = text, Page = 1, Paragraph = where,
                        Text = "« " + text.Title + " » emploie " + (others.Count == 1 ? "la police « " + others[0] + " »" : "les polices « " + string.Join(" », « ", others.ToArray()) + " »")
                            + ", le corps du livre « " + body + " ».",
                        Advice = "Une police de titre peut être voulue. Sinon, donnez à ces pages la police du corps.",
                        Key = TitleFont + "|" + text.Id + "|" + string.Join(",", others.ToArray())
                    });
                }
            // ---- les images codées en couleur
            if (project != null)
            {
                var coded = new Dictionary<string, bool>(StringComparer.Ordinal);
                foreach (var text in texts)
                {
                    if (text.Document == null) continue;
                    for (var p = 0; p < text.Document.Paragraphs.Count; p++)
                        foreach (var run in text.Document.Paragraphs[p].Runs)
                        {
                            if (run.ImageId == null || run.IsTextBlock || run.IsImageSlot) continue;
                            bool color;
                            if (!coded.TryGetValue(run.ImageId, out color)) coded[run.ImageId] = color = IsColorCoded(project.FindImage(run.ImageId));
                            if (!color) continue;
                            var name = run.Image == null || string.IsNullOrEmpty(run.Image.Name) ? "image sans nom" : run.Image.Name;
                            points.Add(new PrintPoint
                            {
                                Kind = ColorImage, Level = Verify, Item = text, Paragraph = p,
                                Text = "« " + text.Title + " » : l'image « " + name + " » est codée en couleur.",
                                Advice = "Dans un intérieur imprimé en noir, elle sortira en gris ; en couleur, la page coûte plus cher. Vérifiez votre devis, ou passez l'image en niveaux de gris.",
                                Key = ColorImage + "|" + text.Id + "|" + run.ImageId
                            });
                        }
                }
            }
            // ---- les espaces des guillemets
            var thin = 0;
            var wide = 0;
            BinderItem thinText = null, wideText = null;
            int thinAt = -1, wideAt = -1;
            foreach (var text in texts)
            {
                if (text.Document == null) continue;
                for (var p = 0; p < text.Document.Paragraphs.Count; p++)
                {
                    var plain = text.Document.Paragraphs[p].ToPlainText() ?? "";
                    for (var c = 0; c < plain.Length; c++)
                    {
                        var space = '\0';
                        if (plain[c] == '«' && c + 1 < plain.Length) space = plain[c + 1];
                        else if (plain[c] == '»' && c > 0) space = plain[c - 1];
                        if (space == '\u202F') { thin++; if (thinText == null) { thinText = text; thinAt = p; } }
                        else if (space == '\u00A0') { wide++; if (wideText == null) { wideText = text; wideAt = p; } }
                    }
                }
            }
            if (thin > 0 && wide > 0)
            {
                var rare = thin <= wide;
                points.Add(new PrintPoint
                {
                    Kind = MixedSpaces, Level = Verify, Item = rare ? thinText : wideText, Paragraph = rare ? thinAt : wideAt,
                    Text = "Les guillemets du livre mêlent deux espaces : " + wide + " insécable" + (wide > 1 ? "s" : "") + " et " + thin + " fine" + (thin > 1 ? "s" : "") + ".",
                    Advice = "À l'impression, l'écart entre le guillemet et le mot change d'un passage à l'autre. Gardez-en une seule : le premier passage en espace "
                        + (rare ? "fine" : "insécable") + " est dans « " + (rare ? thinText : wideText).Title + " ».",
                    Key = MixedSpaces
                });
            }
            return points;
        }

        /// <summary>L'image est-elle codée en couleur ? Lu dans l'en-tête, sans décoder : un JPEG à trois ou
        /// quatre composantes, un PNG en RVB ou à palette. Un format qu'on ne sait pas lire ainsi (dessin
        /// vectoriel, WebP, TIFF) ne dit rien : faux.</summary>
        public static bool IsColorCoded(ProjectImage stored)
        {
            if (stored == null || stored.Length == 0) return false;
            byte[] bytes;
            try { bytes = stored.Data.Peek(); }
            catch (Exception) { return false; }
            return IsColorCoded(bytes);
        }

        public static bool IsColorCoded(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 30) return false;
            if (bytes[0] == 0x89 && bytes[1] == 'P' && bytes[2] == 'N' && bytes[3] == 'G')
                return bytes[25] == 2 || bytes[25] == 3 || bytes[25] == 6;
            var jpeg = ImageHeader.ReadJpeg(bytes);
            return jpeg != null && jpeg.Components >= 3;
        }

        /// <summary>Le début du paragraphe, pour reconnaître le point quand les pages bougent.</summary>
        private static string KeyOf(TextDocument source, int paragraph)
        {
            var text = (source.Paragraphs[paragraph].ToPlainText() ?? "").Trim();
            return text.Length > 40 ? text.Substring(0, 40) : text;
        }

        private static bool HasPageToken(HeaderFooter slot)
        {
            if (slot == null || slot.IsEmpty) return false;
            if (slot.Rich != null)
            {
                foreach (var run in slot.Rich.Runs)
                    if (run.Text != null && run.Text.Contains("{page}")) return true;
                return false;
            }
            return (slot.Text ?? "").Contains("{page}");
        }

        /// <summary>Un écrit « sans folio » dont l'en-tête ou le pied porte quand même le jeton {page} : le
        /// réglage ne tait que le numéro d'office, celui-là s'imprimerait.</summary>
        public static PrintPoint ScanFolio(BinderItem text, Project project, int pages)
        {
            if (text == null || !text.NoFolio || text.OffPagination) return null;
            var decor = PageDecor.For(text, project);
            var header = HasPageToken(decor.HeaderRecto) || HasPageToken(decor.HeaderVerso);
            var footer = HasPageToken(decor.FooterRecto) || HasPageToken(decor.FooterVerso);
            // Masqué sur la première page d'un écrit d'une page : rien ne s'imprime.
            if (pages <= 1)
            {
                if (decor.HeaderHideFirst) header = false;
                if (decor.FooterHideFirst) footer = false;
            }
            if (!header && !footer) return null;
            var where = header && footer ? "Son en-tête et son pied portent" : header ? "Son en-tête porte" : "Son pied porte";
            return new PrintPoint
            {
                Kind = Folio, Level = Fault, Item = text, Page = 1, Paragraph = 0,
                Text = "« " + text.Title + " » est réglé « sans folio », mais un numéro de page s'y imprime.",
                Advice = where + " le jeton {page}. Retirez-le du gabarit de cet écrit, ou donnez-lui un gabarit sans numéro.",
                Key = Folio + "|" + text.Id
            };
        }

        /// <summary>La clé d'un ISBN-13 ou d'un ISBN-10. null = illisible (ni 10 ni 13 chiffres).</summary>
        public static bool? IsbnValid(string isbn)
        {
            var digits = new List<int>();
            var last = ' ';
            foreach (var c in (isbn ?? "").Trim())
            {
                if (c >= '0' && c <= '9') { digits.Add(c - '0'); last = c; }
                else if ((c == 'X' || c == 'x')) { digits.Add(10); last = 'X'; }
                else if (c != '-' && c != ' ' && c != '\u00A0' && c != '\u2011') return null;
            }
            for (var i = 0; i < digits.Count - 1; i++) if (digits[i] == 10) return null; // « X » ailleurs qu'à la fin
            if (digits.Count == 13)
            {
                if (last == 'X') return null;
                var sum = 0;
                for (var i = 0; i < 13; i++) sum += digits[i] * (i % 2 == 0 ? 1 : 3);
                return sum % 10 == 0;
            }
            if (digits.Count == 10)
            {
                var sum = 0;
                for (var i = 0; i < 10; i++) sum += digits[i] * (10 - i);
                return sum % 11 == 0;
            }
            return null;
        }

        /// <summary>Les mentions légales : la clé de l'ISBN, les textes d'exemple restés dans le livre, le
        /// dépôt légal et l'imprimeur que le livre ne nomme nulle part.</summary>
        public static List<PrintPoint> ScanLegal(BinderItem book, IList<BinderItem> texts)
        {
            var points = new List<PrintPoint>();
            if (book == null) return points;
            var info = book.Book ?? new BookInfo();
            var isbn = (info.Isbn ?? "").Trim();
            if (isbn.Length == 0)
                points.Add(new PrintPoint
                {
                    Kind = Legal, Level = Unverified, Text = "Clé de l'ISBN : non vérifiée, le livre n'a pas d'ISBN.",
                    Advice = "Saisissez-le dans l'onglet Édition.", Key = Legal + "|isbn-absent"
                });
            else
            {
                var valid = IsbnValid(isbn);
                if (valid != true)
                    points.Add(new PrintPoint
                    {
                        Kind = Legal, Level = Fault,
                        Text = valid == null ? "L'ISBN « " + isbn + " » n'a ni dix ni treize chiffres." : "L'ISBN « " + isbn + " » a une clé de contrôle fausse : un chiffre est erroné.",
                        Advice = "Comparez-le à celui que l'agence vous a attribué (onglet Édition).", Key = Legal + "|isbn|" + isbn
                    });
            }
            var deposit = false;
            var printer = false;
            var any = false;
            foreach (var text in texts)
            {
                if (text.Document == null) continue;
                for (var p = 0; p < text.Document.Paragraphs.Count; p++)
                {
                    var plain = text.Document.Paragraphs[p].ToPlainText() ?? "";
                    if (plain.Trim().Length == 0) continue;
                    any = true;
                    var lower = plain.ToLowerInvariant();
                    if (lower.Contains("dépôt légal")) deposit = true;
                    if (lower.Contains("imprim")) printer = true;
                    foreach (var placeholder in Placeholders)
                        if (plain.Contains(placeholder))
                            points.Add(new PrintPoint
                            {
                                Kind = Legal, Level = Fault, Item = text, Paragraph = p,
                                Text = "« " + text.Title + " » : le texte d'exemple « " + placeholder + " » est resté en place.",
                                Advice = "Remplacez-le par la vraie mention.", Key = Legal + "|exemple|" + text.Id + "|" + placeholder
                            });
                }
            }
            if (!any)
                points.Add(new PrintPoint
                {
                    Kind = Legal, Level = Unverified, Text = "Dépôt légal et imprimeur : non vérifiés, le livre n'a pas de texte.",
                    Key = Legal + "|vide"
                });
            else
            {
                if (!deposit)
                    points.Add(new PrintPoint
                    {
                        Kind = Legal, Level = Verify, Text = "Le livre ne porte nulle part la mention « Dépôt légal ».",
                        Advice = "Elle figure d'ordinaire sur la page de l'éditeur ou l'achevé d'imprimer (Textes › Nouvelle liminaire).", Key = Legal + "|depot"
                    });
                if (!printer)
                    points.Add(new PrintPoint
                    {
                        Kind = Legal, Level = Verify, Text = "Le livre ne nomme nulle part son imprimeur.",
                        Advice = "Un livre imprimé porte le nom et le pays de son imprimeur, d'ordinaire dans l'achevé d'imprimer.", Key = Legal + "|imprimeur"
                    });
            }
            return points;
        }

        // ------------------------------------------------------------ les points écartés

        public static bool IsDismissed(BinderItem book, PrintPoint point)
        {
            return book != null && book.Book != null && point != null && book.Book.PrintDismissed.Contains(point.Key);
        }

        public static void Dismiss(BinderItem book, PrintPoint point)
        {
            if (book == null || point == null) return;
            if (book.Book == null) book.Book = new BookInfo();
            if (!book.Book.PrintDismissed.Contains(point.Key)) book.Book.PrintDismissed.Add(point.Key);
        }

        public static void Restore(BinderItem book, PrintPoint point)
        {
            if (book != null && book.Book != null && point != null) book.Book.PrintDismissed.Remove(point.Key);
        }
    }
}
