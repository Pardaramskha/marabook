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

        /// <summary>Les textes d'exemple que posent les modèles de pages (ExtraPages) : à remplacer avant l'imprimeur.</summary>
        public static readonly string[] Placeholders =
        {
            "000-0-0000000-0-0", "Imprimerie Exemple", "Nom de l'éditeur", "Titre d'un autre ouvrage"
        };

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
            foreach (var text in texts) points.AddRange(RunText(text, project, compose));
            points.AddRange(ScanLegal(book, texts));
            return points;
        }

        /// <summary>Les points d'UN écrit du livre (l'interface les demande écrit par écrit, pour ne pas figer).</summary>
        public static List<PrintPoint> RunText(BinderItem text, Project project, Func<BinderItem, Composition> compose)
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
            points.AddRange(ScanPages(text, composition));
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
