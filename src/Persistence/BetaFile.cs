using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Marabook.Model;

namespace Marabook.Persistence
{
    /// <summary>Un écrit d'un fichier de relecture.</summary>
    public class BetaText
    {
        public string Id = "";
        public string Title = "";
        public TextDocument Document = new TextDocument();
        public Chaptering Chaptering = new Chaptering();
        public int Words;
        public int Signs;
    }

    /// <summary>La couche du RELECTEUR dans un .beta : qui il est, où il en
    /// est, sa fiche. Ses remarques, elles, sont les annotations des textes.</summary>
    public class BetaReading
    {
        public string Reader = "";
        public string StartedAt = "";
        public string SavedAt = "";
        public string ReturnedAt = "";
        public bool Rendered;
        public ReviewAnswers Answers = new ReviewAnswers();
        public List<string> ReadItems = new List<string>();
        public string LastItemId = "";  // la place : l'écrit ouvert en dernier…
        public int LastParagraph;       // …et le paragraphe où la lecture s'est arrêtée
        // LE MARQUE-PAGE (02/12, Rémi) : UN marqueur que le relecteur pose ou retire lui-même ; la
        // relecture rouvre dessus (à défaut, sur la place ci-dessus).
        public string BookmarkItemId = "";
        public int BookmarkParagraph = -1;
        public bool HasBookmark { get { return !string.IsNullOrEmpty(BookmarkItemId) && BookmarkParagraph >= 0; } }
    }

    /// <summary>Le contenu d'un fichier .beta.</summary>
    public class BetaPackage
    {
        public int Format = BetaFile.FormatVersion;
        public string AppVersion = "";
        public string SendingId = "";
        public string Title = "";
        public string Author = "";   // "" = l'auteur a choisi de ne pas paraître
        public string Date = "";
        public string Deadline = "";
        public string Message = "";
        public string Reader = "";   // le relecteur à qui CE fichier est destiné ("" = à quiconque)
        public int Pages;            // les pages du manuscrit telles que Marabook les compose (0 = inconnu)
        public List<BetaText> Texts = new List<BetaText>();
        public StyleSheet Styles = StyleSheet.CreateDefault();
        public PageSetup Page = new PageSetup();
        public Dictionary<string, ProjectImage> Images = new Dictionary<string, ProjectImage>();
        public ReviewSheet Sheet;    // null = pas de fiche
        public BetaReading Reading = new BetaReading();
        /// <summary>Écrit par un Marabook plus récent que celui-ci : lisible au
        /// mieux, mais on ne le réécrit pas (il perdrait ce qu'on n'y comprend pas).</summary>
        public bool NewerFormat;

        public int Words { get { var total = 0; foreach (var text in Texts) total += text.Words; return total; } }
        public int Signs { get { var total = 0; foreach (var text in Texts) total += text.Signs; return total; } }

        public BetaText Find(string id)
        {
            foreach (var text in Texts) if (text.Id == id) return text;
            return null;
        }

        /// <summary>Le nombre de remarques posées par le relecteur.</summary>
        public int NoteCount
        {
            get { var total = 0; foreach (var text in Texts) total += text.Document.AnnotationOrder(false).Count; return total; }
        }

        /// <summary>Les pages à inscrire sur la fiche : celles que l'auteur a
        /// vues composées, sinon une estimation (1 500 signes la page).</summary>
        public int PagesForSheet { get { return Pages > 0 ? Pages : ReviewMath.EstimatedPages(Signs); } }

        /// <summary>Pose dans la fiche les champs d'en-tête que le manuscrit
        /// renseigne seul — sans écraser ce que le relecteur a déjà corrigé.</summary>
        public void PrefillHeader()
        {
            if (Sheet == null) return;
            foreach (var block in Sheet.Blocks)
            {
                if (block.Kind != ReviewBlockKind.Header) continue;
                foreach (var field in block.Fields)
                {
                    // Ce que Marabook COMPTE (signes, mots, pages) n'est pas à la main du relecteur : toujours recalculé.
                    if (Reading.Answers.Fields.ContainsKey(field.Id) && !ReviewField.IsComputed(field.Source)) continue;
                    var value = ReviewMath.FieldValue(field.Source, Title, Author, Signs, Words, PagesForSheet);
                    if (!string.IsNullOrEmpty(value)) Reading.Answers.Fields[field.Id] = value;
                }
            }
        }
    }

    /// <summary>LE FICHIER DE RELECTURE (2.0.0, 02/12/2026) — « .beta » : ce
    /// qu'un auteur sort de son .plot pour ses relecteurs, et ce qu'ils lui
    /// rendent. Une archive ZIP, comme le .plot :
    ///
    ///   beta.json          le manifeste : version du format, envoi, titre, auteur,
    ///                      date, échéance, mot de l'auteur, relecteur destinataire,
    ///                      et la liste des écrits (id, titre, mots, signes, chapitrage)
    ///   styles.json        les styles de paragraphe (la forme du .plot)
    ///   page.json          la mise en page
    ///   texts/&lt;id&gt;.json    un écrit, dans la forme du .plot — le texte est FIGÉ ;
    ///                      les annotations qu'il porte sont les remarques du relecteur
    ///   images/&lt;id&gt;&lt;ext&gt;  les images que citent les écrits
    ///   sheet.json         le modèle de fiche de relecture joint (absent = aucune)
    ///   reading.json       la couche du relecteur : son nom, sa fiche, où il en est
    ///
    /// L'aller et le retour sont LE MÊME fichier : rendu, il porte en plus les
    /// annotations et reading.json. Rien d'autre ne part du projet — ni les
    /// fiches d'univers, ni les notes, ni les versions, ni les annotations de
    /// l'auteur. Mêmes doctrines que le .plot : version entière, écriture
    /// atomique, un fichier d'un format plus récent est lu sans être réécrit.</summary>
    public static class BetaFile
    {
        public const string Extension = ".beta";
        public const string OpenFilter = "Relectures Marabook (*.beta)|*.beta|Tous les fichiers (*.*)|*.*";
        public const int FormatVersion = 1;

        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        // ------------------------------------------------------------ côté auteur

        /// <summary>Le paquet d'un envoi : chaque écrit dans SA VERSION D'ENVOI
        /// (le texte qui part est exactement celui que les retours viseront),
        /// sans les annotations de l'auteur ; les images citées ; les styles et
        /// la page. « reader » inscrit d'avance le destinataire.</summary>
        public static BetaPackage Build(Project project, ReviewSending sending, string reader, int pages)
        {
            var package = new BetaPackage
            {
                AppVersion = AppInfo.Version,
                SendingId = sending.Id,
                Title = sending.Title ?? "",
                Author = sending.AuthorHidden ? "" : (project.Author ?? ""),
                Date = sending.Date ?? "",
                Deadline = sending.Deadline ?? "",
                Message = sending.Message ?? "",
                Reader = (reader ?? "").Trim(),
                Pages = pages,
                Sheet = sending.Sheet == null ? null : sending.Sheet.Clone()
            };
            BinderItem first = null;
            foreach (var sent in sending.Texts)
            {
                var item = project.FindById(sent.ItemId);
                var snapshot = ReviewFlow.SnapshotOf(project, sent);
                var source = snapshot != null ? snapshot.Document : item != null ? item.Document : null;
                if (source == null) continue;
                if (first == null) first = item;
                var document = ReviewFlow.Outgoing(source);
                var stats = Correction.TextStats.Compute(document.ToPlainText());
                package.Texts.Add(new BetaText
                {
                    Id = sent.ItemId,
                    Title = sent.Title ?? "",
                    Document = document,
                    Chaptering = item == null ? new Chaptering() : Chaptering.Of(item),
                    Words = stats.Words,
                    Signs = stats.Sec
                });
                foreach (var paragraph in document.Paragraphs)
                    foreach (var run in paragraph.Runs)
                    {
                        if (run.ImageId == null || package.Images.ContainsKey(run.ImageId)) continue;
                        var image = project.FindImage(run.ImageId);
                        if (image != null && image.Bytes != null) package.Images[run.ImageId] = image;
                    }
            }
            package.Styles = first == null ? project.Styles : project.Styles.EffectiveFor(first);
            package.Page = (first == null ? project.Page : BookInfo.CountingPageFor(first, project)).Clone();
            return package;
        }

        /// <summary>Le nom de fichier proposé : « Titre — relecture.beta », ou
        /// « Titre — pour Prénom.beta » ; rendu : « Titre — relecture de Prénom.beta ».</summary>
        public static string SuggestedName(string title, string reader, bool rendered)
        {
            var name = string.IsNullOrWhiteSpace(title) ? "Relecture" : title.Trim();
            reader = (reader ?? "").Trim();
            if (rendered) name += reader.Length > 0 ? " — relecture de " + reader : " — relecture rendue";
            else name += reader.Length > 0 ? " — pour " + reader : " — relecture";
            return FileNames.Clean(name, "Relecture") + Extension;
        }

        // ------------------------------------------------------------ écrire

        public static void Save(BetaPackage package, string path)
        {
            if (package == null) throw new ArgumentNullException("package");
            if (package.NewerFormat)
                throw new InvalidOperationException("Ce fichier de relecture vient d'un Marabook plus récent : mettez Marabook à jour pour l'enregistrer.");
            var temp = path + ".tmp";
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                Put(archive, "beta.json", Json.Write(BuildManifest(package)));
                Put(archive, "styles.json", Json.Write(PlotFile.BuildStyles(package.Styles ?? StyleSheet.CreateDefault())));
                Put(archive, "page.json", PlotFile.SerializePageSetup(package.Page));
                foreach (var text in package.Texts)
                    Put(archive, "texts/" + text.Id + ".json", PlotFile.SerializeDocument(text.Document));
                foreach (var pair in package.Images)
                {
                    if (pair.Value == null || pair.Value.Bytes == null) continue;
                    var entry = archive.CreateEntry("images/" + pair.Key + (pair.Value.Extension ?? ""), CompressionLevel.NoCompression);
                    using (var output = entry.Open()) output.Write(pair.Value.Bytes, 0, pair.Value.Bytes.Length);
                }
                if (package.Sheet != null) Put(archive, "sheet.json", Json.Write(ReviewJson.BuildSheet(package.Sheet)));
                Put(archive, "reading.json", Json.Write(BuildReading(package.Reading ?? new BetaReading())));
            }
            // Écriture atomique : le fichier d'avant reste entier tant que le neuf n'est pas complet.
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }

        private static void Put(ZipArchive archive, string name, string content)
        {
            var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
            using (var output = entry.Open())
            {
                var bytes = Utf8.GetBytes(content);
                output.Write(bytes, 0, bytes.Length);
            }
        }

        private static Dictionary<string, object> BuildManifest(BetaPackage package)
        {
            var manifest = new Dictionary<string, object>();
            manifest["beta"] = FormatVersion;
            manifest["app"] = AppInfo.Version;
            manifest["sending"] = package.SendingId ?? "";
            manifest["title"] = package.Title ?? "";
            if (!string.IsNullOrEmpty(package.Author)) manifest["author"] = package.Author;
            manifest["date"] = package.Date ?? "";
            if (!string.IsNullOrEmpty(package.Deadline)) manifest["deadline"] = package.Deadline;
            if (!string.IsNullOrEmpty(package.Message)) manifest["message"] = package.Message;
            if (!string.IsNullOrEmpty(package.Reader)) manifest["reader"] = package.Reader;
            if (package.Pages > 0) manifest["pages"] = package.Pages;
            var texts = new List<object>();
            foreach (var text in package.Texts)
            {
                var t = new Dictionary<string, object>();
                t["id"] = text.Id;
                t["title"] = text.Title ?? "";
                t["words"] = text.Words;
                t["signs"] = text.Signs;
                var c = text.Chaptering ?? new Chaptering();
                var chaptering = new Dictionary<string, object>();
                if (c.OffPagination) chaptering["offPagination"] = true;
                if (c.NoFolio) chaptering["noFolio"] = true;
                if (c.NotChapter) chaptering["notChapter"] = true;
                if (c.OffToc) chaptering["offToc"] = true;
                if (c.OffStory) chaptering["offStory"] = true;
                if (c.OffCharts) chaptering["offCharts"] = true;
                if (!string.IsNullOrEmpty(c.Place)) chaptering["place"] = c.Place;
                if (chaptering.Count > 0) t["chaptering"] = chaptering;
                texts.Add(t);
            }
            manifest["texts"] = texts;
            return manifest;
        }

        private static Dictionary<string, object> BuildReading(BetaReading reading)
        {
            var node = new Dictionary<string, object>();
            node["reader"] = reading.Reader ?? "";
            if (!string.IsNullOrEmpty(reading.StartedAt)) node["startedAt"] = reading.StartedAt;
            if (!string.IsNullOrEmpty(reading.SavedAt)) node["savedAt"] = reading.SavedAt;
            if (!string.IsNullOrEmpty(reading.ReturnedAt)) node["returnedAt"] = reading.ReturnedAt;
            if (reading.Rendered) node["rendered"] = true;
            node["answers"] = ReviewJson.BuildAnswers(reading.Answers ?? new ReviewAnswers());
            if (reading.ReadItems.Count > 0) node["read"] = new List<object>(reading.ReadItems.ToArray());
            if (!string.IsNullOrEmpty(reading.LastItemId))
            {
                node["lastItem"] = reading.LastItemId;
                node["lastParagraph"] = reading.LastParagraph;
            }
            if (reading.HasBookmark)
            {
                node["bookmarkItem"] = reading.BookmarkItemId;
                node["bookmarkParagraph"] = reading.BookmarkParagraph;
            }
            return node;
        }

        // ------------------------------------------------------------ lire

        /// <summary>Vrai si le fichier a l'air d'un .beta (une archive avec son
        /// manifeste) — pour dire autre chose que « illisible » à qui se trompe
        /// de fichier.</summary>
        public static bool LooksLikeBeta(string path)
        {
            try
            {
                using (var archive = ZipFile.OpenRead(path)) return archive.GetEntry("beta.json") != null;
            }
            catch (Exception) { return false; }
        }

        public static BetaPackage Load(string path)
        {
            using (var archive = ZipFile.OpenRead(path))
            {
                var manifestEntry = archive.GetEntry("beta.json");
                if (manifestEntry == null) throw new InvalidDataException("Ce fichier n'est pas une relecture Marabook (pas de manifeste).");
                var manifest = Json.Parse(ReadText(manifestEntry));
                var package = new BetaPackage();
                package.Format = Json.AsInt(Json.Field(manifest, "beta"), 1);
                package.NewerFormat = package.Format > FormatVersion;
                package.AppVersion = Json.AsString(Json.Field(manifest, "app")) ?? "";
                package.SendingId = Json.AsString(Json.Field(manifest, "sending")) ?? "";
                package.Title = Json.AsString(Json.Field(manifest, "title")) ?? "";
                package.Author = Json.AsString(Json.Field(manifest, "author")) ?? "";
                package.Date = Json.AsString(Json.Field(manifest, "date")) ?? "";
                package.Deadline = Json.AsString(Json.Field(manifest, "deadline")) ?? "";
                package.Message = Json.AsString(Json.Field(manifest, "message")) ?? "";
                package.Reader = Json.AsString(Json.Field(manifest, "reader")) ?? "";
                package.Pages = Json.AsInt(Json.Field(manifest, "pages"), 0);

                var stylesEntry = archive.GetEntry("styles.json");
                if (stylesEntry != null)
                    try { package.Styles = PlotFile.ReadStyles(ReadText(stylesEntry)); } catch (Exception) { package.Styles = StyleSheet.CreateDefault(); }
                var pageEntry = archive.GetEntry("page.json");
                if (pageEntry != null)
                    try { package.Page = PlotFile.DeserializePageSetup(ReadText(pageEntry)); } catch (Exception) { package.Page = new PageSetup(); }

                var texts = Json.AsList(Json.Field(manifest, "texts"));
                if (texts != null)
                    foreach (var entry in texts)
                    {
                        var t = Json.AsObject(entry);
                        var id = t == null ? null : Json.AsString(Json.Field(t, "id"));
                        if (string.IsNullOrEmpty(id)) continue;
                        var text = new BetaText
                        {
                            Id = id,
                            Title = Json.AsString(Json.Field(t, "title")) ?? "",
                            Words = Json.AsInt(Json.Field(t, "words"), 0),
                            Signs = Json.AsInt(Json.Field(t, "signs"), 0)
                        };
                        var c = Json.Field(t, "chaptering");
                        if (c != null)
                            text.Chaptering = new Chaptering
                            {
                                OffPagination = Json.AsBool(Json.Field(c, "offPagination"), false),
                                NoFolio = Json.AsBool(Json.Field(c, "noFolio"), false),
                                NotChapter = Json.AsBool(Json.Field(c, "notChapter"), false),
                                OffToc = Json.AsBool(Json.Field(c, "offToc"), false),
                                OffStory = Json.AsBool(Json.Field(c, "offStory"), false),
                                OffCharts = Json.AsBool(Json.Field(c, "offCharts"), false),
                                Place = Json.AsString(Json.Field(c, "place"))
                            };
                        var textEntry = archive.GetEntry("texts/" + id + ".json");
                        if (textEntry != null) text.Document = PlotFile.DeserializeDocument(ReadText(textEntry));
                        package.Texts.Add(text);
                    }

                foreach (var entry in archive.Entries)
                {
                    if (!entry.FullName.StartsWith("images/", StringComparison.Ordinal)) continue;
                    var file = entry.FullName.Substring("images/".Length);
                    var dot = file.LastIndexOf('.');
                    var imageId = dot > 0 ? file.Substring(0, dot) : file;
                    package.Images[imageId] = new ProjectImage { Bytes = ReadBytes(entry), Extension = dot > 0 ? file.Substring(dot) : ".png" };
                }

                var sheetEntry = archive.GetEntry("sheet.json");
                if (sheetEntry != null) package.Sheet = ReviewJson.ReadSheet(Json.Parse(ReadText(sheetEntry)));

                var readingEntry = archive.GetEntry("reading.json");
                if (readingEntry != null)
                {
                    var node = Json.Parse(ReadText(readingEntry));
                    var reading = package.Reading;
                    reading.Reader = Json.AsString(Json.Field(node, "reader")) ?? "";
                    reading.StartedAt = Json.AsString(Json.Field(node, "startedAt")) ?? "";
                    reading.SavedAt = Json.AsString(Json.Field(node, "savedAt")) ?? "";
                    reading.ReturnedAt = Json.AsString(Json.Field(node, "returnedAt")) ?? "";
                    reading.Rendered = Json.AsBool(Json.Field(node, "rendered"), false);
                    reading.Answers = ReviewJson.ReadAnswers(Json.Field(node, "answers")) ?? new ReviewAnswers();
                    reading.ReadItems = Json.AsStringList(Json.Field(node, "read"));
                    reading.LastItemId = Json.AsString(Json.Field(node, "lastItem")) ?? "";
                    reading.LastParagraph = Json.AsInt(Json.Field(node, "lastParagraph"), 0);
                    reading.BookmarkItemId = Json.AsString(Json.Field(node, "bookmarkItem")) ?? "";
                    reading.BookmarkParagraph = Json.AsInt(Json.Field(node, "bookmarkParagraph"), -1);
                }
                return package;
            }
        }

        private static string ReadText(ZipArchiveEntry entry)
        {
            using (var reader = new StreamReader(entry.Open(), Encoding.UTF8)) return reader.ReadToEnd();
        }

        private static byte[] ReadBytes(ZipArchiveEntry entry)
        {
            using (var input = entry.Open())
            using (var memory = new MemoryStream())
            {
                input.CopyTo(memory);
                return memory.ToArray();
            }
        }

        // ------------------------------------------------------------ du paquet au modèle

        /// <summary>Le projet de TRAVAIL du mode relecture : les écrits du
        /// paquet sous un seul dossier, ses styles, sa page, ses images. Les
        /// BinderItem portent les documents du paquet eux-mêmes : annoter
        /// l'écrit à l'écran, c'est annoter le paquet.</summary>
        public static Project ToProject(BetaPackage package, out List<BinderItem> items)
        {
            var project = new Project { Name = package.Title, Author = package.Author, Styles = package.Styles, Page = package.Page };
            foreach (var pair in package.Images) project.Images[pair.Key] = pair.Value;
            var folder = new BinderItem { Kind = ItemKind.Folder, Title = package.Title };
            items = new List<BinderItem>();
            foreach (var text in package.Texts)
            {
                var item = new BinderItem { Id = text.Id, Kind = ItemKind.Text, Title = text.Title, Document = text.Document };
                (text.Chaptering ?? new Chaptering()).ApplyTo(item);
                folder.Children.Add(item);
                items.Add(item);
            }
            project.Roots.Add(folder);
            project.RelinkParents();
            return project;
        }

        /// <summary>Le RETOUR que porte un .beta : les remarques du relecteur
        /// (ses annotations, avec leur place) et sa fiche.</summary>
        public static ReviewReturn ToReturn(BetaPackage package)
        {
            var reading = package.Reading ?? new BetaReading();
            var r = new ReviewReturn
            {
                SendingId = package.SendingId ?? "",
                Reader = string.IsNullOrWhiteSpace(reading.Reader) ? (package.Reader ?? "") : reading.Reader.Trim(),
                ReturnedAt = reading.ReturnedAt ?? "",
                ImportedAt = ReviewFlow.Now(),
                Rendered = reading.Rendered,
                Source = ReviewReturn.SourceBeta,
                Answers = package.Sheet == null ? null : (reading.Answers ?? new ReviewAnswers()).Clone()
            };
            r.ReadItems.AddRange(reading.ReadItems);
            foreach (var text in package.Texts)
                r.Notes.AddRange(ReviewFlow.ExtractNotes(text.Document, text.Id));
            return r;
        }
    }

    /// <summary>LE MODÈLE DE FICHE DE RELECTURE EN FICHIER (2.0.0) — « .loupe »,
    /// pour qui passe un texte à la loupe : un JSON { "loupe": 1, "sheet": {…} }
    /// qu'un relecteur aguerri donne à un auteur, ou un comité à ses membres.</summary>
    public static class LoupeFile
    {
        public const string Extension = ".loupe";
        public const string OpenFilter = "Fiches de relecture Marabook (*.loupe)|*.loupe|Tous les fichiers (*.*)|*.*";
        public const int FormatVersion = 1;

        public static string Serialize(ReviewSheet sheet)
        {
            var root = new Dictionary<string, object>();
            root["loupe"] = FormatVersion;
            root["app"] = AppInfo.Version;
            root["sheet"] = ReviewJson.BuildSheet(sheet);
            return Json.Write(root);
        }

        /// <summary>La fiche d'un .loupe, à identifiants NEUFS (l'importer deux
        /// fois donne deux fiches) ; lève si le texte n'en est pas un.</summary>
        public static ReviewSheet Deserialize(string json)
        {
            object root;
            try { root = Json.Parse(json ?? ""); }
            catch (Exception) { throw new InvalidDataException("Ce fichier n'est pas une fiche de relecture Marabook."); }
            if (Json.Field(root, "loupe") == null) throw new InvalidDataException("Ce fichier n'est pas une fiche de relecture Marabook.");
            var sheet = ReviewJson.ReadSheet(Json.Field(root, "sheet"));
            if (sheet == null) throw new InvalidDataException("Cette fiche de relecture est vide.");
            return sheet.Fresh();
        }

        public static void Save(ReviewSheet sheet, string path)
        {
            File.WriteAllText(path, Serialize(sheet), new UTF8Encoding(false));
        }

        public static ReviewSheet Load(string path)
        {
            return Deserialize(File.ReadAllText(path, Encoding.UTF8));
        }

        public static string SuggestedName(ReviewSheet sheet)
        {
            return FileNames.Clean(sheet.Name, "Fiche de relecture") + Extension;
        }
    }
}
