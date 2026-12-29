using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Marabook.Model;

namespace Marabook.Exchange
{
    /// <summary>LE GESTIONNAIRE D'EXPORT (2.0.0, 18/11/2026, Rémi) — le cœur,
    /// sans interface : les formats, les PRÉRÉGLAGES (ceux de la maison et
    /// ceux de l'utilisateur), les informations du livre, et le PLAN d'un
    /// export : ce que l'ampleur choisie contient, ce que le format sait
    /// porter, ce qu'il écarte, et les incohérences à signaler.</summary>
    public static class ExportFormats
    {
        public const string Docx = "docx", Pdf = "pdf", Epub = "epub", Odt = "odt", Rtf = "rtf", Markdown = "md", Text = "txt";

        public static readonly string[] All = { Docx, Pdf, Epub, Odt, Rtf, Markdown, Text };

        public static string Label(string format)
        {
            switch (format)
            {
                case Docx: return "Document Word (.docx)";
                case Pdf: return "PDF (.pdf)";
                case Epub: return "EPUB (.epub)";
                case Odt: return "OpenDocument (.odt)";
                case Rtf: return "Texte enrichi (.rtf)";
                case Markdown: return "Markdown (.md)";
                default: return "Texte brut (.txt)";
            }
        }

        public static string Short(string format)
        {
            switch (format)
            {
                case Docx: return "Word";
                case Pdf: return "PDF";
                case Epub: return "EPUB";
                case Odt: return "OpenDocument";
                case Rtf: return "RTF";
                case Markdown: return "Markdown";
                default: return "texte brut";
            }
        }

        public static string Normalize(string format)
        {
            foreach (var known in All) if (known == format) return known;
            return Docx;
        }

        public static string Extension(string format) { return "." + Normalize(format); }

        /// <summary>Le filtre du dialogue d'enregistrement.</summary>
        public static string Filter(string format)
        {
            format = Normalize(format);
            return Label(format).Replace(" (." + format + ")", "") + " (*." + format + ")|*." + format;
        }

        /// <summary>Le format porte une mise en page (format de papier, marges).</summary>
        public static bool HasPages(string format) { return format == Docx || format == Pdf; }

        /// <summary>Ce qu'un format sait porter : les écrits partout ; les
        /// fiches partout sauf dans un EPUB ; les plans, les cartes mentales et les cartes
        /// (des images à leur propre format) dans un PDF seulement.</summary>
        public static bool Carries(string format, ItemKind kind)
        {
            if (kind == ItemKind.Text) return true;
            if (kind == ItemKind.Sheet) return format != Epub;
            if (kind == ItemKind.Plan || kind == ItemKind.MindMap || kind == ItemKind.Map) return format == Pdf;
            return false;
        }
    }

    /// <summary>Le format de page d'un export.</summary>
    public static class ExportPages
    {
        public const string A4 = "a4";         // tout en A4, marges égales
        public const string Source = "source"; // chaque élément garde sa mise en page
        public const string Book = "book";     // le gabarit intérieur du livre

        public static string Normalize(string pages)
        {
            return pages == Source || pages == Book ? pages : A4;
        }

        /// <summary>L'A4 des exports : 25 mm tout autour, sans miroir, folio centré.</summary>
        public static PageSetup A4Setup()
        {
            return new PageSetup
            {
                PageWidthMm = 210, PageHeightMm = 297,
                MarginTopMm = 25, MarginBottomMm = 25, MarginLeftMm = 25, MarginRightMm = 25,
                FooterPageNumbers = true
            };
        }

        /// <summary>La même page, marges de côté égales (« sans miroir ») :
        /// petit fond et grand fond prennent leur moyenne.</summary>
        public static PageSetup Symmetric(PageSetup setup)
        {
            var copy = (setup ?? new PageSetup()).Clone();
            var side = (copy.MarginLeftMm + copy.MarginRightMm) / 2;
            copy.MarginLeftMm = side;
            copy.MarginRightMm = side;
            return copy;
        }

        /// <summary>« A5 », « A4 », sinon « 148 × 210 mm ».</summary>
        public static string Describe(PageSetup setup)
        {
            if (setup == null) return "";
            var w = Math.Min(setup.PageWidthMm, setup.PageHeightMm);
            var h = Math.Max(setup.PageWidthMm, setup.PageHeightMm);
            string name = null;
            if (Near(w, 210) && Near(h, 297)) name = "A4";
            else if (Near(w, 148) && Near(h, 210)) name = "A5";
            else if (Near(w, 105) && Near(h, 148)) name = "A6";
            else if (Near(w, 297) && Near(h, 420)) name = "A3";
            else if (Near(w, 110) && Near(h, 178)) name = "poche";
            if (name != null) return setup.PageWidthMm > setup.PageHeightMm ? name + " paysage" : name;
            return Number(setup.PageWidthMm) + " × " + Number(setup.PageHeightMm) + " mm";
        }

        public static bool SameSize(PageSetup a, PageSetup b)
        {
            if (a == null || b == null) return a == b;
            return Near(a.PageWidthMm, b.PageWidthMm) && Near(a.PageHeightMm, b.PageHeightMm);
        }

        private static bool Near(double a, double b) { return Math.Abs(a - b) < 0.6; }
        private static string Number(double value) { return value.ToString("0.#", CultureInfo.GetCultureInfo("fr-FR")); }
    }

    /// <summary>UN PRÉRÉGLAGE D'EXPORT : le format et toutes ses options —
    /// jamais l'ampleur (ce qu'on exporte), jamais les informations du livre.</summary>
    public class ExportPreset
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Name = "Préréglage";
        public string Category = ExportPresets.CategoryCustom;
        public string Note = "";
        public bool BuiltIn;

        public string Format = ExportFormats.Docx;
        public string Pages = ExportPages.A4;

        // --- Structure
        public bool TitlePage;
        public bool ChapterHeadings = true;   // le titre de chaque écrit en tête (dès deux écrits ; toujours dans un EPUB)
        public bool NumberChapters;
        public bool PageBreakPerText = true;  // sinon les écrits s'enchaînent
        /// <summary>Le séparateur de scène du livre ENTRE deux écrits qui
        /// s'enchaînent sans saut de page (2.1.0, 28/12, Rémi). ÉTEINT
        /// d'office : il AJOUTE des caractères au texte exporté, ce que la
        /// maquette ne prévoit pas — avant, il venait tout seul dès que
        /// « nouvelle page » était décoché.</summary>
        public bool SceneSeparators;
        public bool SeparatesTexts { get { return SceneSeparators && !PageBreakPerText; } }
        public bool RectoStarts;              // chaque écrit ouvre une belle page
        public bool DropBlankPages;           // retirer les pleines pages blanches (exclut RectoStarts) — 20/11
        // Le rendu par niveau (20/11) : un titre à chaque changement de genre, de livre, de dossier, de sous-dossier.
        public bool SplitTypes, SplitBooks, SplitFolders, SplitSubfolders;
        public bool SplitOwnPage = true;      // ces titres occupent leur propre page ; sinon ils coiffent ce qui suit

        // --- Typographie et pages
        public bool HeadersFooters;           // les en-têtes et pieds des gabarits ; sinon un folio centré
        public bool PlainMargins;             // marges de côté égales, sans miroir
        public double MaxFontPt;              // 0 = libre ; sinon toute police plus grande y revient
        public double LineSpacing;            // 0 = celui des styles ; sinon ce multiple du corps (1,25…)
        public bool Comments = true;          // Word : les annotations partent en commentaires
        public bool UniformColor;             // tout le texte d'une seule couleur, l'encre (04/12) : un passage coloré oublié dans un gros manuscrit

        // --- PDF
        public bool Links;                    // liens cliquables entre les éléments exportés
        public bool Outline;                  // signets (le volet de navigation du lecteur PDF)
        public double BleedMm;
        public bool BookBleed;                // le fond perdu du livre plutôt que BleedMm
        public bool CropMarks, BleedGuides, Cmyk, Booklet;
        public bool PdfX;                     // le fichier se déclare PDF/X-1a:2003 (CMJN seulement) — 20/11

        // --- EPUB
        public bool Cover;
        public bool DropCaps;                 // une lettrine ouvre chaque chapitre
        public bool OpeningSmallCaps;         // ses premiers mots en petites capitales
        public bool Kindle;                   // le profil Kindle : ce qu'Amazon demande à un EPUB

        // --- Contrôles
        public bool CheckConsistency;         // avertir avant d'exporter (formats mêlés, informations manquantes)

        // ---- fichiers (20/11)
        public bool OneFilePerText;           // un fichier par élément, dans un dossier, au lieu d'un seul
        public string FileNamePattern = ExportFiles.DefaultPattern; // « {n} - {titre} »

        public ExportPreset Clone() { return (ExportPreset)MemberwiseClone(); }

        /// <summary>Les belles pages posent des pages blanches, « retirer les
        /// pages blanches » les ôte : l'un exclut l'autre — la belle page gagne.</summary>
        public bool Recto { get { return RectoStarts && PageBreakPerText; } }
        public bool DropBlanks { get { return DropBlankPages && !RectoStarts; } }
        public bool SplitsLevels { get { return SplitTypes || SplitBooks || SplitFolders || SplitSubfolders; } }

        /// <summary>L'empreinte des OPTIONS (ni nom, ni note) : deux préréglages
        /// de même empreinte exportent pareil — c'est ce qui dit « modifié ».</summary>
        public string Signature()
        {
            var sb = new StringBuilder();
            sb.Append(ExportFormats.Normalize(Format)).Append('|').Append(ExportPages.Normalize(Pages));
            foreach (var flag in new[] { TitlePage, ChapterHeadings, NumberChapters, PageBreakPerText, RectoStarts, HeadersFooters, PlainMargins, Comments, Links, Outline, BookBleed, CropMarks, BleedGuides, Cmyk, Booklet, Cover, CheckConsistency,
                DropBlankPages, SplitTypes, SplitBooks, SplitFolders, SplitSubfolders, SplitOwnPage, DropCaps, OpeningSmallCaps, Kindle, PdfX, OneFilePerText, UniformColor })
                sb.Append(flag ? '1' : '0');
            if (SeparatesTexts) sb.Append("|sep");
            sb.Append('|').Append(MaxFontPt.ToString("0.##", CultureInfo.InvariantCulture))
              .Append('|').Append(LineSpacing.ToString("0.##", CultureInfo.InvariantCulture))
              .Append('|').Append(BleedMm.ToString("0.##", CultureInfo.InvariantCulture));
            if (OneFilePerText) sb.Append('|').Append(ExportFiles.Normalize(FileNamePattern));
            return sb.ToString();
        }

        public Dictionary<string, object> ToJson()
        {
            var o = new Dictionary<string, object>();
            o["id"] = Id; o["name"] = Name; o["note"] = Note ?? "";
            o["format"] = ExportFormats.Normalize(Format); o["pages"] = ExportPages.Normalize(Pages);
            o["titlePage"] = TitlePage; o["chapterHeadings"] = ChapterHeadings; o["numberChapters"] = NumberChapters;
            o["pageBreakPerText"] = PageBreakPerText; o["rectoStarts"] = RectoStarts;
            if (SceneSeparators) o["sceneSeparators"] = true;
            o["headersFooters"] = HeadersFooters; o["plainMargins"] = PlainMargins;
            o["maxFontPt"] = MaxFontPt; o["lineSpacing"] = LineSpacing; o["comments"] = Comments; o["uniformColor"] = UniformColor;
            o["links"] = Links; o["outline"] = Outline;
            o["bleedMm"] = BleedMm; o["bookBleed"] = BookBleed; o["cropMarks"] = CropMarks; o["bleedGuides"] = BleedGuides;
            o["cmyk"] = Cmyk; o["booklet"] = Booklet; o["cover"] = Cover; o["checkConsistency"] = CheckConsistency;
            o["dropBlankPages"] = DropBlankPages; o["splitTypes"] = SplitTypes; o["splitBooks"] = SplitBooks;
            o["splitFolders"] = SplitFolders; o["splitSubfolders"] = SplitSubfolders; o["splitOwnPage"] = SplitOwnPage;
            o["pdfX"] = PdfX; o["dropCaps"] = DropCaps; o["openingSmallCaps"] = OpeningSmallCaps; o["kindle"] = Kindle;
            o["oneFilePerText"] = OneFilePerText; o["fileNamePattern"] = ExportFiles.Normalize(FileNamePattern);
            return o;
        }

        public static ExportPreset FromJson(object node)
        {
            var o = Json.AsObject(node);
            if (o == null) return null;
            var preset = new ExportPreset();
            var id = Json.AsString(Json.Field(o, "id"));
            if (!string.IsNullOrEmpty(id)) preset.Id = id;
            var name = (Json.AsString(Json.Field(o, "name")) ?? "").Trim();
            if (name.Length > 0) preset.Name = name;
            preset.Note = Json.AsString(Json.Field(o, "note")) ?? "";
            preset.Format = ExportFormats.Normalize(Json.AsString(Json.Field(o, "format")));
            preset.Pages = ExportPages.Normalize(Json.AsString(Json.Field(o, "pages")));
            preset.TitlePage = Json.AsBool(Json.Field(o, "titlePage"), false);
            preset.ChapterHeadings = Json.AsBool(Json.Field(o, "chapterHeadings"), true);
            preset.NumberChapters = Json.AsBool(Json.Field(o, "numberChapters"), false);
            preset.PageBreakPerText = Json.AsBool(Json.Field(o, "pageBreakPerText"), true);
            preset.RectoStarts = Json.AsBool(Json.Field(o, "rectoStarts"), false);
            preset.SceneSeparators = Json.AsBool(Json.Field(o, "sceneSeparators"), false);
            preset.HeadersFooters = Json.AsBool(Json.Field(o, "headersFooters"), false);
            preset.PlainMargins = Json.AsBool(Json.Field(o, "plainMargins"), false);
            preset.MaxFontPt = Math.Max(0, Math.Min(72, Json.AsDouble(Json.Field(o, "maxFontPt"), 0)));
            preset.LineSpacing = Math.Max(0, Math.Min(3, Json.AsDouble(Json.Field(o, "lineSpacing"), 0)));
            preset.UniformColor = Json.AsBool(Json.Field(o, "uniformColor"), false);
            preset.Comments = Json.AsBool(Json.Field(o, "comments"), true);
            preset.Links = Json.AsBool(Json.Field(o, "links"), false);
            preset.Outline = Json.AsBool(Json.Field(o, "outline"), false);
            preset.BleedMm = Math.Max(0, Math.Min(20, Json.AsDouble(Json.Field(o, "bleedMm"), 0)));
            preset.BookBleed = Json.AsBool(Json.Field(o, "bookBleed"), false);
            preset.CropMarks = Json.AsBool(Json.Field(o, "cropMarks"), false);
            preset.BleedGuides = Json.AsBool(Json.Field(o, "bleedGuides"), false);
            preset.Cmyk = Json.AsBool(Json.Field(o, "cmyk"), false);
            preset.Booklet = Json.AsBool(Json.Field(o, "booklet"), false);
            preset.Cover = Json.AsBool(Json.Field(o, "cover"), false);
            preset.CheckConsistency = Json.AsBool(Json.Field(o, "checkConsistency"), false);
            preset.DropBlankPages = Json.AsBool(Json.Field(o, "dropBlankPages"), false) && !preset.RectoStarts;
            preset.SplitTypes = Json.AsBool(Json.Field(o, "splitTypes"), false);
            preset.SplitBooks = Json.AsBool(Json.Field(o, "splitBooks"), false);
            preset.SplitFolders = Json.AsBool(Json.Field(o, "splitFolders"), false);
            preset.SplitSubfolders = Json.AsBool(Json.Field(o, "splitSubfolders"), false);
            preset.SplitOwnPage = Json.AsBool(Json.Field(o, "splitOwnPage"), true);
            preset.DropCaps = Json.AsBool(Json.Field(o, "dropCaps"), false);
            preset.OpeningSmallCaps = Json.AsBool(Json.Field(o, "openingSmallCaps"), false);
            preset.Kindle = Json.AsBool(Json.Field(o, "kindle"), false);
            preset.PdfX = Json.AsBool(Json.Field(o, "pdfX"), false);
            preset.OneFilePerText = Json.AsBool(Json.Field(o, "oneFilePerText"), false);
            preset.FileNamePattern = ExportFiles.Normalize(Json.AsString(Json.Field(o, "fileNamePattern")));
            preset.Category = ExportPresets.CategoryCustom;
            preset.BuiltIn = false;
            return preset;
        }
    }

    /// <summary>Les préréglages de la maison, rangés par catégorie.</summary>
    public static class ExportPresets
    {
        public const string CategoryTexts = "Adapté aux textes";
        public const string CategoryMixed = "Export de plusieurs types de documents";
        public const string CategoryBooks = "Livres";
        public const string CategorySheets = "Encyclopédie & Fiches";
        public const string CategoryCustom = "Mes préréglages";

        public const string WordA4 = "word-a4", WordLayout = "word-layout", PdfA4 = "pdf-a4", Epub = "epub", Bfp = "bfp",
            Bat = "bat", EpubPublish = "epub-publish", EpubKindle = "epub-kindle", Manuscript = "manuscript", EncyclopediaPdf = "encyclopedia-pdf";

        /// <summary>L'ordre des catégories dans la liste.</summary>
        public static readonly string[] Categories = { CategoryTexts, CategoryMixed, CategoryBooks, CategorySheets, CategoryCustom };

        public static List<ExportPreset> BuiltIn()
        {
            var list = new List<ExportPreset>();
            list.Add(new ExportPreset
            {
                Id = WordA4, Name = "Document Word A4", Category = CategoryTexts, BuiltIn = true,
                Note = "Un fichier Word en A4, marges égales, à relire ou à envoyer. Les styles suivent ; la mise en page propre à chaque texte, non. Les plans et les cartes mentales n'y entrent pas.",
                Format = ExportFormats.Docx, Pages = ExportPages.A4
            });
            list.Add(new ExportPreset
            {
                Id = WordLayout, Name = "Document Word mis en forme", Category = CategoryTexts, BuiltIn = true,
                Note = "Conserve la mise en page des textes : chaque écrit garde son format de page, ses marges et ses colonnes (une section Word par mise en page). Les en-têtes et pieds des gabarits ne passent pas dans Word.",
                Format = ExportFormats.Docx, Pages = ExportPages.Source
            });
            list.Add(new ExportPreset
            {
                Id = PdfA4, Name = "PDF A4", Category = CategoryTexts, BuiltIn = true,
                Note = "Un PDF de lecture en A4, polices incorporées, folio centré, pagination continue. Pour l'écran ou l'imprimante de bureau — pas pour un imprimeur.",
                Format = ExportFormats.Pdf, Pages = ExportPages.A4, Outline = true
            });
            list.Add(new ExportPreset
            {
                Id = Epub, Name = "EPUB", Category = CategoryTexts, BuiltIn = true,
                Note = "Un EPUB 3 sans apprêt, pour lire sur liseuse : le texte recoule, les formats de page et les folios n'ont pas cours. Les fiches, plans et cartes mentales n'y entrent pas.",
                Format = ExportFormats.Epub
            });
            list.Add(new ExportPreset
            {
                Id = Bfp, Name = "BFP — Big Fat PDF", Category = CategoryMixed, BuiltIn = true,
                Note = "Un seul PDF pour tout : écrits, fiches, plans, cartes mentales. Chaque élément garde sa mise en forme et son format — les pages n'ont donc pas toutes la même taille. Une archive à feuilleter, pas un fichier d'imprimeur.",
                Format = ExportFormats.Pdf, Pages = ExportPages.Source, HeadersFooters = true, Links = true, Outline = true,
                SplitTypes = true, SplitBooks = true, SplitFolders = true, SplitSubfolders = true, SplitOwnPage = false
            });
            list.Add(new ExportPreset
            {
                Id = Bat, Name = "BAT Imprimeur", Category = CategoryBooks, BuiltIn = true,
                Note = "L'ancien bouton « Publier » : le livre au format de son gabarit, chaque écrit en belle page, CMJN FOGRA39, traits de coupe et fond perdu du livre. Avertit si l'ampleur mêle plusieurs formats ou déborde du livre.",
                Format = ExportFormats.Pdf, Pages = ExportPages.Book, ChapterHeadings = false, RectoStarts = true, HeadersFooters = true,
                BookBleed = true, CropMarks = true, Cmyk = true, PdfX = true, CheckConsistency = true
            });
            list.Add(new ExportPreset
            {
                Id = EpubPublish, Name = "EPUB Publiable", Category = CategoryBooks, BuiltIn = true,
                Note = "L'EPUB du livre prêt pour les librairies en ligne : titre, auteur·ice, éditeur, ISBN. Avertit s'il manque une information ou si l'ampleur déborde du livre. La couverture n'y est mise que si vous la cochez (onglet « Livre »).",
                // LA COUVERTURE EST DÉCOCHÉE D'OFFICE (29/12, Rémi) : celle de Marabook est un ajout cosmétique —
                // la couverture finale (BAT, fonds perdus) ne vit pas dans le logiciel. Elle se coche à la demande.
                Format = ExportFormats.Epub, Cover = false, CheckConsistency = true
            });
            list.Add(new ExportPreset
            {
                Id = EpubKindle, Name = "EPUB pour Kindle", Category = CategoryBooks, BuiltIn = true,
                Note = "L'EPUB du livre tel qu'Amazon le demande : la couverture déclarée sans page de couverture en double, le corps du texte qui laisse au lecteur sa police, sa taille et son interligne. Avertit s'il manque une information ; si vous y mettez la couverture (onglet « Livre »), avertit quand elle est trop petite.",
                Format = ExportFormats.Epub, Cover = false, CheckConsistency = true, Kindle = true
            });
            list.Add(new ExportPreset
            {
                Id = Manuscript, Name = "PDF Manuscrit papier", Category = CategoryBooks, BuiltIn = true,
                Note = "Le manuscrit à imprimer pour pas cher et à lire sans effort : A4, marges égales sans miroir, interligne 1,25, aucune police au-dessus de 12 points, une seule pagination d'un bout à l'autre, aucune page blanche. Pour les maisons d'édition et les comités de lecture.",
                Format = ExportFormats.Pdf, Pages = ExportPages.A4, TitlePage = true, PlainMargins = true, MaxFontPt = 12, LineSpacing = 1.25, DropBlankPages = true
            });
            list.Add(new ExportPreset
            {
                Id = EncyclopediaPdf, Name = "PDF Encyclopédique", Category = CategorySheets, BuiltIn = true,
                Note = "Les fiches en un PDF qui se parcourt : les liens entre fiches, les relations et les signets sont cliquables. Pensé pour les fiches — les écrits y entrent aussi, leurs liens vers les fiches exportées restent vivants.",
                Format = ExportFormats.Pdf, Pages = ExportPages.A4, Links = true, Outline = true
            });
            return list;
        }

        public static ExportPreset Find(IEnumerable<ExportPreset> presets, string id)
        {
            if (presets != null && id != null)
                foreach (var preset in presets) if (preset.Id == id) return preset;
            return null;
        }

        /// <summary>Un nom libre parmi ceux-là : « Nom », « Nom (2) »…</summary>
        public static string FreeName(IEnumerable<ExportPreset> presets, string wanted)
        {
            wanted = (wanted ?? "").Trim();
            if (wanted.Length == 0) wanted = "Mon préréglage";
            var name = wanted;
            for (var n = 2; ; n++)
            {
                var taken = false;
                foreach (var preset in presets)
                    if (string.Equals(preset.Name, name, StringComparison.CurrentCultureIgnoreCase)) { taken = true; break; }
                if (!taken) return name;
                name = wanted + " (" + n + ")";
            }
        }
    }

    /// <summary>Les informations du livre portées par un export : pré-remplies
    /// depuis le livre de l'ampleur, toujours modifiables dans le gestionnaire.</summary>
    public class ExportMeta
    {
        public string Title = "", Subtitle = "", Author = "", Publisher = "", Collection = "", Isbn = "", Year = "", Language = "fr";
        public string CoverImageId; // l'image de couverture (magasin du projet), null = aucune

        public ExportMeta Clone() { return (ExportMeta)MemberwiseClone(); }

        /// <summary>La ligne d'édition de la page de titre : éditeur — collection — année — ISBN.</summary>
        public string Colophon()
        {
            var parts = new List<string>();
            foreach (var part in new[] { Publisher, Collection, Year, string.IsNullOrEmpty((Isbn ?? "").Trim()) ? "" : "ISBN " + Isbn.Trim() })
                if (!string.IsNullOrEmpty((part ?? "").Trim())) parts.Add(part.Trim());
            return string.Join(" — ", parts.ToArray());
        }

        /// <summary>Pré-remplies depuis le livre (onglet Édition) et les
        /// défauts de l'auteur ; sans livre, le titre donné et l'auteur.</summary>
        public static ExportMeta For(Project project, BinderItem book, string fallbackTitle)
        {
            var meta = new ExportMeta();
            var info = book != null && book.Kind == ItemKind.Book ? book.Book : null;
            meta.Title = book != null && book.Kind == ItemKind.Book ? BookInfo.TitleOf(book) : (fallbackTitle ?? "");
            if (info != null)
            {
                meta.Subtitle = info.Subtitle ?? "";
                meta.Publisher = info.Publisher ?? "";
                meta.Collection = info.Collection ?? "";
                meta.Isbn = info.Isbn ?? "";
                meta.Year = info.Year ?? "";
            }
            meta.Author = Defaults.Or(info != null ? info.AuthorOverride : "", Defaults.Or(project != null ? project.Author : "", Defaults.Author));
            if (info != null && meta.Publisher.Length == 0) meta.Publisher = Defaults.Publisher ?? "";
            if (info != null && meta.Collection.Length == 0) meta.Collection = Defaults.Collection ?? "";
            if (book != null && book.ImageId != null && project != null && project.FindImage(book.ImageId) != null) meta.CoverImageId = book.ImageId;
            return meta;
        }

        /// <summary>Reporte ces informations dans le livre ; vrai si quelque chose a changé.</summary>
        public bool ApplyTo(BinderItem book, Project project)
        {
            if (book == null || book.Kind != ItemKind.Book) return false;
            if (book.Book == null) book.Book = new BookInfo();
            var info = book.Book;
            var changed = false;
            var title = (Title ?? "").Trim();
            if (title != BookInfo.TitleOf(book)) { info.Title = title == (book.Title ?? "").Trim() ? "" : title; changed = true; }
            changed |= Set(ref info.Subtitle, Subtitle);
            changed |= Set(ref info.Publisher, Publisher);
            changed |= Set(ref info.Collection, Collection);
            changed |= Set(ref info.Isbn, Isbn);
            changed |= Set(ref info.Year, Year);
            var author = (Author ?? "").Trim();
            var inherited = Defaults.Or(project != null ? project.Author : "", Defaults.Author);
            var wanted = author == inherited ? "" : author;
            if ((info.AuthorOverride ?? "") != wanted && author != Defaults.Or(info.AuthorOverride, inherited)) { info.AuthorOverride = wanted; changed = true; }
            return changed;
        }

        private static bool Set(ref string field, string value)
        {
            value = (value ?? "").Trim();
            if ((field ?? "") == value) return false;
            field = value;
            return true;
        }
    }

    /// <summary>LE FILTRE DE L'AMPLEUR (20/11) : parmi ce qui est coché, ne
    /// garder que les écrits d'un statut, que les éléments d'un tag, ou tout
    /// sauf ceux d'un tag. Comme l'ampleur, il ne fait jamais partie d'un préréglage.</summary>
    public class ExportFilter
    {
        public string OnlyStatus;   // une clé de TextStatus ; null = tous — ne vaut que pour les écrits
        public string OnlyTag;      // null = tous
        public string ExceptTag;    // null = aucun

        public bool IsEmpty { get { return string.IsNullOrEmpty(OnlyStatus) && string.IsNullOrEmpty(OnlyTag) && string.IsNullOrEmpty(ExceptTag); } }

        public static bool HasTag(BinderItem item, string tag)
        {
            if (item == null || string.IsNullOrEmpty(tag)) return false;
            foreach (var have in item.Tags)
                if (string.Equals((have ?? "").Trim(), tag.Trim(), StringComparison.CurrentCultureIgnoreCase)) return true;
            return false;
        }

        public bool Keeps(BinderItem item)
        {
            if (item == null) return false;
            if (!string.IsNullOrEmpty(OnlyStatus) && item.Kind == ItemKind.Text && (item.Status ?? "") != OnlyStatus) return false;
            if (!string.IsNullOrEmpty(OnlyTag) && !HasTag(item, OnlyTag)) return false;
            if (!string.IsNullOrEmpty(ExceptTag) && HasTag(item, ExceptTag)) return false;
            return true;
        }

        /// <summary>« écrits au statut Terminé, sauf le tag « brouillon » ».</summary>
        public string Describe()
        {
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(OnlyStatus)) parts.Add("écrits au statut « " + TextStatus.Label(OnlyStatus) + " »");
            if (!string.IsNullOrEmpty(OnlyTag)) parts.Add("tag « " + OnlyTag + " » seulement");
            if (!string.IsNullOrEmpty(ExceptTag)) parts.Add("sauf le tag « " + ExceptTag + " »");
            return string.Join(", ", parts.ToArray());
        }

        /// <summary>Les tags portés par les éléments exportables du projet, triés.</summary>
        public static List<string> TagsOf(Project project)
        {
            var tags = new List<string>();
            foreach (var item in ExportPlan.ReadingOrder(project))
            {
                if (item.Kind != ItemKind.Text && item.Kind != ItemKind.Sheet && item.Kind != ItemKind.Plan && item.Kind != ItemKind.MindMap && item.Kind != ItemKind.Map) continue;
                var root = item.RootCategory();
                if (root != null && root.CategoryKey == Project.KeyTrash) continue;
                foreach (var tag in item.Tags)
                {
                    var name = (tag ?? "").Trim();
                    if (name.Length == 0) continue;
                    var known = false;
                    foreach (var have in tags) if (string.Equals(have, name, StringComparison.CurrentCultureIgnoreCase)) { known = true; break; }
                    if (!known) tags.Add(name);
                }
            }
            tags.Sort(StringComparer.CurrentCultureIgnoreCase);
            return tags;
        }
    }

    /// <summary>Une remarque du plan : ce qui sera écarté, ce qui cloche.</summary>
    public class ExportWarning
    {
        public const int Info = 0, Warn = 1;
        public int Level;
        public string Text = "";
        public string Detail = "";
    }

    /// <summary>LE PLAN D'UN EXPORT : l'ampleur (des identifiants d'éléments)
    /// confrontée au préréglage — ce qui part, dans l'ordre de la Pile, ce que
    /// le format écarte, et les remarques.</summary>
    public class ExportPlan
    {
        public readonly List<BinderItem> Texts = new List<BinderItem>();
        public readonly List<BinderItem> Sheets = new List<BinderItem>();
        public readonly List<BinderItem> Plans = new List<BinderItem>();
        public readonly List<BinderItem> MindMaps = new List<BinderItem>();
        public readonly List<BinderItem> Maps = new List<BinderItem>();      // les cartes du monde, en image (20/11)
        public readonly List<BinderItem> Skipped = new List<BinderItem>();   // genre que le format ne porte pas
        public readonly List<BinderItem> Dynamic = new List<BinderItem>();   // pages dynamiques écartées (EPUB)
        public readonly List<BinderItem> Filtered = new List<BinderItem>();  // cochés, mais écartés par le filtre de l'ampleur
        public ExportFilter Filter;
        public readonly List<ExportWarning> Warnings = new List<ExportWarning>();
        /// <summary>Le livre qui contient TOUS les écrits du plan, sinon null.</summary>
        public BinderItem Book;
        /// <summary>Les livres touchés par l'ampleur.</summary>
        public readonly List<BinderItem> Books = new List<BinderItem>();

        public int Count { get { return Texts.Count + Sheets.Count + Plans.Count + MindMaps.Count + Maps.Count; } }
        public bool IsEmpty { get { return Count == 0; } }

        public int WarnCount
        {
            get { var n = 0; foreach (var w in Warnings) if (w.Level == ExportWarning.Warn) n++; return n; }
        }

        /// <summary>« 12 écrits, 3 fiches, 1 plan ».</summary>
        public string Summary()
        {
            var parts = new List<string>();
            Count1(parts, Texts.Count, "écrit", "écrits");
            Count1(parts, Sheets.Count, "fiche", "fiches");
            Count1(parts, Plans.Count, "plan", "plans");
            Count1(parts, MindMaps.Count, "carte mentale", "cartes mentales");
            Count1(parts, Maps.Count, "carte", "cartes");
            return parts.Count == 0 ? "Rien à exporter" : string.Join(", ", parts.ToArray());
        }

        private static void Count1(List<string> parts, int count, string one, string many)
        {
            if (count > 0) parts.Add(count + " " + (count > 1 ? many : one));
        }

        /// <summary>Le nom de fichier proposé : le titre du livre, l'élément seul, sinon le projet.</summary>
        public string DefaultName(Project project, ExportMeta meta)
        {
            if (Count == 1)
            {
                if (Texts.Count == 1) return Texts[0].Title;
                if (Sheets.Count == 1) return Sheets[0].Title;
                if (Plans.Count == 1) return Plans[0].Title;
                return MindMaps.Count == 1 ? MindMaps[0].Title : Maps[0].Title;
            }
            if (meta != null && !string.IsNullOrEmpty((meta.Title ?? "").Trim())) return meta.Title.Trim();
            if (Book != null) return BookInfo.TitleOf(Book);
            return project == null || string.IsNullOrEmpty(project.Name) ? "export" : project.Name;
        }

        /// <summary>La mise en page d'un écrit pour ce préréglage.</summary>
        public static PageSetup PageOf(BinderItem text, Project project, ExportPreset preset)
        {
            var pages = ExportPages.Normalize(preset.Pages);
            PageSetup setup;
            if (pages == ExportPages.A4) setup = ExportPages.A4Setup();
            else if (pages == ExportPages.Book) setup = BookInfo.CountingPageFor(text, project);
            else setup = text.Page ?? BookInfo.CountingPageFor(text, project);
            if (preset.PlainMargins) setup = ExportPages.Symmetric(setup);
            return setup;
        }

        /// <summary>Les éléments du projet dans l'ORDRE DE LECTURE de la Pile
        /// (en profondeur : un livre, sa première partie, ses écrits, la partie
        /// suivante…) — Project.AllItems les rend par niveaux.</summary>
        public static List<BinderItem> ReadingOrder(Project project)
        {
            var list = new List<BinderItem>();
            if (project != null) foreach (var root in project.Roots) Walk(root, list);
            return list;
        }

        private static void Walk(BinderItem item, List<BinderItem> list)
        {
            list.Add(item);
            foreach (var child in item.Children) Walk(child, list);
        }

        public static ExportPlan Build(Project project, IEnumerable<string> itemIds, ExportPreset preset, ExportMeta meta, ExportFilter filter = null)
        {
            var plan = new ExportPlan { Filter = filter != null && !filter.IsEmpty ? filter : null };
            filter = plan.Filter;
            if (project == null || preset == null) return plan;
            var wanted = new HashSet<string>();
            if (itemIds != null) foreach (var id in itemIds) if (id != null) wanted.Add(id);
            var format = ExportFormats.Normalize(preset.Format);

            foreach (var item in ReadingOrder(project))
            {
                if (!wanted.Contains(item.Id)) continue;
                if (item.Kind != ItemKind.Text && item.Kind != ItemKind.Sheet && item.Kind != ItemKind.Plan && item.Kind != ItemKind.MindMap && item.Kind != ItemKind.Map) continue;
                if (item.Kind == ItemKind.Map && (item.Map == null || !item.Map.HasImage)) continue; // une carte sans image n'a rien à montrer
                var root = item.RootCategory();
                if (root != null && root.CategoryKey == Project.KeyTrash) continue;
                if (filter != null && !filter.Keeps(item)) { plan.Filtered.Add(item); continue; }
                if (!ExportFormats.Carries(format, item.Kind)) { plan.Skipped.Add(item); continue; }
                if (item.Kind == ItemKind.Text)
                {
                    if (format == ExportFormats.Epub && ExtraPages.IsDynamic(item)) { plan.Dynamic.Add(item); continue; }
                    plan.Texts.Add(item);
                }
                else if (item.Kind == ItemKind.Sheet) plan.Sheets.Add(item);
                else if (item.Kind == ItemKind.Plan) plan.Plans.Add(item);
                else if (item.Kind == ItemKind.Map) plan.Maps.Add(item);
                else plan.MindMaps.Add(item);
            }

            // Les livres de l'ampleur.
            var outside = 0;
            foreach (var text in plan.Texts)
            {
                var book = text.EnclosingBook();
                if (book == null) { outside++; continue; }
                if (!plan.Books.Contains(book)) plan.Books.Add(book);
            }
            if (plan.Books.Count == 1 && outside == 0) plan.Book = plan.Books[0];

            plan.Remark(project, preset, meta ?? new ExportMeta(), outside);
            return plan;
        }

        private void Add(int level, string text, string detail = "")
        {
            Warnings.Add(new ExportWarning { Level = level, Text = text, Detail = detail ?? "" });
        }

        /// <summary>Une image d'un écrit sous le standard d'impression.</summary>
        public class WeakImage
        {
            public BinderItem Text;
            public string Name = "";
            public double Ppi;
            public int Level; // ImageQuality.Under ou Low
        }

        /// <summary>Les images des écrits du plan qui s'imprimeraient sous
        /// 300 ppp, de la plus faible à la moins faible. La taille posée est
        /// ESTIMÉE sans composer (ImageQuality.EstimatedWidthPx) : la taille
        /// réglée par l'auteur, sinon l'image réduite à la zone de texte.</summary>
        public List<WeakImage> WeakImages(Project project, ExportPreset preset)
        {
            var weak = new List<WeakImage>();
            if (project == null) return weak;
            foreach (var text in Texts)
            {
                PageSetup setup = null;
                foreach (var paragraph in text.Document.Paragraphs)
                    foreach (var run in paragraph.Runs)
                    {
                        if (run.ImageId == null) continue;
                        var stored = project.FindImage(run.ImageId);
                        int width, height;
                        if (stored == null || stored.Bytes == null || !Platform.Images.TryGetSize(stored.Bytes, out width, out height)) continue;
                        if (VectorImage.IsSvg(stored.Bytes)) continue; // un dessin vectoriel est net à toute taille (A5 bis, 06/12)
                        if (setup == null) setup = PageOf(text, project, preset);
                        var contentHeight = (setup.PageHeightMm - setup.MarginTopMm - setup.MarginBottomMm) * PageSetup.PxPerMm;
                        var shown = ImageQuality.EstimatedWidthPx(run.Image, width, height, setup.ContentWidthPx, contentHeight,
                            setup.PageWidthPx, setup.PageHeightMm * PageSetup.PxPerMm);
                        var ppi = ImageQuality.EffectivePpi(width, shown);
                        var level = ImageQuality.Level(ppi);
                        if (level == ImageQuality.Good) continue;
                        weak.Add(new WeakImage { Text = text, Name = run.Image == null || string.IsNullOrEmpty(run.Image.Name) ? "image sans nom" : run.Image.Name, Ppi = ppi, Level = level });
                    }
            }
            weak.Sort(delegate(WeakImage a, WeakImage b) { return a.Ppi.CompareTo(b.Ppi); });
            return weak;
        }

        /// <summary>Les emplacements d'image restés vides (lot D, 05/12) : ils ne sortent dans aucun format.</summary>
        private void RemarkEmptySlots()
        {
            var empty = 0;
            BinderItem first = null;
            foreach (var text in Texts)
                foreach (var paragraph in text.Document.Paragraphs)
                    foreach (var run in paragraph.Runs)
                        if (run.IsImageSlot)
                        {
                            empty++;
                            if (first == null) first = text;
                        }
            if (empty == 0) return;
            Add(ExportWarning.Info, empty == 1 ? "1 emplacement d'image est resté vide : il ne sortira pas." : empty + " emplacements d'image sont restés vides : ils ne sortiront pas.",
                "Le premier est dans « " + first.Title + " ». Déposez-y une image, ou supprimez l'emplacement s'il ne sert plus.");
        }

        private void RemarkImageQuality(Project project, ExportPreset preset)
        {
            var weak = WeakImages(project, preset);
            if (weak.Count == 0) return;
            var low = 0;
            foreach (var image in weak) if (image.Level == ImageQuality.Low) low++;
            var listed = new List<string>();
            for (var i = 0; i < weak.Count && i < 4; i++)
                listed.Add("« " + weak[i].Name + " » (" + ImageQuality.PpiLabel(weak[i].Ppi) + ", dans « " + weak[i].Text.Title + " »)");
            var detail = string.Join(", ", listed.ToArray()) + (weak.Count > 4 ? "… et " + (weak.Count - 4) + (weak.Count - 4 > 1 ? " autres" : " autre") : "")
                + ". Réduisez l'image sur la page, ou remplacez-la par un fichier plus grand : le panneau de l'image dit sa résolution.";
            // Un fichier pour l'imprimeur (CMJN) : c'est un défaut ; ailleurs, une information.
            var level = preset.Cmyk ? ExportWarning.Warn : ExportWarning.Info;
            var text = weak.Count == 1 ? "1 image est sous les 300 ppp de l'impression" : weak.Count + " images sont sous les 300 ppp de l'impression";
            if (low > 0) text += low == weak.Count ? (low > 1 ? ", toutes en basse définition (moins de 150 ppp)" : ", en basse définition (moins de 150 ppp)") : ", dont " + low + " en basse définition (moins de 150 ppp)";
            Add(level, text + ".", detail);
        }

        private static string Names(IList<BinderItem> items, int max)
        {
            var names = new List<string>();
            for (var i = 0; i < items.Count && i < max; i++) names.Add("« " + items[i].Title + " »");
            var text = string.Join(", ", names.ToArray());
            return items.Count > max ? text + " et " + (items.Count - max) + " de plus" : text;
        }

        private void Remark(Project project, ExportPreset preset, ExportMeta meta, int outside)
        {
            var format = ExportFormats.Normalize(preset.Format);
            var pages = ExportPages.Normalize(preset.Pages);

            if (IsEmpty)
            {
                if (Skipped.Count + Dynamic.Count > 0) Add(ExportWarning.Warn, "Rien de ce qui est coché n'entre dans ce format.", "Onglet « Ampleur » : cochez ce qu'il faut exporter.");
                else if (Filtered.Count > 0) Add(ExportWarning.Warn, "Le filtre écarte tout ce qui est coché.", "Onglet « Ampleur », section « Filtrer » : " + Filter.Describe() + ".");
                else Add(ExportWarning.Warn, "Rien n'est coché dans l'ampleur.", "Onglet « Ampleur » : cochez ce qu'il faut exporter.");
            }
            else if (Filtered.Count > 0)
                Add(ExportWarning.Info, Filtered.Count + (Filtered.Count > 1 ? " éléments cochés sont écartés" : " élément coché est écarté") + " par le filtre : " + Names(Filtered, 4) + ".", "Filtre de l'ampleur : " + Filter.Describe() + ".");

            if (Skipped.Count > 0)
            {
                int sheets = 0, plans = 0, maps = 0;
                foreach (var item in Skipped)
                {
                    if (item.Kind == ItemKind.Sheet) sheets++;
                    else if (item.Kind == ItemKind.Plan) plans++;
                    else maps++;
                }
                var parts = new List<string>();
                Count1(parts, sheets, "fiche", "fiches");
                Count1(parts, plans, "plan", "plans");
                Count1(parts, maps, "carte mentale", "cartes mentales");
                Add(ExportWarning.Warn, "Écarté par le format " + ExportFormats.Short(format) + " : " + string.Join(", ", parts.ToArray()) + ".",
                    format == ExportFormats.Epub ? "Un EPUB ne porte que des écrits. Le « BFP — Big Fat PDF » prend tout." : "Les plans et les cartes mentales ne vivent que dans un PDF. Le « BFP — Big Fat PDF » prend tout.");
            }
            if (Dynamic.Count > 0)
                Add(ExportWarning.Info, "Pages dynamiques écartées : " + Names(Dynamic, 4) + ".", "Table des matières, index, notes de fin : leurs folios n'ont pas de sens dans un texte qui recoule.");

            // Les formats de page des écrits.
            if (ExportFormats.HasPages(format) && Texts.Count > 0)
            {
                if (pages == ExportPages.Book)
                {
                    if (Book == null)
                        Add(ExportWarning.Warn, Books.Count == 0 ? "Aucun livre dans l'ampleur : chaque écrit sera composé sur sa propre mise en page." : "L'ampleur déborde d'un seul livre" + (Books.Count > 1 ? " (" + Books.Count + " livres)" : "") + (outside > 0 ? " : " + outside + (outside > 1 ? " écrits hors livre" : " écrit hors livre") : "") + ".",
                            "Un BAT se fait livre par livre : le gabarit, les folios et les belles pages sont ceux d'un livre.");
                    var odd = new List<BinderItem>();
                    foreach (var text in Texts)
                    {
                        var book = text.EnclosingBook();
                        if (book == null || book.Book == null || text.Page == null) continue;
                        if (!text.Page.SameLayout(book.Book.Template)) odd.Add(text);
                    }
                    if (odd.Count > 0)
                        Add(ExportWarning.Warn, odd.Count + (odd.Count > 1 ? " écrits n'ont pas" : " écrit n'a pas") + " la mise en page du gabarit : " + Names(odd, 4) + ".",
                            "Ils seront composés au gabarit du livre — leur pagination peut différer de ce que montre l'éditeur.");
                    if (Book != null)
                    {
                        var all = new List<BinderItem>();
                        BookFlow.Texts(Book, all);
                        if (all.Count > Texts.Count)
                            Add(ExportWarning.Warn, "Le livre n'est pas entier : " + Texts.Count + " de ses " + all.Count + " écrits.", "Les folios et la table des matières supposent le livre complet.");
                    }
                }
                else
                {
                    var distinct = new List<PageSetup>();
                    var counts = new List<int>();
                    foreach (var text in Texts)
                    {
                        var own = text.Page ?? BookInfo.CountingPageFor(text, project);
                        var found = -1;
                        for (var i = 0; i < distinct.Count; i++) if (ExportPages.SameSize(distinct[i], own)) { found = i; break; }
                        if (found < 0) { distinct.Add(own); counts.Add(1); }
                        else counts[found]++;
                    }
                    if (pages == ExportPages.A4)
                    {
                        var reflowed = 0;
                        var a4 = ExportPages.A4Setup();
                        for (var i = 0; i < distinct.Count; i++) if (!ExportPages.SameSize(distinct[i], a4)) reflowed += counts[i];
                        if (reflowed > 0)
                            Add(ExportWarning.Info, reflowed + (reflowed > 1 ? " écrits ne sont pas en A4 : ils seront recoulés" : " écrit n'est pas en A4 : il sera recoulé") + " en A4.",
                                "Pour garder leur format : « Document Word mis en forme » ou « BFP — Big Fat PDF ».");
                    }
                    else if (distinct.Count > 1)
                    {
                        var labels = new List<string>();
                        for (var i = 0; i < distinct.Count; i++) labels.Add(counts[i] + " en " + ExportPages.Describe(distinct[i]));
                        Add(preset.CheckConsistency ? ExportWarning.Warn : ExportWarning.Info, "Plusieurs formats de page : " + string.Join(", ", labels.ToArray()) + ".",
                            format == ExportFormats.Pdf ? "Le PDF aura des pages de tailles différentes." : "Le document Word aura une section par format.");
                    }
                }
            }

            if (preset.Booklet && format == ExportFormats.Pdf && (Sheets.Count + Plans.Count + MindMaps.Count + Maps.Count > 0 || preset.Links || pages == ExportPages.Source))
                Add(ExportWarning.Info, "L'imposition en cahier ne vaut que pour un texte d'un seul format, sans liens : elle sera ignorée si l'export en mêle plusieurs.");

            // PDF/X-1a (20/11) : ce qu'il exige, ce qu'il retire, et le profil de la condition d'impression.
            if (format == ExportFormats.Pdf && preset.PdfX)
            {
                if (!preset.Cmyk)
                    Add(ExportWarning.Warn, "PDF/X-1a ne vaut qu'en CMJN : le fichier sortira en RVB, sans se déclarer PDF/X.", "Onglet « Impression » : choisissez le profil « CMJN — Coated FOGRA39 ».");
                else
                {
                    if (preset.Links) Add(ExportWarning.Info, "PDF/X-1a interdit les liens cliquables : ils ne seront pas posés.", "Les signets restent. Pour garder les liens, décochez « Conforme PDF/X-1a ».");
                    var profile = Marabook.Print.IccProfiles.FindFogra39();
                    if (profile == null)
                        Add(ExportWarning.Info, "Le profil ICC livré avec Marabook est introuvable ou abîmé : la condition d'impression sera déclarée par son nom enregistré.",
                            "PDF/X-1a l'admet pour FOGRA39, et la plupart des imprimeurs aussi. Réinstaller Marabook rend le profil.");
                }
            }

            // La résolution des images (lot A des images, 05/12) : le standard d'impression est 300 ppp.
            if (format == ExportFormats.Pdf) RemarkImageQuality(project, preset);
            RemarkEmptySlots();

            if (preset.MaxFontPt > 0 && Texts.Count > 0)
            {
                var limit = preset.MaxFontPt * 4.0 / 3.0 + 0.01;
                var big = 0;
                foreach (var style in project.Styles.Styles) if (!style.IsSeparator && style.FontSize > limit) big++;
                if (big > 0)
                    Add(ExportWarning.Info, big + (big > 1 ? " styles dépassent " : " style dépasse ") + preset.MaxFontPt.ToString("0.#", CultureInfo.GetCultureInfo("fr-FR")) + " points : ramené" + (big > 1 ? "s" : "") + " à cette taille dans l'export.");
            }

            // Les informations du livre.
            if (format == ExportFormats.Epub)
            {
                if (preset.CheckConsistency)
                {
                    if (Books.Count > 1 || (Books.Count == 1 && outside > 0))
                        Add(ExportWarning.Warn, "L'ampleur déborde d'un seul livre.", "Un EPUB publiable porte un livre, ses métadonnées et sa couverture.");
                    if (Book != null)
                    {
                        var plan = Epub.Plan(project, Book);
                        if (plan.Chapters.Count > Texts.Count)
                            Add(ExportWarning.Warn, "Le livre n'est pas entier : " + Texts.Count + " de ses " + plan.Chapters.Count + " écrits.");
                    }
                    var missing = new List<string>();
                    if (string.IsNullOrEmpty((meta.Title ?? "").Trim())) missing.Add("le titre");
                    if (string.IsNullOrEmpty((meta.Author ?? "").Trim())) missing.Add("l'auteur·ice");
                    if (missing.Count > 0) Add(ExportWarning.Warn, "Il manque " + string.Join(" et ", missing.ToArray()) + ".", "Onglet « Livre ».");
                    if (preset.Cover && (meta.CoverImageId == null || project.FindImage(meta.CoverImageId) == null))
                        Add(ExportWarning.Warn, "Pas de couverture.", "Posez l'image du livre dans son onglet Édition, puis choisissez-la dans l'onglet « Livre ».");
                    if (string.IsNullOrEmpty((meta.Isbn ?? "").Trim()))
                        Add(ExportWarning.Info, "Pas d'ISBN : un identifiant unique sera généré.", "Les librairies en ligne en demandent souvent un.");
                }
                if (preset.Kindle)
                {
                    // Ce qu'Amazon regarde en premier : la couverture (au moins 1 000 px de grand côté, 2 560 × 1 600 conseillés).
                    var cover = preset.Cover && meta.CoverImageId != null ? project.FindImage(meta.CoverImageId) : null;
                    int width, height;
                    if (cover != null && cover.Bytes != null && ImageHeader.TryReadSize(cover.Bytes, out width, out height))
                    {
                        var longest = Math.Max(width, height);
                        if (longest < 1000)
                            Add(ExportWarning.Warn, "Couverture trop petite pour Kindle : " + width + " × " + height + " px.", "Amazon demande au moins 1 000 px sur le grand côté, et conseille 2 560 × 1 600.");
                        else if (longest < 2560)
                            Add(ExportWarning.Info, "Couverture de " + width + " × " + height + " px : acceptée, mais Amazon conseille 2 560 × 1 600.");
                        if (width > height)
                            Add(ExportWarning.Info, "La couverture est en paysage : Kindle l'attend en portrait.");
                    }
                    if (!preset.Cover)
                        Add(ExportWarning.Info, "L'EPUB part sans couverture : Amazon la demande à part, au dépôt du livre.", "Pour l'y mettre quand même : onglet « Livre », « Mettre la couverture dans l'EPUB ».");
                }
            }
            else if (preset.TitlePage && string.IsNullOrEmpty((meta.Title ?? "").Trim()))
                Add(ExportWarning.Info, "La page de titre n'a pas de titre : le nom du projet y figurera.", "Onglet « Livre ».");
        }
    }

    /// <summary>La mise en forme imposée par un préréglage (le manuscrit
    /// papier) : polices plafonnées, interligne unifié, texte d'une seule couleur (04/12).</summary>
    public static class ExportTypography
    {
        public static bool Applies(ExportPreset preset) { return preset != null && (preset.MaxFontPt > 0 || preset.LineSpacing > 0 || preset.UniformColor); }

        /// <summary>La feuille de styles de l'export : une copie plafonnée et
        /// ré-interlignée, ou la feuille telle quelle.</summary>
        public static StyleSheet Styles(StyleSheet styles, ExportPreset preset)
        {
            if (styles == null || !Applies(preset)) return styles;
            var copy = styles.Clone();
            var limit = preset.MaxFontPt > 0 ? preset.MaxFontPt * 4.0 / 3.0 : 0;
            foreach (var style in copy.Styles)
            {
                if (limit > 0 && style.FontSize > limit)
                {
                    // Les espaces autour suivent la réduction, sans dépasser deux lignes.
                    var ratio = limit / style.FontSize;
                    style.FontSize = limit;
                    style.SpaceBefore = Math.Min(style.SpaceBefore * ratio, limit * 2);
                    style.SpaceAfter = Math.Min(style.SpaceAfter * ratio, limit * 2);
                    if (preset.LineSpacing <= 0 && style.LineHeight > 1) style.LineHeight = Math.Round(style.LineHeight * ratio * 100) / 100;
                }
                if (preset.LineSpacing > 0) style.LineHeight = Math.Round(style.FontSize * preset.LineSpacing * 100) / 100;
                if (preset.UniformColor) style.Color = null; // l'encre, pour tous
            }
            return copy;
        }

        /// <summary>Le document de l'export : les tailles posées à la main
        /// au-dessus du plafond y reviennent, l'interligne propre du document
        /// cède à celui du préréglage. Rend le document lui-même s'il n'y a rien à faire.</summary>
        public static TextDocument Document(TextDocument document, ExportPreset preset)
        {
            if (document == null || !Applies(preset)) return document;
            var limit = preset.MaxFontPt > 0 ? preset.MaxFontPt * 4.0 / 3.0 : 0;
            var copy = new TextDocument { Annotations = document.Annotations, LineSpacing = preset.LineSpacing > 0 ? 1 : document.LineSpacing };
            foreach (var note in document.Footnotes)
            {
                var kept = note;
                if (HasBig(note.Runs, limit, preset.UniformColor)) { kept = note.Clone(); kept.Id = note.Id; kept.SetRuns(Cap(note.Runs, limit, preset.UniformColor)); }
                copy.Footnotes.Add(kept);
            }
            foreach (var paragraph in document.Paragraphs)
            {
                if (!HasBig(paragraph.Runs, limit, preset.UniformColor)) { copy.Paragraphs.Add(paragraph); continue; }
                var shell = PivotEdit.CloneParagraphShell(paragraph);
                shell.Runs.AddRange(Cap(paragraph.Runs, limit, preset.UniformColor));
                copy.Paragraphs.Add(shell);
            }
            return copy;
        }

        /// <summary>Un passage à reprendre : trop grand (limit > 0), ou coloré quand tout doit prendre l'encre.</summary>
        private static bool Touched(TextRun run, double limit, bool plain)
        {
            if (run.ImageId != null) return false;
            if (limit > 0 && run.FontSize.HasValue && run.FontSize.Value > limit) return true;
            return plain && run.Color != null;
        }

        private static bool HasBig(IEnumerable<TextRun> runs, double limit, bool plain)
        {
            foreach (var run in runs) if (Touched(run, limit, plain)) return true;
            return false;
        }

        private static List<TextRun> Cap(IEnumerable<TextRun> runs, double limit, bool plain)
        {
            var list = new List<TextRun>();
            foreach (var run in runs)
            {
                if (!Touched(run, limit, plain) || PivotEdit.IsElement(run)) { list.Add(run); continue; }
                var clone = PivotEdit.CloneFormat(run);
                clone.Text = run.Text;
                if (limit > 0 && run.FontSize.HasValue && run.FontSize.Value > limit) clone.FontSize = limit;
                if (plain) clone.Color = null;
                list.Add(clone);
            }
            return list;
        }
    }
}
