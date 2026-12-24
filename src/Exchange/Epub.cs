using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using Marabook.Model;

namespace Marabook.Exchange
{
    /// <summary>Les options d'un EPUB (22/09) : ce que le dialogue laisse
    /// changer — titre, métadonnées, couverture, titres de chapitres.</summary>
    public class EpubOptions
    {
        public string Title = "";
        public string Subtitle = "";
        public string Author = "";
        public string Publisher = "";
        public string Identifier = "";   // ISBN ; vide = un urn:uuid
        public string Year = "";
        public string Language = "fr";
        public bool IncludeCover = true;
        public bool ChapterHeadings = true; // le titre de l'écrit en tête de chaque chapitre
        // --- gestionnaire d'export, 20/11
        public bool NumberChapters;         // « 1. », « 2. »… devant les chapitres du récit
        public bool TitlePage;              // une page de titre : titre, sous-titre, auteur·ice, ligne d'édition
        public string Colophon = "";
        public bool DropCaps;               // une lettrine ouvre chaque chapitre du récit
        public bool OpeningSmallCaps;       // ses premiers mots en petites capitales
        public bool Kindle;                 // ce qu'Amazon demande : pas de page de couverture en double, le corps laissé au lecteur
    }

    /// <summary>Un titre de niveau dans un EPUB (20/11) : posé avant un
    /// chapitre, sur son propre écran ou en tête de ce chapitre ; il range
    /// sous lui les chapitres de rang plus profond dans la table.</summary>
    public class EpubPart
    {
        public int BeforeChapter;
        public string Title = "";
        public int Level;
        public bool OwnPage = true;
    }

    /// <summary>Ce que l'EPUB contiendra, décidé AVANT le dialogue : les
    /// écrits dans l'ordre du livre, les pages dynamiques écartées (table des
    /// matières, index, notes de fin, glossaire — leurs folios n'ont pas de
    /// sens dans un texte qui recoule), la couverture possible.</summary>
    public class EpubPlan
    {
        public BinderItem Root;                                   // le livre, ou l'écrit seul
        public readonly List<BinderItem> Chapters = new List<BinderItem>();
        public readonly List<BinderItem> Skipped = new List<BinderItem>();
        public bool HasCover;                                     // l'image du livre (ou de l'écrit)
        public string CoverImageId;                               // une couverture choisie au gestionnaire d'export (18/11) ; null = celle de Root
        public readonly List<EpubPart> Parts = new List<EpubPart>(); // les titres de niveau (20/11), dans l'ordre
        public readonly List<int> ChapterLevels = new List<int>();   // le rang de chaque chapitre dans la table (absent = 0)
        public bool IsBook { get { return Root != null && Root.Kind == ItemKind.Book; } }
    }

    /// <summary>L'ÉCRIVAIN EPUB (22/09) : un EPUB 3 « reflowable » écrit à la
    /// main, comme le docx et l'odt — aucune bibliothèque. Un zip dont le
    /// premier fichier est « mimetype » non compressé, le container, le
    /// paquet OPF (métadonnées, manifeste, ordre de lecture), la navigation
    /// EPUB 3 (nav.xhtml) et son double NCX pour les vieilles liseuses, une
    /// feuille CSS bâtie sur la feuille de styles effective du livre, un
    /// XHTML par écrit, les images du projet et la couverture. Ce qui est
    /// mise en page fixe (folios, gabarits, marges, césure fine, veuves et
    /// orphelines) n'a pas cours : le lecteur recoule le texte.</summary>
    public static class Epub
    {
        private const string Mimetype = "application/epub+zip";
        private const string XhtmlNs = "http://www.w3.org/1999/xhtml";
        private const string OpsNs = "http://www.idpf.org/2007/ops";

        // ============================================================ le plan

        /// <summary>Les écrits d'un livre (dossiers traversés, pages
        /// dynamiques écartées) ou l'écrit seul.</summary>
        public static EpubPlan Plan(Project project, BinderItem root)
        {
            var plan = new EpubPlan { Root = root };
            if (root == null) return plan;
            if (root.Kind == ItemKind.Text) plan.Chapters.Add(root);
            else Collect(root, plan);
            plan.HasCover = root.ImageId != null && project != null && project.FindImage(root.ImageId) != null;
            return plan;
        }

        private static void Collect(BinderItem item, EpubPlan plan)
        {
            foreach (var child in item.Children)
            {
                if (child.IsOutOfBook) continue; // Hors-livre (29/09) : jamais publié
                if (child.Kind == ItemKind.Text)
                {
                    if (ExtraPages.IsDynamic(child)) plan.Skipped.Add(child);
                    else plan.Chapters.Add(child);
                }
                else if (child.Kind == ItemKind.Folder) Collect(child, plan);
            }
        }

        /// <summary>Les options pré-remplies depuis le livre (ou l'écrit) et
        /// les défauts de l'auteur.</summary>
        public static EpubOptions DefaultOptions(Project project, BinderItem root)
        {
            var options = new EpubOptions();
            if (root == null) return options;
            options.Title = root.Kind == ItemKind.Book ? BookInfo.TitleOf(root) : root.Title; // le titre posé dans Édition (01/10)
            var info = root.Kind == ItemKind.Book ? root.Book : null;
            if (info != null)
            {
                options.Subtitle = info.Subtitle;
                options.Publisher = info.Publisher;
                options.Identifier = info.Isbn;
                options.Year = info.Year;
            }
            options.Author = Defaults.Or(info != null ? info.AuthorOverride : "",
                Defaults.Or(project != null ? project.Author : "", Defaults.Author));
            if (info != null && options.Publisher.Length == 0) options.Publisher = Defaults.Publisher;
            return options;
        }

        // ============================================================ l'écriture

        /// <summary>Écrit l'EPUB. Rend le nombre de chapitres écrits.</summary>
        public static int Write(string path, Project project, BinderItem root, EpubOptions options)
        {
            var plan = Plan(project, root);
            return Write(path, project, plan, options);
        }

        public static int Write(string path, Project project, EpubPlan plan, EpubOptions options)
        {
            if (plan == null || plan.Root == null) throw new ArgumentException("Rien à exporter.");
            if (options == null) options = DefaultOptions(project, plan.Root);
            var styles = project.Styles.EffectiveFor(plan.Root);
            var writer = new Builder(project, plan, options, styles);
            writer.Build();
            // Le zip est écrit à la main : ZipArchive (.NET 4) laisse le
            // « mimetype » en méthode Deflate même sans compression, et
            // l'EPUB exige la méthode Stored pour ce premier fichier.
            // Fichier temporaire puis bascule : un échec à mi-course ne
            // détruit pas l'EPUB précédent (revue 22/09).
            var temp = path + ".tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write))
                {
                    var zip = new ZipWriter(stream);
                    zip.Add("mimetype", Encoding.ASCII.GetBytes(Mimetype), false);
                    foreach (var file in writer.Files) zip.Add(file.Key, file.Value, true);
                    zip.Finish();
                }
                if (File.Exists(path)) File.Delete(path);
                File.Move(temp, path);
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            }
            return plan.Chapters.Count;
        }

        // ============================================================ le zip

        /// <summary>Un écrivain zip minimal : entrées Stored ou Deflate, en-têtes
        /// locaux, répertoire central, fin de répertoire — noms en UTF-8.</summary>
        private class ZipWriter
        {
            private readonly Stream _stream;
            private readonly List<byte[]> _central = new List<byte[]>();
            private static readonly uint[] CrcTable = BuildCrcTable();

            public ZipWriter(Stream stream) { _stream = stream; }

            public void Add(string name, byte[] data, bool deflate)
            {
                var nameBytes = Encoding.UTF8.GetBytes(name);
                var crc = Crc32(data);
                var payload = data;
                if (deflate)
                {
                    using (var buffer = new MemoryStream())
                    {
                        using (var packer = new DeflateStream(buffer, CompressionMode.Compress, true))
                            packer.Write(data, 0, data.Length);
                        payload = buffer.ToArray();
                    }
                    if (payload.Length >= data.Length) { payload = data; deflate = false; }
                }
                var method = (ushort)(deflate ? 8 : 0);
                var offset = (uint)_stream.Position;
                var stamp = DosStamp(DateTime.Now);
                // En-tête local.
                var local = new MemoryStream();
                W32(local, 0x04034b50); W16(local, 20); W16(local, 0x0800); W16(local, method);
                W32(local, stamp); W32(local, crc); W32(local, (uint)payload.Length); W32(local, (uint)data.Length);
                W16(local, (ushort)nameBytes.Length); W16(local, 0);
                local.Write(nameBytes, 0, nameBytes.Length);
                var localBytes = local.ToArray();
                _stream.Write(localBytes, 0, localBytes.Length);
                _stream.Write(payload, 0, payload.Length);
                // Entrée du répertoire central.
                var entry = new MemoryStream();
                W32(entry, 0x02014b50); W16(entry, 20); W16(entry, 20); W16(entry, 0x0800); W16(entry, method);
                W32(entry, stamp); W32(entry, crc); W32(entry, (uint)payload.Length); W32(entry, (uint)data.Length);
                W16(entry, (ushort)nameBytes.Length); W16(entry, 0); W16(entry, 0); W16(entry, 0); W16(entry, 0);
                W32(entry, 0); W32(entry, offset);
                entry.Write(nameBytes, 0, nameBytes.Length);
                _central.Add(entry.ToArray());
            }

            public void Finish()
            {
                var start = (uint)_stream.Position;
                var size = 0u;
                foreach (var entry in _central) { _stream.Write(entry, 0, entry.Length); size += (uint)entry.Length; }
                var end = new MemoryStream();
                W32(end, 0x06054b50); W16(end, 0); W16(end, 0); W16(end, (ushort)_central.Count); W16(end, (ushort)_central.Count);
                W32(end, size); W32(end, start); W16(end, 0);
                var endBytes = end.ToArray();
                _stream.Write(endBytes, 0, endBytes.Length);
                _stream.Flush();
            }

            private static uint DosStamp(DateTime time)
            {
                if (time.Year < 1980) time = new DateTime(1980, 1, 1);
                var date = (uint)(((time.Year - 1980) << 9) | (time.Month << 5) | time.Day);
                var clock = (uint)((time.Hour << 11) | (time.Minute << 5) | (time.Second / 2));
                return (date << 16) | clock;
            }

            private static void W16(Stream s, ushort v) { s.WriteByte((byte)(v & 0xFF)); s.WriteByte((byte)(v >> 8)); }
            private static void W32(Stream s, uint v) { W16(s, (ushort)(v & 0xFFFF)); W16(s, (ushort)(v >> 16)); }

            private static uint[] BuildCrcTable()
            {
                var table = new uint[256];
                for (uint n = 0; n < 256; n++)
                {
                    var c = n;
                    for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
                    table[n] = c;
                }
                return table;
            }

            private static uint Crc32(byte[] data)
            {
                var c = 0xFFFFFFFF;
                foreach (var b in data) c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
                return c ^ 0xFFFFFFFF;
            }
        }

        // ============================================================ le bâtisseur

        private class ImageFile
        {
            public string Id;        // id du manifeste
            public string Name;      // images/…
            public string MediaType;
            public byte[] Bytes;
        }

        private class Builder
        {
            private readonly Project _project;
            private readonly EpubPlan _plan;
            private readonly EpubOptions _options;
            private readonly StyleSheet _styles;
            public readonly List<KeyValuePair<string, byte[]>> Files = new List<KeyValuePair<string, byte[]>>();
            private readonly List<ImageFile> _images = new List<ImageFile>();
            private readonly Dictionary<string, ImageFile> _imageByProjectId = new Dictionary<string, ImageFile>();
            private ImageFile _cover;
            private bool _coverPage;
            private sealed class NavEntry { public string Href, Title; public int Level; }
            private readonly List<KeyValuePair<string, string>> _spine = new List<KeyValuePair<string, string>>(); // id du manifeste → fichier
            private readonly List<NavEntry> _nav = new List<NavEntry>();
            private readonly List<string> _chapterFiles = new List<string>();
            private readonly string _uid;
            private readonly string _lang;

            public Builder(Project project, EpubPlan plan, EpubOptions options, StyleSheet styles)
            {
                _project = project;
                _plan = plan;
                _options = options;
                _styles = styles;
                _lang = string.IsNullOrEmpty(options.Language) ? "fr" : options.Language.Trim();
                var isbn = (options.Identifier ?? "").Trim();
                _uid = isbn.Length > 0 ? "urn:isbn:" + isbn.Replace(" ", "") : "urn:uuid:" + Guid.NewGuid().ToString("D");
            }

            public void Build()
            {
                Add("META-INF/container.xml", Container());
                Add("OEBPS/style.css", Css());
                if (_options.IncludeCover && _plan.HasCover)
                {
                    _cover = ImageFor(_plan.CoverImageId ?? _plan.Root.ImageId, "cover");
                    // Kindle montre lui-même la couverture déclarée : une page en plus la ferait paraître deux fois.
                    if (_cover != null && !_options.Kindle)
                    {
                        Add("OEBPS/cover.xhtml", CoverPage());
                        _spine.Add(new KeyValuePair<string, string>("cover-page", "cover.xhtml"));
                        _coverPage = true;
                    }
                }
                if (_options.TitlePage)
                {
                    Add("OEBPS/title.xhtml", TitlePageXhtml());
                    _spine.Add(new KeyValuePair<string, string>("title-page", "title.xhtml"));
                }
                var number = 0;
                var parts = 0;
                for (var i = 0; i < _plan.Chapters.Count; i++)
                {
                    var item = _plan.Chapters[i];
                    var name = "chapter-" + (i + 1).ToString("000", CultureInfo.InvariantCulture) + ".xhtml";
                    // Les titres de niveau : sur leur écran (un fichier), ou en tête du chapitre.
                    var heads = new List<string>();
                    foreach (var part in _plan.Parts)
                    {
                        if (part.BeforeChapter != i) continue;
                        if (part.OwnPage)
                        {
                            parts++;
                            var file = "part-" + parts.ToString("000", CultureInfo.InvariantCulture) + ".xhtml";
                            Add("OEBPS/" + file, PartPage(part.Title));
                            _spine.Add(new KeyValuePair<string, string>("part" + parts, file));
                            _nav.Add(new NavEntry { Href = file, Title = part.Title, Level = part.Level });
                        }
                        else
                        {
                            heads.Add(part.Title);
                            _nav.Add(new NavEntry { Href = name, Title = part.Title, Level = part.Level });
                        }
                    }
                    // Le chapitrage (02/12) : seul un CHAPITRE est numéroté, le sommaire suit « Afficher
                    // dans la table des matières », la lettrine est réservée au récit.
                    var narrative = !_plan.IsBook || item.IsStory;
                    var numbered = !_plan.IsBook || item.IsChapter;
                    var listed = !_plan.IsBook || item.InToc;
                    var title = numbered && _options.NumberChapters ? (++number) + ". " + item.Title : item.Title;
                    _chapterFiles.Add(name);
                    Add("OEBPS/" + name, Chapter(item, i + 1, title, heads, narrative));
                    _spine.Add(new KeyValuePair<string, string>("ch" + (i + 1), name));
                    // La table : le récit seul (liminaires, pages de fin et annexes hors table, comme au papier — 21/09).
                    if (listed) _nav.Add(new NavEntry { Href = name, Title = title, Level = i < _plan.ChapterLevels.Count ? _plan.ChapterLevels[i] : 0 });
                }
                var chapters = 0;
                foreach (var entry in _nav) if (entry.Href.StartsWith("chapter-", StringComparison.Ordinal)) chapters++;
                if (chapters == 0 && _chapterFiles.Count > 0) _nav.Add(new NavEntry { Href = _chapterFiles[0], Title = _plan.Chapters[0].Title });
                foreach (var image in _images) Files.Add(new KeyValuePair<string, byte[]>("OEBPS/" + image.Name, image.Bytes));
                Add("OEBPS/nav.xhtml", Nav());
                Add("OEBPS/toc.ncx", Ncx());
                Add("OEBPS/content.opf", Opf());
            }

            private void Add(string name, string text)
            {
                Files.Add(new KeyValuePair<string, byte[]>(name, new UTF8Encoding(false).GetBytes(text)));
            }

            // ---------------------------------------------------------- container / opf

            private static string Container()
            {
                return "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n"
                    + "<container version=\"1.0\" xmlns=\"urn:oasis:names:tc:opendocument:xmlns:container\">"
                    + "<rootfiles><rootfile full-path=\"OEBPS/content.opf\" media-type=\"application/oebps-package+xml\"/></rootfiles>"
                    + "</container>";
            }

            private string Opf()
            {
                var sb = new StringBuilder();
                sb.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n");
                sb.Append("<package xmlns=\"http://www.idpf.org/2007/opf\" version=\"3.0\" unique-identifier=\"bookid\" xml:lang=\"").Append(Esc(_lang)).Append("\">\n");
                sb.Append("<metadata xmlns:dc=\"http://purl.org/dc/elements/1.1/\">\n");
                sb.Append("<dc:identifier id=\"bookid\">").Append(Esc(_uid)).Append("</dc:identifier>\n");
                var title = (_options.Title ?? "").Trim();
                if (title.Length == 0) title = _plan.Root.Title;
                sb.Append("<dc:title id=\"title\">").Append(Esc(title)).Append("</dc:title>\n");
                sb.Append("<meta refines=\"#title\" property=\"title-type\">main</meta>\n");
                var subtitle = (_options.Subtitle ?? "").Trim();
                if (subtitle.Length > 0)
                {
                    sb.Append("<dc:title id=\"subtitle\">").Append(Esc(subtitle)).Append("</dc:title>\n");
                    sb.Append("<meta refines=\"#subtitle\" property=\"title-type\">subtitle</meta>\n");
                }
                sb.Append("<dc:language>").Append(Esc(_lang)).Append("</dc:language>\n");
                var author = (_options.Author ?? "").Trim();
                if (author.Length > 0)
                {
                    sb.Append("<dc:creator id=\"creator\">").Append(Esc(author)).Append("</dc:creator>\n");
                    sb.Append("<meta refines=\"#creator\" property=\"role\" scheme=\"marc:relators\">aut</meta>\n");
                }
                var publisher = (_options.Publisher ?? "").Trim();
                if (publisher.Length > 0) sb.Append("<dc:publisher>").Append(Esc(publisher)).Append("</dc:publisher>\n");
                var year = (_options.Year ?? "").Trim();
                if (year.Length > 0) sb.Append("<dc:date>").Append(Esc(year)).Append("</dc:date>\n");
                sb.Append("<meta property=\"dcterms:modified\">").Append(DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)).Append("</meta>\n");
                sb.Append("<meta name=\"generator\" content=\"Marabook\"/>\n");
                if (_cover != null) sb.Append("<meta name=\"cover\" content=\"").Append(_cover.Id).Append("\"/>\n");
                sb.Append("</metadata>\n");

                sb.Append("<manifest>\n");
                sb.Append("<item id=\"nav\" href=\"nav.xhtml\" media-type=\"application/xhtml+xml\" properties=\"nav\"/>\n");
                sb.Append("<item id=\"ncx\" href=\"toc.ncx\" media-type=\"application/x-dtbncx+xml\"/>\n");
                sb.Append("<item id=\"css\" href=\"style.css\" media-type=\"text/css\"/>\n");
                foreach (var page in _spine)
                    sb.Append("<item id=\"").Append(page.Key).Append("\" href=\"").Append(page.Value).Append("\" media-type=\"application/xhtml+xml\"/>\n");
                foreach (var image in _images)
                {
                    sb.Append("<item id=\"").Append(image.Id).Append("\" href=\"").Append(image.Name).Append("\" media-type=\"").Append(image.MediaType).Append("\"");
                    if (image == _cover) sb.Append(" properties=\"cover-image\"");
                    sb.Append("/>\n");
                }
                sb.Append("</manifest>\n");

                sb.Append("<spine toc=\"ncx\">\n");
                foreach (var page in _spine) sb.Append("<itemref idref=\"").Append(page.Key).Append("\"/>\n");
                // 24/12 (EPUBCheck RSC-011) : les repères citent nav.xhtml, qui
                // doit donc être dans l'ordre de lecture. Hors du fil
                // (linear="no") et en dernier : la lecture ne passe pas par
                // elle, et une liseuse qui ignore « linear » ouvre quand même
                // le livre sur sa couverture.
                sb.Append("<itemref idref=\"nav\" linear=\"no\"/>\n");
                sb.Append("</spine>\n");
                sb.Append("</package>\n");
                return sb.ToString();
            }

            // ---------------------------------------------------------- navigation

            /// <summary>La table, emboîtée : une entrée de rang plus profond
            /// se range sous celle qui la précède (un titre de partie, ses
            /// chapitres). Les rangs sont ramenés à un pas à la fois.</summary>
            private string Nav()
            {
                var sb = new StringBuilder();
                Head(sb, "Table des matières");
                sb.Append("<nav epub:type=\"toc\" id=\"toc\"><h1>Table des matières</h1><ol>\n");
                var depth = 0;
                var open = false;
                foreach (var entry in _nav)
                {
                    var level = Math.Max(0, Math.Min(entry.Level, depth + (open ? 1 : 0)));
                    if (level > depth) { sb.Append("<ol>\n"); depth++; }
                    else
                    {
                        if (open) sb.Append("</li>\n");
                        while (depth > level) { sb.Append("</ol></li>\n"); depth--; }
                    }
                    sb.Append("<li><a href=\"").Append(entry.Href).Append("\">").Append(Esc(entry.Title)).Append("</a>");
                    open = true;
                }
                if (open) sb.Append("</li>\n");
                while (depth > 0) { sb.Append("</ol></li>\n"); depth--; }
                sb.Append("</ol></nav>\n");
                sb.Append("<nav epub:type=\"landmarks\" hidden=\"hidden\"><ol>\n");
                if (_coverPage) sb.Append("<li><a epub:type=\"cover\" href=\"cover.xhtml\">Couverture</a></li>\n");
                if (_options.TitlePage) sb.Append("<li><a epub:type=\"titlepage\" href=\"title.xhtml\">Page de titre</a></li>\n");
                sb.Append("<li><a epub:type=\"toc\" href=\"nav.xhtml\">Table des matières</a></li>\n");
                var body = BodyStart();
                if (body != null) sb.Append("<li><a epub:type=\"bodymatter\" href=\"").Append(body).Append("\">Début du texte</a></li>\n");
                sb.Append("</ol></nav>\n");
                sb.Append("</body></html>\n");
                return sb.ToString();
            }

            /// <summary>Le premier fichier du récit (après les liminaires).</summary>
            private string BodyStart()
            {
                for (var i = 0; i < _plan.Chapters.Count; i++)
                    if (_plan.Chapters[i].IsStory) return _chapterFiles[i];
                return _chapterFiles.Count > 0 ? _chapterFiles[0] : null;
            }

            private string Ncx()
            {
                var sb = new StringBuilder();
                sb.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n");
                sb.Append("<ncx xmlns=\"http://www.daisy.org/z3986/2005/ncx/\" version=\"2005-1\">\n");
                // Les points emboîtés comme la table ; la profondeur déclarée est celle qu'on atteint.
                var points = new StringBuilder();
                var order = 1;
                int depth = 0, deepest = 0;
                var open = false;
                foreach (var entry in _nav)
                {
                    var level = Math.Max(0, Math.Min(entry.Level, depth + (open ? 1 : 0)));
                    if (level > depth) depth++;
                    else
                    {
                        if (open) points.Append("</navPoint>\n");
                        while (depth > level) { points.Append("</navPoint>\n"); depth--; }
                    }
                    deepest = Math.Max(deepest, depth);
                    points.Append("<navPoint id=\"np").Append(order).Append("\" playOrder=\"").Append(order).Append("\"><navLabel><text>")
                      .Append(Esc(entry.Title)).Append("</text></navLabel><content src=\"").Append(entry.Href).Append("\"/>");
                    open = true;
                    order++;
                }
                if (open) points.Append("</navPoint>\n");
                while (depth > 0) { points.Append("</navPoint>\n"); depth--; }
                sb.Append("<head><meta name=\"dtb:uid\" content=\"").Append(Esc(_uid)).Append("\"/>")
                  .Append("<meta name=\"dtb:depth\" content=\"").Append(deepest + 1).Append("\"/><meta name=\"dtb:totalPageCount\" content=\"0\"/><meta name=\"dtb:maxPageNumber\" content=\"0\"/></head>\n");
                var title = (_options.Title ?? "").Trim();
                if (title.Length == 0) title = _plan.Root.Title;
                sb.Append("<docTitle><text>").Append(Esc(title)).Append("</text></docTitle>\n<navMap>\n");
                sb.Append(points);
                sb.Append("</navMap>\n</ncx>\n");
                return sb.ToString();
            }

            // ---------------------------------------------------------- css

            private string Css()
            {
                var sb = new StringBuilder();
                var body = _styles.Body;
                sb.Append("body { margin: 0; padding: 0 1em; }\n");
                sb.Append("p { margin: 0; }\n");
                // Le profil Kindle (20/11) : le corps du texte laisse au lecteur sa police, sa taille et son
                // interligne, les tailles se disent en proportion du corps, et le noir n'est jamais imposé
                // (il disparaîtrait en mode nuit) — ce qu'Amazon demande à un EPUB.
                var kindle = _options.Kindle;
                var bodySize = Math.Max(1, body.FontSize);
                foreach (var style in _styles.Styles)
                {
                    var isBody = style.Id == body.Id;
                    sb.Append(".").Append(ClassOf(style.Id)).Append(" { ");
                    if (!(kindle && isBody)) sb.Append("font-family: ").Append(FontFamilyCss(style.FontFamily)).Append("; ");
                    if (!kindle) sb.Append("font-size: ").Append(Pt(style.FontSize)).Append("pt; ");
                    else if (!isBody) sb.Append("font-size: ").Append(Ratio(style.FontSize / bodySize)).Append("em; ");
                    if (style.Weight != null) sb.Append("font-weight: ").Append(style.EffectiveWeight()).Append("; "); // la variante de police (01/10)
                    else if (style.Bold) sb.Append("font-weight: bold; ");
                    if (style.Italic) sb.Append("font-style: italic; ");
                    if (style.Color != null && !(kindle && IsBlackOrWhite(style.Color))) sb.Append("color: ").Append(style.Color).Append("; ");
                    sb.Append("text-align: ").Append(style.Align == "justify" ? "justify" : style.Align == "center" ? "center" : style.Align == "right" ? "right" : "left").Append("; ");
                    if (style.FirstLineIndent > 0) sb.Append("text-indent: ").Append(Pt(style.FirstLineIndent)).Append("pt; ");
                    if (style.LeftIndent > 0) sb.Append("margin-left: ").Append(Pt(style.LeftIndent)).Append("pt; ");
                    if (style.RightIndent > 0) sb.Append("margin-right: ").Append(Pt(style.RightIndent)).Append("pt; ");
                    sb.Append("margin-top: ").Append(Pt(style.SpaceBefore)).Append("pt; ");
                    sb.Append("margin-bottom: ").Append(Pt(style.SpaceAfter)).Append("pt; ");
                    if (!(kindle && isBody)) sb.Append("line-height: ").Append(Ratio(LineHeightRatio(style))).Append("; ");
                    sb.Append("font-variant-ligatures: ").Append(style.Ligatures ? "common-ligatures" : "none").Append("; ");
                    if (style.HyphenationEnabled) sb.Append("hyphens: auto; -webkit-hyphens: auto; ");
                    else sb.Append("hyphens: manual; -webkit-hyphens: manual; ");
                    sb.Append("}\n");
                }
                sb.Append("h1.chapter { font-family: ").Append(FontFamilyCss(body.FontFamily)).Append("; font-size: 1.6em; font-weight: bold; text-align: center; margin: 2em 0 1.2em 0; page-break-after: avoid; }\n");
                sb.Append("li { margin: 0.2em 0; }\n");
                sb.Append("hr.rule { border: 0; border-top: 1px solid currentColor; margin: 1em 20%; }\n");
                sb.Append("p.figure { text-align: center; text-indent: 0; margin: 1em 0; }\n");
                sb.Append("img { max-width: 100%; height: auto; }\n");
                // Les figures (lot F, 07/12) : centrées, ou flottantes quand le texte les habille ; la légende au style des légendes.
                sb.Append("figure.fig { margin: 1em auto; padding: 0; text-align: center; max-width: 100%; page-break-inside: avoid; break-inside: avoid; }\n");
                sb.Append("figure.fig img { width: 100%; }\n");
                sb.Append("figure.fig-left { float: left; margin: 0.3em 1em 0.5em 0; }\n");
                sb.Append("figure.fig-right { float: right; margin: 0.3em 0 0.5em 1em; }\n");
                var caption = _styles.CaptionStyle();
                sb.Append("figcaption { font-size: ").Append(Ratio(caption.FontSize / Math.Max(1, body.FontSize))).Append("em; text-indent: 0; margin-top: 0.4em;")
                  .Append(" text-align: ").Append(caption.Align == "justify" ? "justify" : caption.Align == "right" ? "right" : caption.Align == "center" ? "center" : "left").Append(";");
                if (caption.FontFamily != body.FontFamily) sb.Append(" font-family: ").Append(FontFamilyCss(caption.FontFamily)).Append(";");
                if (caption.Bold) sb.Append(" font-weight: bold;");
                if (caption.Italic) sb.Append(" font-style: italic;");
                sb.Append(" }\n");
                sb.Append("figcaption .credit { display: block; text-align: right; font-style: normal; }\n");
                sb.Append("img.inline { vertical-align: baseline; }\n");
                sb.Append("a.noteref { vertical-align: super; font-size: 0.75em; text-decoration: none; }\n");
                // Le style « Notes de bas de page » de la feuille (0.50.0) :
                // sa taille rapportée au corps, sa police, gras/italique.
                var footnote = _styles.FootnoteStyle();
                sb.Append("aside.footnote { font-size: ")
                  .Append(Ratio(footnote.FontSize / Math.Max(1, body.FontSize))).Append("em; margin-top: 1em;");
                if (footnote.FontFamily != body.FontFamily)
                    sb.Append(" font-family: ").Append(FontFamilyCss(footnote.FontFamily)).Append(";");
                if (footnote.Bold) sb.Append(" font-weight: bold;");
                if (footnote.Italic) sb.Append(" font-style: italic;");
                sb.Append(" }\n");
                sb.Append("section.cover { text-align: center; margin: 0; padding: 0; }\n");
                sb.Append("section.cover img { max-height: 100%; }\n");
                // Gestionnaire d'export (20/11) : titres de partie, page de titre, ouverture de chapitre.
                var family = kindle ? "" : "font-family: " + FontFamilyCss(body.FontFamily) + "; ";
                sb.Append("h1.part { ").Append(family).Append("font-size: 1.9em; font-weight: bold; text-align: center; margin: 3em 0 1.5em 0; page-break-after: avoid; }\n");
                sb.Append("section.part h1.part { margin-top: 30%; }\n");
                sb.Append("section.titlepage { text-align: center; }\n");
                sb.Append("h1.book-title { ").Append(family).Append("font-size: 2.2em; font-weight: bold; text-align: center; margin: 25% 0 0.6em 0; }\n");
                sb.Append("p.book-subtitle { font-size: 1.3em; font-style: italic; text-align: center; text-indent: 0; margin: 0 0 2em 0; }\n");
                sb.Append("p.book-author { font-size: 1.2em; text-align: center; text-indent: 0; margin: 0 0 4em 0; }\n");
                sb.Append("p.book-colophon { font-size: 0.8em; text-align: center; text-indent: 0; margin: 0; }\n");
                sb.Append("p.opening { text-indent: 0; }\n");
                sb.Append("span.lettrine { float: left; font-size: 3.1em; line-height: 0.82; padding: 0.04em 0.08em 0 0; font-weight: normal; font-style: normal; }\n");
                sb.Append("span.ouverture { font-variant: small-caps; letter-spacing: 0.03em; }\n");
                return sb.ToString();
            }

            private static bool IsBlackOrWhite(string color)
            {
                var c = (color ?? "").Trim().ToLowerInvariant();
                return c == "#000000" || c == "#000" || c == "#ffffff" || c == "#fff" || c == "black" || c == "white";
            }

            /// <summary>La valeur d'interligne du style rapportée à sa taille — un
            /// nombre sans unité pour CSS (0 = auto : le pourcentage du style).</summary>
            private static double LineHeightRatio(ParagraphStyle style)
            {
                if (style.FontSize <= 0) return 1.2;
                if (style.LineHeight > 1) return style.LineHeight / style.FontSize;
                return Math.Max(100, style.AutoLeadingPercent) / 100.0;
            }

            private static string FontFamilyCss(string family)
            {
                var name = (family ?? "").Trim();
                if (name.Length == 0) return "serif";
                var lower = name.ToLowerInvariant();
                var generic = lower.Contains("arial") || lower.Contains("helvetica") || lower.Contains("segoe") || lower.Contains("calibri")
                    || lower.Contains("verdana") || lower.Contains("sans") ? "sans-serif"
                    : lower.Contains("courier") || lower.Contains("consolas") || lower.Contains("mono") ? "monospace" : "serif";
                return "\"" + name.Replace("\"", "") + "\", " + generic;
            }

            // ---------------------------------------------------------- pages

            private void Head(StringBuilder sb, string title)
            {
                sb.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n");
                sb.Append("<html xmlns=\"").Append(XhtmlNs).Append("\" xmlns:epub=\"").Append(OpsNs).Append("\" xml:lang=\"").Append(Esc(_lang)).Append("\" lang=\"").Append(Esc(_lang)).Append("\">\n");
                sb.Append("<head><meta charset=\"utf-8\"/><title>").Append(Esc(title)).Append("</title><link rel=\"stylesheet\" type=\"text/css\" href=\"style.css\"/></head>\n<body>\n");
            }

            private string CoverPage()
            {
                var sb = new StringBuilder();
                Head(sb, "Couverture");
                sb.Append("<section epub:type=\"cover\" class=\"cover\"><img src=\"").Append(_cover.Name).Append("\" alt=\"Couverture\"/></section>\n");
                sb.Append("</body></html>\n");
                return sb.ToString();
            }

            private string PartPage(string title)
            {
                var sb = new StringBuilder();
                Head(sb, title);
                sb.Append("<section epub:type=\"part\" class=\"part\"><h1 class=\"part\">").Append(Esc(title)).Append("</h1></section>\n");
                sb.Append("</body></html>\n");
                return sb.ToString();
            }

            private string TitlePageXhtml()
            {
                var title = (_options.Title ?? "").Trim();
                if (title.Length == 0) title = _plan.Root.Title;
                var sb = new StringBuilder();
                Head(sb, title);
                sb.Append("<section epub:type=\"titlepage\" class=\"titlepage\">\n<h1 class=\"book-title\">").Append(Esc(title)).Append("</h1>\n");
                var subtitle = (_options.Subtitle ?? "").Trim();
                if (subtitle.Length > 0) sb.Append("<p class=\"book-subtitle\">").Append(Esc(subtitle)).Append("</p>\n");
                var author = (_options.Author ?? "").Trim();
                if (author.Length > 0) sb.Append("<p class=\"book-author\">").Append(Esc(author)).Append("</p>\n");
                var colophon = (_options.Colophon ?? "").Trim();
                if (colophon.Length > 0) sb.Append("<p class=\"book-colophon\">").Append(Esc(colophon)).Append("</p>\n");
                sb.Append("</section>\n</body></html>\n");
                return sb.ToString();
            }

            /// <summary>Le paragraphe qui OUVRE un chapitre du récit : le
            /// premier qui porte du texte courant — ni titre, ni liste, ni
            /// séparateur, ni image, ni ligne centrée. -1 = aucun.</summary>
            private int OpeningParagraph(TextDocument document)
            {
                for (var i = 0; i < document.Paragraphs.Count; i++)
                {
                    var paragraph = document.Paragraphs[i];
                    if (ExportBlankPages.IsBlank(paragraph)) continue;
                    if (paragraph.ListKind != null || paragraph.StyleId == StyleSheet.SeparatorId || ExportBlankPages.IsTitleStyle(_styles, paragraph.StyleId)) continue;
                    if (paragraph.AlignOverride == "center" || paragraph.AlignOverride == "right") continue;
                    var style = _styles.Find(paragraph.StyleId);
                    if (style != null && (style.IsSeparator || (paragraph.AlignOverride == null && (style.Align == "center" || style.Align == "right")))) continue;
                    if (paragraph.Runs.Count > 0 && PivotEdit.IsElement(paragraph.Runs[0])) return -1; // une image ou un filet ouvre le chapitre : pas de lettrine
                    return i;
                }
                return -1;
            }

            private static bool IsWordChar(char c)
            {
                return char.IsLetterOrDigit(c) || c == '\'' || c == '’' || c == '-';
            }

            /// <summary>Dans le texte qui ouvre le paragraphe (jusqu'au
            /// premier appel de note ou saut de ligne) : où finit la lettrine
            /// (la première lettre, avec le guillemet qui la précède — rien
            /// si le paragraphe s'ouvre sur un tiret de dialogue), où
            /// finissent les petites capitales (le quatrième mot, ou la
            /// première ponctuation forte).</summary>
            private void OpeningRanges(TextParagraph paragraph, out int capEnd, out int smallEnd)
            {
                capEnd = 0;
                smallEnd = 0;
                var flat = new StringBuilder();
                foreach (var run in paragraph.Runs)
                {
                    if (PivotEdit.IsElement(run)) break;
                    flat.Append(run.Text);
                }
                var text = flat.ToString();
                if (_options.DropCaps && text.Length > 0)
                {
                    var k = 0;
                    if ("«“\"‘'".IndexOf(text[0]) >= 0)
                    {
                        k = 1;
                        while (k < text.Length && (text[k] == ' ' || text[k] == ' ' || text[k] == ' ')) k++;
                    }
                    if (k < text.Length && char.IsLetterOrDigit(text[k])) capEnd = k + 1;
                    else if (k + 1 < text.Length && char.IsHighSurrogate(text[k]) && char.IsLetter(text, k)) capEnd = k + 2;
                }
                if (_options.OpeningSmallCaps)
                {
                    int words = 0, end = 0, i = 0;
                    while (i < text.Length && words < 4)
                    {
                        if (IsWordChar(text[i]))
                        {
                            while (i < text.Length && IsWordChar(text[i])) i++;
                            words++;
                            end = i;
                            continue;
                        }
                        if (words > 0 && ".!?…:;".IndexOf(text[i]) >= 0) break;
                        i++;
                    }
                    smallEnd = end;
                }
                smallEnd = Math.Max(smallEnd, capEnd);
            }

            private static void Span(StringBuilder sb, string text, string cssClass, string css)
            {
                if (text.Length == 0) return;
                if (cssClass == null && css.Length == 0) { sb.Append(Esc(text)); return; }
                sb.Append("<span");
                if (cssClass != null) sb.Append(" class=\"").Append(cssClass).Append("\"");
                if (css.Length > 0) sb.Append(" style=\"").Append(css).Append("\"");
                sb.Append(">").Append(Esc(text)).Append("</span>");
            }

            private string Chapter(BinderItem item, int number, string title, List<string> partTitles, bool narrative)
            {
                var document = Links.Strip(TextBlocks.Flatten(item.Document ?? new TextDocument())); // les blocs de texte rejoignent le texte (lot D)
                var sb = new StringBuilder();
                Head(sb, title);
                // Le type suit la PLACE de l'écrit (02/12) : liminaire, corps du texte, page de fin ou annexe.
                var place = _plan.IsBook ? ExtraPages.SectionOf(item) : null;
                var type = place == null ? "chapter" : place == ExtraPages.SectionFront ? "frontmatter" : "backmatter";
                sb.Append("<section epub:type=\"").Append(type).Append("\" id=\"ch").Append(number).Append("\">\n");
                foreach (var part in partTitles) sb.Append("<h1 class=\"part\">").Append(Esc(part)).Append("</h1>\n");
                if (_options.ChapterHeadings) sb.Append("<h1 class=\"chapter\">").Append(Esc(title)).Append("</h1>\n");

                var opening = narrative && (_options.DropCaps || _options.OpeningSmallCaps) ? OpeningParagraph(document) : -1;
                var notes = new List<Footnote>();
                CountFigures(document);
                string openList = null;
                for (var index = 0; index < document.Paragraphs.Count; index++)
                {
                    var paragraph = document.Paragraphs[index];
                    var list = paragraph.ListKind == "number" ? "ol" : paragraph.ListKind != null ? "ul" : null;
                    if (list != openList)
                    {
                        if (openList != null) sb.Append("</").Append(openList).Append(">\n");
                        if (list != null) sb.Append("<").Append(list).Append(">\n");
                        openList = list;
                    }
                    ParagraphXhtml(sb, paragraph, document, list != null, notes, index == opening);
                }
                if (openList != null) sb.Append("</").Append(openList).Append(">\n");

                if (notes.Count > 0)
                {
                    sb.Append("<hr class=\"rule\"/>\n");
                    for (var i = 0; i < notes.Count; i++)
                    {
                        sb.Append("<aside epub:type=\"footnote\" class=\"footnote\" id=\"fn").Append(i + 1).Append("\"><p>")
                          .Append("<a href=\"#fnref").Append(i + 1).Append("\">").Append(i + 1).Append(".</a> ");
                        // Les runs de la note avec leurs formats (0.50.0).
                        foreach (var run in notes[i].Runs)
                        {
                            if (run.IsLineBreak) { sb.Append("<br/>"); continue; }
                            if (string.IsNullOrEmpty(run.Text)) continue;
                            var css = RunCss(run);
                            if (css.Length > 0) sb.Append("<span style=\"").Append(css).Append("\">").Append(Esc(run.Text)).Append("</span>");
                            else sb.Append(Esc(run.Text));
                        }
                        sb.Append("</p></aside>\n");
                    }
                }
                sb.Append("</section>\n</body></html>\n");
                return sb.ToString();
            }

            private void ParagraphXhtml(StringBuilder sb, TextParagraph paragraph, TextDocument document, bool inList, List<Footnote> notes, bool opening = false)
            {
                int capEnd = 0, smallEnd = 0, offset = 0;
                if (opening) OpeningRanges(paragraph, out capEnd, out smallEnd);
                opening = smallEnd > 0;
                // Un filet : un paragraphe à lui seul.
                foreach (var run in paragraph.Runs)
                    if (run.IsRule) { sb.Append("<hr class=\"rule\"/>\n"); return; }
                var style = _styles.Find(paragraph.StyleId);
                // LES FIGURES (lot F, 07/12) : chaque image du paragraphe sort en
                // <figure> — taille relative, flottement, légende — AVANT son texte
                // (une figure n'a pas sa place dans un <p>). Un paragraphe qui ne
                // porte que des images ne laisse que ses figures.
                var figures = new StringBuilder();
                var hasText = false;
                var hasPicture = false;
                foreach (var run in paragraph.Runs)
                {
                    if (ImageExport.IsPicture(run) && !(run.Image != null && run.Image.IsInline)) { FigureXhtml(figures, run); hasPicture = true; }
                    else if (ImageExport.IsPicture(run)) hasText = true; // une image dans la ligne reste dans son texte
                    else if (run.ImageId == null && (run.IsLineBreak || run.FootnoteId != null || !string.IsNullOrEmpty(run.Text))) hasText = true;
                }
                if (!inList)
                {
                    sb.Append(figures);
                    if (hasPicture && !hasText) return;
                }
                var tag = inList ? "li" : "p";
                sb.Append("<").Append(tag).Append(" class=\"").Append(ClassOf(style.Id)).Append(opening ? " opening" : "").Append("\"");
                var inline = new StringBuilder();
                if (paragraph.AlignOverride != null)
                    inline.Append("text-align: ").Append(paragraph.AlignOverride == "justify" ? "justify" : paragraph.AlignOverride).Append("; ");
                if (paragraph.Indent.HasValue || paragraph.FirstIndent.HasValue)
                {
                    double left, first;
                    paragraph.EffectiveIndents(style, out left, out first);
                    inline.Append("margin-left: ").Append(Pt(left)).Append("pt; text-indent: ").Append(Pt(first - left)).Append("pt; ");
                }
                if (Math.Abs(document.LineSpacing - 1) > 0.001)
                    inline.Append("line-height: ").Append(Ratio(LineHeightRatio(style) * document.LineSpacing)).Append("; ");
                if (inline.Length > 0) sb.Append(" style=\"").Append(inline.ToString().TrimEnd()).Append("\"");
                sb.Append(">");
                var any = false;
                if (inList && figures.Length > 0) { sb.Append(figures); any = true; }
                foreach (var run in paragraph.Runs)
                {
                    if (PivotEdit.IsElement(run)) smallEnd = 0; // l'ouverture s'arrête au premier appel de note, saut de ligne ou image
                    if (run.IsLineBreak) { sb.Append("<br/>"); any = true; continue; }
                    if (run.ImageId != null)
                    {
                        // Seule une image « dans la ligne » reste ici : haute de tant de lignes, posée sur la ligne de base.
                        if (!ImageExport.IsPicture(run) || run.Image == null || !run.Image.IsInline) continue;
                        double shownWidth;
                        var image = ImageForRun(run, out shownWidth);
                        if (image != null)
                        {
                            var em = shownWidth / Math.Max(1, _styles.Body.FontSize);
                            sb.Append("<img class=\"inline\" src=\"").Append(image.Name).Append("\" alt=\"").Append(Esc(run.Image.Alt))
                              .Append("\" style=\"width: ").Append(em.ToString("0.##", CultureInfo.InvariantCulture)).Append("em;\"/>");
                            any = true;
                        }
                        continue;
                    }
                    if (run.FootnoteId != null)
                    {
                        var note = document.FindFootnote(run.FootnoteId);
                        if (note == null) continue;
                        notes.Add(note);
                        var n = notes.Count;
                        sb.Append("<a class=\"noteref\" epub:type=\"noteref\" id=\"fnref").Append(n).Append("\" href=\"#fn").Append(n).Append("\">").Append(n).Append("</a>");
                        any = true;
                        continue;
                    }
                    if (string.IsNullOrEmpty(run.Text)) continue;
                    var css = RunCss(run);
                    var from = offset;
                    offset += run.Text.Length;
                    if (from < smallEnd)
                    {
                        // L'ouverture du chapitre (20/11) : la lettrine, puis les premiers mots en petites capitales.
                        var cap = Math.Max(0, Math.Min(run.Text.Length, capEnd - from));
                        var small = Math.Max(cap, Math.Min(run.Text.Length, smallEnd - from));
                        Span(sb, run.Text.Substring(0, cap), "lettrine", css);
                        Span(sb, run.Text.Substring(cap, small - cap), "ouverture", css);
                        Span(sb, run.Text.Substring(small), null, css);
                    }
                    else if (css.Length > 0) sb.Append("<span style=\"").Append(css).Append("\">").Append(Esc(run.Text)).Append("</span>");
                    else sb.Append(Esc(run.Text));
                    any = true;
                }
                if (!any) sb.Append(" "); // un paragraphe vide garde sa hauteur
                sb.Append("</").Append(tag).Append(">\n");
            }

            private static string RunCss(TextRun run)
            {
                var sb = new StringBuilder();
                if (run.Bold == true) sb.Append("font-weight: bold; ");
                else if (run.Bold == false) sb.Append("font-weight: normal; ");
                if (!string.IsNullOrEmpty(run.Weight)) sb.Append("font-weight: ").Append(WeightCss(run.Weight)).Append("; ");
                if (run.Italic == true) sb.Append("font-style: italic; ");
                else if (run.Italic == false) sb.Append("font-style: normal; ");
                var decorations = "";
                if (run.Underline == true) decorations += " underline";
                if (run.Strike == true) decorations += " line-through";
                if (decorations.Length > 0) sb.Append("text-decoration:").Append(decorations).Append("; ");
                if (run.SmallCaps == true) sb.Append("font-variant: small-caps; "); // 0.50.0
                // En attribut style="…", les guillemets doubles couperaient
                // l'attribut : apostrophes (revue 22/09).
                if (run.FontFamily != null) sb.Append("font-family: ").Append(FontFamilyCss(run.FontFamily).Replace("\"", "'")).Append("; ");
                if (run.FontSize.HasValue) sb.Append("font-size: ").Append(Pt(run.FontSize.Value)).Append("pt; ");
                if (run.Color != null) sb.Append("color: ").Append(run.Color).Append("; ");
                if (run.Highlight != null) sb.Append("background-color: ").Append(run.Highlight).Append("; ");
                if (run.Tracking.HasValue && Math.Abs(run.Tracking.Value) > 0.01)
                    sb.Append("letter-spacing: ").Append((run.Tracking.Value / 1000.0).ToString("0.###", CultureInfo.InvariantCulture)).Append("em; ");
                return sb.ToString().TrimEnd();
            }

            private static string WeightCss(string name)
            {
                switch (name)
                {
                    case "Thin": return "100";
                    case "Light": return "300";
                    case "Medium": return "500";
                    case "SemiBold": return "600";
                    case "Bold": return "700";
                    case "Black": return "900";
                    default: return "400";
                }
            }

            // ---------------------------------------------------------- images

            /// <summary>L'image du projet dans le manifeste (une fois) : PNG,
            /// JPEG et GIF tels quels ; tout autre format (BMP…) converti en PNG.</summary>
            private ImageFile ImageFor(string projectImageId, string forcedName)
            {
                if (projectImageId == null) return null;
                ImageFile known;
                if (forcedName == null && _imageByProjectId.TryGetValue(projectImageId, out known)) return known;
                var source = _project.FindImage(projectImageId);
                if (source == null || source.Bytes == null || source.Bytes.Length == 0) return null;
                var extension = (source.Extension ?? ".png").ToLowerInvariant();
                var bytes = source.Bytes;
                string mediaType;
                if (extension == ".jpg" || extension == ".jpeg") mediaType = "image/jpeg";
                else if (extension == ".gif") mediaType = "image/gif";
                else if (extension == ".png") mediaType = "image/png";
                else
                {
                    bytes = ToPng(bytes);
                    if (bytes == null) return null;
                    extension = ".png";
                    mediaType = "image/png";
                }
                var number = _imageByProjectId.Count + 1;
                var image = new ImageFile
                {
                    Id = forcedName ?? "img" + number,
                    Name = "images/" + (forcedName ?? "img" + number) + extension,
                    MediaType = mediaType,
                    Bytes = bytes
                };
                _images.Add(image);
                if (forcedName == null) _imageByProjectId[projectImageId] = image;
                return image;
            }

            private static byte[] ToPng(byte[] bytes)
            {
                try { return Platform.Images.ToPng(bytes); }
                catch { return null; }
            }

            // ---------------------------------------------------------- figures (lot F, 07/12)

            private static readonly string[] EpubFormats = { ".png", ".jpg", ".jpeg", ".gif" };
            private readonly Dictionary<string, ImageFile> _imageByKey = new Dictionary<string, ImageFile>();
            private Dictionary<TextRun, int> _figures;
            private int _figureOffset;

            /// <summary>Les numéros de figure d'un chapitre : ils courent d'un chapitre à l'autre, comme dans le livre.</summary>
            private void CountFigures(TextDocument document)
            {
                _figures = new Dictionary<TextRun, int>();
                foreach (var pair in ImageExport.Figures(document)) _figures[pair.Key] = pair.Value + _figureOffset;
                _figureOffset += _figures.Count;
            }

            /// <summary>La largeur de la zone de texte du projet : ce à quoi la taille d'une image se rapporte.</summary>
            private double ColumnWidth
            {
                get
                {
                    var page = _project.Page ?? new PageSetup();
                    return Math.Max(1, page.ContentWidthPx);
                }
            }

            /// <summary>L'image d'un run dans le manifeste : le fichier du
            /// projet, ou — pour un cadre rogné, tourné, retouché — l'image
            /// telle que la page la montre, rendue en PNG. La même image posée
            /// deux fois de la même façon n'entre qu'une fois.</summary>
            private ImageFile ImageForRun(TextRun run, out double shownWidth)
            {
                shownWidth = 0;
                var exported = ImageExport.For(run, _project, ColumnWidth, EpubFormats);
                if (exported == null) return null;
                shownWidth = exported.Width;
                if (!exported.Rendered) return ImageFor(run.ImageId, null);
                ImageFile known;
                if (_imageByKey.TryGetValue(exported.Key, out known)) return known;
                var name = "fig" + (_imageByKey.Count + 1);
                var image = new ImageFile { Id = name, Name = "images/" + name + ".png", MediaType = "image/png", Bytes = exported.Bytes };
                _images.Add(image);
                _imageByKey[exported.Key] = image;
                return image;
            }

            /// <summary>Une figure : l'image à sa taille RELATIVE (sa part de la
            /// largeur du texte — une liseuse n'a pas de page fixe), flottante à
            /// gauche ou à droite quand le texte l'habille, et sa légende.</summary>
            private void FigureXhtml(StringBuilder sb, TextRun run)
            {
                double shownWidth;
                var image = ImageForRun(run, out shownWidth);
                if (image == null) return;
                var layout = run.Image ?? new ImageLayout();
                var column = ColumnWidth;
                var percent = Math.Max(5, Math.Min(100, Math.Round(shownWidth / column * 100)));
                var side = "";
                if (layout.IsWrap && percent <= 70)
                {
                    var pin = layout.ActivePinH;
                    if (pin == ImageLayout.PinInner) side = " fig-left";
                    else if (pin != null) side = " fig-right";
                    else if (layout.X.HasValue) side = layout.X.Value + shownWidth / 2 < column / 2 ? " fig-left" : " fig-right";
                }
                sb.Append("<figure class=\"fig").Append(side).Append("\" style=\"width: ").Append(percent.ToString("0", CultureInfo.InvariantCulture)).Append("%;\">")
                  // Le texte alternatif saisi au panneau « Image » (lot B, 05/12) : lu par les liseuses.
                  .Append("<img src=\"").Append(image.Name).Append("\" alt=\"").Append(Esc(layout.Alt)).Append("\"/>");
                var caption = ImageExport.CaptionOf(run, _figures);
                var credit = ImageExport.CreditOf(run);
                if (caption.Length > 0 || credit.Length > 0)
                {
                    sb.Append("<figcaption>").Append(Esc(caption));
                    if (credit.Length > 0) sb.Append("<span class=\"credit\">").Append(Esc(credit)).Append("</span>");
                    sb.Append("</figcaption>");
                }
                sb.Append("</figure>\n");
            }

            // ---------------------------------------------------------- helpers

            private static string ClassOf(string styleId)
            {
                var sb = new StringBuilder("s-");
                foreach (var c in styleId ?? "body")
                    sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
                return sb.ToString();
            }

            private static string Pt(double px)
            {
                return (px * 0.75).ToString("0.##", CultureInfo.InvariantCulture);
            }

            private static string Ratio(double value)
            {
                return value.ToString("0.###", CultureInfo.InvariantCulture);
            }
        }

        /// <summary>L'échappement XML — et les caractères de contrôle interdits
        /// dans un XML (sauf tabulation et retours) tombent.</summary>
        public static string Esc(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var sb = new StringBuilder(text.Length + 8);
            foreach (var c in text)
            {
                switch (c)
                {
                    case '&': sb.Append("&amp;"); break;
                    case '<': sb.Append("&lt;"); break;
                    case '>': sb.Append("&gt;"); break;
                    case '"': sb.Append("&quot;"); break;
                    default:
                        if (c < 0x20 && c != '\t' && c != '\n' && c != '\r') break;
                        sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }
    }
}
