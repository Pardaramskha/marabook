using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Marabook.Exchange;
using Marabook.Model;

namespace Marabook.Tests
{
    /// <summary>C111 — quatre pertes du document pivot (2.0.0, 25/12/2026). Le DLC « Toolbox »
    /// convertit des textes d'un format à l'autre en passant par TextDocument : ce qui se perdait
    /// en route dans Marabook se serait perdu dans chaque conversion. Constaté sur un petit
    /// document : les titres écrits dans un .docx n'étaient pas des titres pour Word (ni volet de
    /// navigation, ni sommaire) ; les titres d'un .docx de Pandoc devenaient un style « heading 1 »
    /// que rien ne reconnaissait ; les listes d'un .odt sortaient en paragraphes simples ; et le
    /// barré de Markdown devait faire l'aller-retour.</summary>
    public static class PivotLossesTests
    {
        public static void Run(Harness t)
        {
            t.Suite("C111 — pertes du document pivot : titres Word, listes OpenDocument, barré Markdown");
            var dir = Path.Combine(Path.GetTempPath(), "marabook-tests-c111-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                WordHeadingsWritten(t, dir);
                WordHeadingsRead(t, dir);
                OdtLists(t, dir);
                MarkdownStrike(t, dir);
                // Second lot (25/12) : un document de référence écrit par LibreOffice, passé dans les lecteurs.
                Tables(t, dir);
                OdtHeadings(t, dir);
                RtfHeadingsAndLists(t);
                Quotes(t, dir);
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        private static TextParagraph P(string text, string style = "body", string list = null, int level = 0)
        {
            var paragraph = new TextParagraph { StyleId = style, ListKind = list, ListLevel = level };
            paragraph.Runs.Add(new TextRun { Text = text });
            return paragraph;
        }

        private static string Flat(TextParagraph paragraph)
        {
            var sb = new StringBuilder();
            foreach (var run in paragraph.Runs) sb.Append(run.Text);
            return sb.ToString();
        }

        private static string Entry(string path, string name)
        {
            using (var zip = ZipFile.OpenRead(path))
            {
                var entry = zip.GetEntry(name);
                if (entry == null) return null;
                using (var reader = new StreamReader(entry.Open(), Encoding.UTF8)) return reader.ReadToEnd();
            }
        }

        /// <summary>Le fragment &lt;w:style …&gt;…&lt;/w:style&gt; d'un styleId.</summary>
        private static string StyleOf(string stylesXml, string styleId)
        {
            var start = stylesXml.IndexOf("w:styleId=\"" + styleId + "\"", StringComparison.Ordinal);
            if (start < 0) return "";
            var end = stylesXml.IndexOf("</w:style>", start, StringComparison.Ordinal);
            return end < 0 ? "" : stylesXml.Substring(start, end - start);
        }

        // ------------------------------------------------------------ 1. Word, écriture

        /// <summary>Word ne reconnaît un titre qu'à son style natif (nommé « heading n » dans le
        /// fichier, quelle que soit la langue) ou à son niveau de plan. Nos « Titre 1 » et
        /// « Titre 2 » partaient sous ce nom français, sans niveau : un style quelconque.</summary>
        private static void WordHeadingsWritten(Harness t, string dir)
        {
            var styles = StyleSheet.CreateDefault();
            var third = styles.Find("title2").Clone();
            third.Id = "abc123"; third.Name = "Titre 3"; third.FontSize = 17;
            styles.Styles.Add(third);
            var document = new TextDocument();
            document.Paragraphs.Add(P("Chapitre premier", "title1"));
            document.Paragraphs.Add(P("Une scène", "title2"));
            document.Paragraphs.Add(P("Un intertitre", "abc123"));
            document.Paragraphs.Add(P("Le texte court."));
            var path = Path.Combine(dir, "titres.docx");
            Docx.Export(document, styles, path);
            var xml = Entry(path, "word/styles.xml");

            t.Check(StyleOf(xml, "title1").Contains("<w:name w:val=\"heading 1\"/>"), "docx écrit : « Titre 1 » porte le nom natif « heading 1 »");
            t.Check(StyleOf(xml, "title1").Contains("<w:outlineLvl w:val=\"0\"/>"), "…et le niveau de plan 0");
            t.Check(StyleOf(xml, "title2").Contains("<w:name w:val=\"heading 2\"/>") && StyleOf(xml, "title2").Contains("<w:outlineLvl w:val=\"1\"/>"), "docx écrit : « Titre 2 » est « heading 2 », niveau de plan 1");
            t.Check(StyleOf(xml, "abc123").Contains("<w:name w:val=\"heading 3\"/>") && StyleOf(xml, "abc123").Contains("<w:outlineLvl w:val=\"2\"/>"), "docx écrit : un style maison nommé « Titre 3 » est « heading 3 », niveau de plan 2");
            t.Check(!StyleOf(xml, "body").Contains("outlineLvl") && StyleOf(xml, "body").Contains("<w:name w:val=\"Corps\"/>"), "docx écrit : le corps garde son nom et n'a pas de niveau de plan");
            t.Check(Entry(path, "word/document.xml").Contains("<w:pStyle w:val=\"title1\"/>"), "docx écrit : le paragraphe renvoie toujours à l'identifiant du style");

            // L'aller-retour, dans le même projet puis dans un projet neuf.
            var back = Docx.Import(path, styles);
            t.Check(back.Paragraphs.Count == 4 && back.Paragraphs[0].StyleId == "title1" && back.Paragraphs[1].StyleId == "title2"
                && back.Paragraphs[2].StyleId == "abc123" && back.Paragraphs[3].StyleId == "body", "docx relu dans le même projet : chaque paragraphe retrouve son style");
            var fresh = StyleSheet.CreateDefault();
            var before = fresh.Styles.Count;
            back = Docx.Import(path, fresh);
            t.Check(back.Paragraphs[0].StyleId == "title1" && back.Paragraphs[1].StyleId == "title2", "docx relu dans un projet neuf : Titre 1 et Titre 2 retrouvés");
            var created = fresh.Find(back.Paragraphs[2].StyleId);
            t.Check(fresh.Styles.Count == before + 1 && created.Name == "Titre 3", "…le troisième niveau y arrive sous le nom « Titre 3 », pas « heading 3 » (" + created.Name + ")");
            t.Check(ExportBlankPages.IsTitleStyle(fresh, created.Id), "…et Marabook le tient pour un titre");
            foreach (var style in fresh.Styles)
                t.Check(!(style.Name ?? "").StartsWith("heading", StringComparison.OrdinalIgnoreCase), "…aucun style « heading » n'entre dans le projet (" + style.Name + ")");
        }

        // ------------------------------------------------------------ 2. Word, lecture

        private static void Zip(string path, params string[] nameThenContent)
        {
            using (var stream = new FileStream(path, FileMode.Create))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
                for (var i = 0; i + 1 < nameThenContent.Length; i += 2)
                    using (var writer = new StreamWriter(zip.CreateEntry(nameThenContent[i]).Open(), new UTF8Encoding(false)))
                        writer.Write(nameThenContent[i + 1]);
        }

        private const string W = "xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"";

        /// <summary>Un .docx à la façon de Pandoc : les titres portent les styles natifs
        /// (styleId « Heading1 », nom « heading 1 »), jamais un style à nous. Ils devenaient un
        /// style neuf nommé « heading 1 », que ni la Pile, ni l'export Markdown, ni le chapitrage
        /// ne prenaient pour un titre.</summary>
        private static void WordHeadingsRead(Harness t, string dir)
        {
            var stylesXml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><w:styles " + W + ">"
                + "<w:style w:type=\"paragraph\" w:default=\"1\" w:styleId=\"Normal\"><w:name w:val=\"Normal\"/></w:style>"
                + "<w:style w:type=\"paragraph\" w:styleId=\"BodyText\"><w:name w:val=\"Body Text\"/><w:basedOn w:val=\"Normal\"/></w:style>"
                + "<w:style w:type=\"paragraph\" w:styleId=\"Heading1\"><w:name w:val=\"heading 1\"/><w:basedOn w:val=\"Normal\"/><w:pPr><w:keepNext/><w:outlineLvl w:val=\"0\"/></w:pPr><w:rPr><w:b/><w:sz w:val=\"32\"/></w:rPr></w:style>"
                + "<w:style w:type=\"paragraph\" w:styleId=\"Heading2\"><w:name w:val=\"heading 2\"/><w:basedOn w:val=\"Normal\"/><w:pPr><w:outlineLvl w:val=\"1\"/></w:pPr><w:rPr><w:b/><w:sz w:val=\"28\"/></w:rPr></w:style>"
                + "<w:style w:type=\"paragraph\" w:styleId=\"Heading3\"><w:name w:val=\"heading 3\"/><w:basedOn w:val=\"Normal\"/><w:pPr><w:outlineLvl w:val=\"2\"/></w:pPr><w:rPr><w:b/><w:sz w:val=\"24\"/></w:rPr></w:style>"
                // Un Word français : l'identifiant est traduit, le nom reste « heading 1 ».
                + "<w:style w:type=\"paragraph\" w:styleId=\"Titre1\"><w:name w:val=\"heading 1\"/><w:basedOn w:val=\"Normal\"/></w:style>"
                // Un style maison qui n'a que son niveau de plan.
                + "<w:style w:type=\"paragraph\" w:styleId=\"Inter\"><w:name w:val=\"Intertitre maison\"/><w:pPr><w:outlineLvl w:val=\"1\"/></w:pPr></w:style>"
                // Le niveau 9 de Word est « corps de texte » : pas un titre.
                + "<w:style w:type=\"paragraph\" w:styleId=\"Plat\"><w:name w:val=\"Paragraphe plat\"/><w:pPr><w:outlineLvl w:val=\"9\"/></w:pPr></w:style>"
                + "</w:styles>";
            Func<string, string, string> p = delegate(string style, string text)
            {
                return "<w:p><w:pPr><w:pStyle w:val=\"" + style + "\"/></w:pPr><w:r><w:t>" + text + "</w:t></w:r></w:p>";
            };
            var documentXml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><w:document " + W + "><w:body>"
                + p("Heading1", "Un") + p("BodyText", "Texte") + p("Heading2", "Deux") + p("Heading3", "Trois")
                + p("Titre1", "Un bis") + p("Inter", "Deux bis") + p("Plat", "Plat")
                + "</w:body></w:document>";
            var path = Path.Combine(dir, "pandoc.docx");
            Zip(path,
                "[Content_Types].xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"xml\" ContentType=\"application/xml\"/><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/></Types>",
                "_rels/.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/></Relationships>",
                "word/styles.xml", stylesXml,
                "word/document.xml", documentXml);

            var styles = StyleSheet.CreateDefault();
            var document = Docx.Import(path, styles);
            t.Equal(7, document.Paragraphs.Count, "docx de Pandoc : sept paragraphes");
            t.Equal("title1", document.Paragraphs[0].StyleId, "docx de Pandoc : « Heading1 » est notre Titre 1");
            t.Equal("title2", document.Paragraphs[2].StyleId, "docx de Pandoc : « Heading2 » est notre Titre 2");
            var third = styles.Find(document.Paragraphs[3].StyleId);
            t.Check(third.Id != "body" && third.Name == "Titre 3" && third.Bold, "docx de Pandoc : « Heading3 » arrive en style « Titre 3 », avec son gras (" + third.Name + ")");
            t.Equal("title1", document.Paragraphs[4].StyleId, "docx d'un Word français : « Titre1 » nommé « heading 1 » est notre Titre 1");
            t.Equal("title2", document.Paragraphs[5].StyleId, "docx : un style qui n'a que le niveau de plan 1 est notre Titre 2");
            var flat = styles.Find(document.Paragraphs[6].StyleId);
            t.Check(flat.Name == "Paragraphe plat", "docx : le niveau de plan 9 (corps de texte) ne fait pas un titre (" + flat.Name + ")");
            foreach (var style in styles.Styles)
                t.Check(!(style.Name ?? "").StartsWith("heading", StringComparison.OrdinalIgnoreCase), "docx de Pandoc : aucun style « heading » n'entre dans le projet (" + style.Name + ")");

            // LibreOffice attache à ses titres une numérotation de plan SANS MARQUE (numFmt
            // « none ») : ce n'est pas une liste. Nos titres OpenDocument repassés par lui
            // revenaient numérotés « 1. », « a. ».
            var numbered = Path.Combine(dir, "plan.docx");
            Zip(numbered,
                "[Content_Types].xml", DocxTypes, "_rels/.rels", DocxRels, "word/styles.xml", stylesXml,
                "word/numbering.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><w:numbering " + W + "><w:abstractNum w:abstractNumId=\"1\"><w:lvl w:ilvl=\"0\"><w:numFmt w:val=\"none\"/><w:lvlText w:val=\"\"/></w:lvl></w:abstractNum>"
                    + "<w:abstractNum w:abstractNumId=\"2\"><w:lvl w:ilvl=\"0\"><w:numFmt w:val=\"decimal\"/></w:lvl></w:abstractNum><w:num w:numId=\"1\"><w:abstractNumId w:val=\"1\"/></w:num><w:num w:numId=\"2\"><w:abstractNumId w:val=\"2\"/></w:num></w:numbering>",
                "word/document.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><w:document " + W + "><w:body>"
                    + "<w:p><w:pPr><w:pStyle w:val=\"Heading1\"/><w:numPr><w:ilvl w:val=\"0\"/><w:numId w:val=\"1\"/></w:numPr></w:pPr><w:r><w:t>Titre</w:t></w:r></w:p>"
                    + "<w:p><w:pPr><w:numPr><w:ilvl w:val=\"0\"/><w:numId w:val=\"2\"/></w:numPr></w:pPr><w:r><w:t>Un</w:t></w:r></w:p></w:body></w:document>");
            var plan = Docx.Import(numbered, StyleSheet.CreateDefault());
            t.Check(plan.Paragraphs[0].StyleId == "title1" && plan.Paragraphs[0].ListKind == null, "docx de LibreOffice : la numérotation de plan sans marque d'un titre n'en fait pas un article de liste");
            t.Check(plan.Paragraphs[1].ListKind == "number", "…une vraie liste numérotée reste une liste");
            t.Check(MarkdownExchange.Export(document).StartsWith("# Un\n\nTexte\n\n## Deux"), "…et l'export Markdown en fait des « # » et des « ## »");
        }

        // ------------------------------------------------------------ 3. OpenDocument, listes

        private static string Shape(TextDocument document)
        {
            var sb = new StringBuilder();
            foreach (var paragraph in document.Paragraphs)
                sb.Append(paragraph.ListKind == null ? "-" : paragraph.ListKind == "number" ? "n" : "b")
                  .Append(paragraph.ListKind == null ? 0 : paragraph.ListLevel).Append(':').Append(Flat(paragraph)).Append('|');
            return sb.ToString();
        }

        /// <summary>L'écrivain OpenDocument ignorait ListKind : puces et numéros sortaient en
        /// paragraphes nus. Le lecteur aplatissait text:list. De vraies listes dans les deux sens,
        /// imbriquées, puces et numéros mêlés.</summary>
        private static void OdtLists(Harness t, string dir)
        {
            var styles = StyleSheet.CreateDefault();
            var document = new TextDocument();
            document.Paragraphs.Add(P("Avant"));
            document.Paragraphs.Add(P("Pommes", "body", "bullet"));
            document.Paragraphs.Add(P("Reinettes", "body", "bullet", 1));
            document.Paragraphs.Add(P("Du Canada", "body", "bullet", 2));
            document.Paragraphs.Add(P("Goldens", "body", "bullet", 1));
            document.Paragraphs.Add(P("Poires", "body", "bullet"));
            document.Paragraphs.Add(P("Entre"));
            document.Paragraphs.Add(P("Éplucher", "body", "number"));
            document.Paragraphs.Add(P("Au couteau", "body", "bullet", 1));
            document.Paragraphs.Add(P("À l'économe", "body", "bullet", 1));
            document.Paragraphs.Add(P("Cuire", "body", "number"));
            document.Paragraphs.Add(P("Doucement", "body", "number", 1));
            document.Paragraphs.Add(P("Une puce après les numéros", "body", "bullet"));
            document.Paragraphs.Add(P("Tout au fond d'emblée", "body", "bullet", 2));
            document.Paragraphs.Add(P("Après"));
            var expected = Shape(document);
            var path = Path.Combine(dir, "listes.odt");
            Odt.Export(document, styles, path);
            var content = Entry(path, "content.xml");

            t.Check(content.Contains("<text:list ") && content.Contains("<text:list-item>"), "odt écrit : de vraies listes (text:list, text:list-item)");
            t.Check(content.Contains("<text:list-level-style-bullet") && content.Contains("<text:list-level-style-number"), "odt écrit : un style de liste à puces et un style numéroté");
            t.Equal(Count(content, "<text:list "), Count(content, "</text:list>"), "odt écrit : chaque liste ouverte est refermée");
            t.Equal(Count(content, "<text:list-item>"), Count(content, "</text:list-item>"), "odt écrit : chaque article ouvert est refermé");
            var xml = new System.Xml.XmlDocument();
            var wellFormed = true;
            try { xml.LoadXml(content); } catch (Exception) { wellFormed = false; }
            t.Check(wellFormed, "odt écrit : content.xml est du XML bien formé");
            var before = content.IndexOf("Avant", StringComparison.Ordinal);
            t.Check(before > 0 && before < content.IndexOf("<text:list ", StringComparison.Ordinal), "odt écrit : le paragraphe d'avant reste hors de la liste");

            var back = Odt.Import(path, styles);
            t.Equal(expected, Shape(back), "odt relu : nature et niveau de chaque article, paragraphes ordinaires compris");

            // Sans liste, rien ne change : ni style de liste, ni text:list.
            var plain = new TextDocument();
            plain.Paragraphs.Add(P("Seul"));
            var plainPath = Path.Combine(dir, "sans-liste.odt");
            Odt.Export(plain, styles, plainPath);
            t.Check(!Entry(plainPath, "content.xml").Contains("text:list"), "odt écrit sans liste : aucun style de liste, aucune liste");

            // Une liste à la façon de LibreOffice : le style nommé sur la seule liste racine,
            // un second paragraphe dans un article, un en-tête de liste.
            var foreign = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" xmlns:fo=\"urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0\" office:version=\"1.2\">"
                + "<office:automatic-styles>"
                + "<text:list-style style:name=\"L1\"><text:list-level-style-number text:level=\"1\" style:num-format=\"1\"/><text:list-level-style-bullet text:level=\"2\" text:bullet-char=\"•\"/></text:list-style>"
                + "<text:list-style style:name=\"L2\"><text:list-level-style-bullet text:level=\"1\" text:bullet-char=\"•\"/></text:list-style>"
                + "</office:automatic-styles><office:body><office:text>"
                + "<text:list text:style-name=\"L1\"><text:list-header><text:p>En-tête</text:p></text:list-header>"
                + "<text:list-item><text:p>Un</text:p><text:p>Suite de un</text:p><text:list><text:list-item><text:p>Un point un</text:p></text:list-item></text:list></text:list-item>"
                + "<text:list-item><text:p>Deux</text:p></text:list-item></text:list>"
                + "<text:list text:style-name=\"L2\"><text:list-item><text:p>Puce</text:p></text:list-item></text:list>"
                + "<text:list><text:list-item><text:p>Sans style</text:p></text:list-item></text:list>"
                + "</office:text></office:body></office:document-content>";
            var foreignPath = Path.Combine(dir, "libreoffice.odt");
            Zip(foreignPath, "mimetype", "application/vnd.oasis.opendocument.text", "content.xml", foreign);
            back = Odt.Import(foreignPath, StyleSheet.CreateDefault());
            t.Equal("-0:En-tête|n0:Un|-0:Suite de un|b1:Un point un|n0:Deux|b0:Puce|b0:Sans style|", Shape(back),
                "odt de LibreOffice : numéros et puces selon le style de la liste et le niveau ; l'en-tête et le second paragraphe d'un article restent des paragraphes");
        }

        // ------------------------------------------------------------ 5. Tableaux

        private const string DocxTypes = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"xml\" ContentType=\"application/xml\"/><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/></Types>";
        private const string DocxRels = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/></Relationships>";
        private const string OdtNs = "xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" xmlns:table=\"urn:oasis:names:tc:opendocument:xmlns:table:1.0\" xmlns:fo=\"urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0\" office:version=\"1.2\"";

        private static string Lines(TextDocument document)
        {
            var sb = new StringBuilder();
            foreach (var paragraph in document.Paragraphs) sb.Append(Flat(paragraph).Replace("\t", "→")).Append('|');
            return sb.ToString();
        }

        /// <summary>Le pivot n'a pas de tableau : un tableau doit au moins garder son texte, UNE
        /// LIGNE PAR RANGÉE, les cellules séparées par une tabulation. Word et OpenDocument
        /// rendaient un paragraphe par cellule (la rangée n'existait plus) ; le RTF collait tout
        /// le tableau ET le paragraphe suivant en un seul.</summary>
        private static void Tables(Harness t, string dir)
        {
            const string expected = "Avant|Marée→Heure|Haute au matin→06 h 12|Basse→dedans un deux→fin|Après|";

            // — Word : une cellule à deux paragraphes, du gras, un tableau dans une cellule.
            Func<string, string> wp = delegate(string text) { return "<w:p><w:r><w:t xml:space=\"preserve\">" + text + "</w:t></w:r></w:p>"; };
            Func<string, string> tc = delegate(string inner) { return "<w:tc>" + inner + "</w:tc>"; };
            var documentXml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><w:document " + W + "><w:body>" + wp("Avant")
                + "<w:tbl><w:tr>" + tc(wp("Marée")) + tc(wp("Heure")) + "</w:tr>"
                + "<w:tr>" + tc("<w:p><w:r><w:rPr><w:b/></w:rPr><w:t>Haute</w:t></w:r></w:p>" + wp("au matin")) + tc(wp("06 h 12")) + "</w:tr>"
                + "<w:tr>" + tc(wp("Basse")) + tc(wp("dedans") + "<w:tbl><w:tr>" + tc(wp("un")) + tc(wp("deux")) + "</w:tr></w:tbl>" + wp("")) + tc(wp("fin")) + "</w:tr></w:tbl>"
                + wp("Après") + "</w:body></w:document>";
            var docx = Path.Combine(dir, "tableau.docx");
            Zip(docx, "[Content_Types].xml", DocxTypes, "_rels/.rels", DocxRels, "word/document.xml", documentXml);
            var document = Docx.Import(docx, StyleSheet.CreateDefault());
            t.Equal(expected, Lines(document), "docx : un tableau rend une ligne par rangée, les cellules séparées par une tabulation");
            var bold = RunOf(document, "Haute");
            t.Check(bold != null && bold.Bold == true, "docx : la mise en forme d'une cellule est gardée");

            // — OpenDocument : la même chose, avec une rangée d'en-tête dans son groupe.
            Func<string, string> op = delegate(string text) { return "<text:p>" + text + "</text:p>"; };
            Func<string, string> oc = delegate(string inner) { return "<table:table-cell>" + inner + "</table:table-cell>"; };
            var content = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><office:document-content " + OdtNs + "><office:automatic-styles>"
                + "<style:style style:name=\"T1\" style:family=\"text\"><style:text-properties fo:font-weight=\"bold\"/></style:style></office:automatic-styles>"
                + "<office:body><office:text>" + op("Avant")
                + "<table:table><table:table-column/><table:table-header-rows><table:table-row>" + oc(op("Marée")) + oc(op("Heure")) + "</table:table-row></table:table-header-rows>"
                + "<table:table-row>" + oc("<text:p><text:span text:style-name=\"T1\">Haute</text:span></text:p>" + op("au matin")) + oc(op("06 h 12")) + "</table:table-row>"
                + "<table:table-row>" + oc(op("Basse")) + oc(op("dedans") + "<table:table><table:table-row>" + oc(op("un")) + oc(op("deux")) + "</table:table-row></table:table>") + oc(op("fin")) + "<table:covered-table-cell/></table:table-row></table:table>"
                + op("Après") + "</office:text></office:body></office:document-content>";
            var odt = Path.Combine(dir, "tableau.odt");
            Zip(odt, "mimetype", "application/vnd.oasis.opendocument.text", "content.xml", content);
            document = Odt.Import(odt, StyleSheet.CreateDefault());
            t.Equal(expected, Lines(document), "odt : un tableau rend une ligne par rangée, les cellules séparées par une tabulation");
            bold = RunOf(document, "Haute");
            t.Check(bold != null && bold.Bold == true, "odt : la mise en forme d'une cellule est gardée");

            // — RTF, à la façon de LibreOffice : \\cell clôt une cellule, \\row la rangée ; le
            //   paragraphe qui suit le tableau (\\pard sans \\intbl) est à lui.
            const string cellProps = "\\pard\\plain \\s0\\intbl\\ql ";
            var rtf = "{\\rtf1\\ansi\\ansicpg1252 {\\loch Avant}\n\\par \\trowd\\trql\\cellx4819\\cellx9638" + cellProps + "{\\loch Mar\\u233\\'e9e}\\cell" + cellProps + "{\\loch Heure}\\cell\\row\\pard "
                + "\\trowd\\cellx4819\\cellx9638" + cellProps + "{\\b Haute}\\par au matin\\cell" + cellProps + "{\\loch 06 h 12}\\cell\\row\\pard "
                + "\\trowd\\cellx3000\\cellx6000\\cellx9638" + cellProps + "Basse\\cell" + cellProps + "dedans un deux\\cell" + cellProps + "fin\\cell\\row\\pard "
                + "\\pard\\plain \\s0 {\\loch Apr\\'e8s}\n\\par }";
            using (var stream = new MemoryStream(Encoding.ASCII.GetBytes(rtf)))
                document = Rtf.ImportStream(stream, StyleSheet.CreateDefault(), null);
            t.Equal(expected, Lines(document), "rtf : un tableau rend une ligne par rangée, et le paragraphe qui suit reste à part");
            bold = RunOf(document, "Haute");
            t.Check(bold != null && bold.Bold == true, "rtf : la mise en forme d'une cellule est gardée");
        }

        // ------------------------------------------------------------ 6. OpenDocument, titres

        /// <summary>Le pendant OpenDocument des titres de Word : l'écrivain sortait les titres en
        /// paragraphes (text:p), que LibreOffice ne compte pas au plan ; le lecteur faisait des
        /// « Heading 1 » de LibreOffice un style neuf du même nom.</summary>
        private static void OdtHeadings(Harness t, string dir)
        {
            var styles = StyleSheet.CreateDefault();
            var document = new TextDocument();
            document.Paragraphs.Add(P("Chapitre premier", "title1"));
            document.Paragraphs.Add(P("Une scène", "title2"));
            document.Paragraphs.Add(P("Le texte."));
            var centered = P("Un titre à droite", "title2");
            centered.AlignOverride = "right";
            document.Paragraphs.Add(centered);
            var path = Path.Combine(dir, "titres.odt");
            Odt.Export(document, styles, path);
            var content = Entry(path, "content.xml");
            t.Check(content.Contains("<text:h text:style-name=\"US_title1\" text:outline-level=\"1\">Chapitre premier</text:h>"), "odt écrit : un Titre 1 est un text:h de niveau 1");
            t.Check(content.Contains("<text:h text:style-name=\"US_title2\" text:outline-level=\"2\">Une scène</text:h>"), "odt écrit : un Titre 2 est un text:h de niveau 2");
            t.Check(content.Contains("text:outline-level=\"2\">Un titre à droite</text:h>"), "odt écrit : un titre à l'alignement forcé reste un text:h");
            t.Check(content.Contains("<text:p text:style-name=\"US_body\">Le texte.</text:p>"), "odt écrit : le corps reste un text:p");
            var back = Odt.Import(path, StyleSheet.CreateDefault());
            t.Check(back.Paragraphs[0].StyleId == "title1" && back.Paragraphs[1].StyleId == "title2" && back.Paragraphs[2].StyleId == "body"
                && back.Paragraphs[3].StyleId == "title2" && back.Paragraphs[3].AlignOverride == "right", "odt relu : les titres retrouvent leur style");

            // Un .odt de LibreOffice : styles « Heading 1 », « Heading 2 », « Heading 3 », et un
            // text:h qui ne porte qu'un style quelconque et son niveau.
            var stylesXml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><office:document-styles " + OdtNs + "><office:styles>"
                + "<style:style style:name=\"Standard\" style:family=\"paragraph\"/>"
                + "<style:style style:name=\"Heading\" style:family=\"paragraph\"/>"
                + "<style:style style:name=\"Heading_20_1\" style:display-name=\"Heading 1\" style:family=\"paragraph\" style:parent-style-name=\"Heading\" style:default-outline-level=\"1\"><style:text-properties fo:font-weight=\"bold\"/></style:style>"
                + "<style:style style:name=\"Heading_20_2\" style:display-name=\"Heading 2\" style:family=\"paragraph\" style:parent-style-name=\"Heading\"/>"
                + "<style:style style:name=\"Heading_20_3\" style:display-name=\"Heading 3\" style:family=\"paragraph\" style:parent-style-name=\"Heading\"><style:text-properties fo:font-weight=\"bold\"/></style:style>"
                + "</office:styles></office:document-styles>";
            var foreign = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><office:document-content " + OdtNs + "><office:automatic-styles>"
                + "<style:style style:name=\"P1\" style:family=\"paragraph\" style:parent-style-name=\"Heading_20_2\"><style:paragraph-properties fo:text-align=\"center\"/></style:style>"
                + "</office:automatic-styles><office:body><office:text>"
                + "<text:h text:style-name=\"Heading_20_1\" text:outline-level=\"1\">Un</text:h><text:p text:style-name=\"Standard\">Texte</text:p>"
                + "<text:h text:style-name=\"P1\" text:outline-level=\"2\">Deux</text:h><text:h text:style-name=\"Heading_20_3\" text:outline-level=\"3\">Trois</text:h>"
                + "<text:h text:style-name=\"Standard\" text:outline-level=\"2\">Deux bis</text:h><text:p text:style-name=\"Heading_20_1\">Un bis</text:p>"
                + "</office:text></office:body></office:document-content>";
            var foreignPath = Path.Combine(dir, "libreoffice-titres.odt");
            Zip(foreignPath, "mimetype", "application/vnd.oasis.opendocument.text", "styles.xml", stylesXml, "content.xml", foreign);
            var sheet = StyleSheet.CreateDefault();
            back = Odt.Import(foreignPath, sheet);
            t.Equal("title1", back.Paragraphs[0].StyleId, "odt de LibreOffice : « Heading 1 » est notre Titre 1");
            t.Equal("body", back.Paragraphs[1].StyleId, "odt de LibreOffice : le texte reste du corps");
            t.Check(back.Paragraphs[2].StyleId == "title2" && back.Paragraphs[2].AlignOverride == "center", "odt de LibreOffice : « Heading 2 » sous un style automatique est notre Titre 2, centré");
            var third = sheet.Find(back.Paragraphs[3].StyleId);
            t.Check(third.Id != "body" && third.Name == "Titre 3" && third.Bold, "odt de LibreOffice : « Heading 3 » arrive en style « Titre 3 », avec son gras (" + third.Name + ")");
            t.Equal("title2", back.Paragraphs[4].StyleId, "odt : un text:h de niveau 2 au style quelconque est notre Titre 2");
            t.Equal("title1", back.Paragraphs[5].StyleId, "odt : un text:p au style « Heading 1 » est notre Titre 1");
            foreach (var style in sheet.Styles)
                t.Check(!(style.Name ?? "").StartsWith("Heading ", StringComparison.OrdinalIgnoreCase), "odt de LibreOffice : aucun style « Heading n » n'entre dans le projet (" + style.Name + ")");
        }

        // ------------------------------------------------------------ 7. RTF, titres et listes

        private static TextDocument ReadRtf(string rtf, StyleSheet styles)
        {
            using (var stream = new MemoryStream(Encoding.ASCII.GetBytes(rtf)))
                return Rtf.ImportStream(stream, styles, null);
        }

        /// <summary>Le lecteur RTF sautait la feuille de styles et rendait tout en corps : ni
        /// titres (style « heading n », \outlinelevel), ni listes (la marque de {\listtext} et
        /// \ilvl), ni citation.</summary>
        private static void RtfHeadingsAndLists(Harness t)
        {
            const string head = "{\\rtf1\\ansi\\ansicpg1252\\uc1 {\\fonttbl{\\f0 Times;}}"
                + "{\\stylesheet{\\s0\\snext0\\f0\\fs24 Normal;}{\\s1\\snext21\\ilvl0\\outlinelevel0\\fs36\\b Heading 1;}{\\s2\\snext21\\outlinelevel1\\fs28\\b heading 2;}"
                + "{\\*\\cs15\\snext15\\ul Hyperlink;}{\\s21\\snext21\\sa142 Body Text;}{\\s25\\snext25\\li567 Block Quotation;}{\\s30\\outlinelevel2\\b Intertitre;}}\n";
            var rtf = head
                + "\\pard\\plain \\s1\\ilvl0\\outlinelevel0\\fs36\\b{\\listtext\\pard\\plain \\tab}\\ls1 \\fi0\\li0{\\loch Le phare}\n\\par "
                + "\\pard\\plain \\s21\\sa142{\\loch Un texte avec du }{\\b gras}.\n\\par "
                + "\\pard\\plain \\s2\\outlinelevel1\\fs28\\b{\\loch Emporter}\n\\par "
                + "\\pard\\plain \\s21{\\listtext\\pard\\plain  \\u8226\\'95\\tab}\\ilvl0\\ls2 \\fi-340\\li680{\\loch Une lampe}\n\\par "
                + "\\pard\\plain \\s21{\\listtext\\pard\\plain  \\u9702\\'3f\\tab}\\ilvl1\\ls2 \\fi-340\\li1020{\\loch et ses piles}\n\\par "
                + "\\pard\\plain \\s21{\\listtext\\pard\\plain  1.\\tab}\\ilvl0\\ls3 \\fi-340\\li680{\\loch Monter}\n\\par "
                + "\\pard\\plain \\s21{\\listtext\\pard\\plain  b)\\tab}\\ilvl1\\ls3 {\\loch Allumer}\n\\par "
                + "\\pard\\plain \\s25\\li567{\\loch Qui garde la lumi\\'e8re}\n\\par "
                + "\\pard\\plain \\s30\\b{\\loch Un intertitre}\n\\par "
                + "\\pard\\plain \\outlinelevel1{\\loch Un niveau de plan seul}\n\\par "
                + "\\pard\\plain \\s21{\\loch La fin.}\n\\par }";
            var styles = StyleSheet.CreateDefault();
            var document = ReadRtf(rtf, styles);
            t.Equal("Le phare|Un texte avec du gras.|Emporter|Une lampe|et ses piles|Monter|Allumer|Qui garde la lumière|Un intertitre|Un niveau de plan seul|La fin.|", Lines(document),
                "rtf : le texte, sans la feuille de styles ni les marques de liste");
            t.Equal("title1", document.Paragraphs[0].StyleId, "rtf : un paragraphe au style « Heading 1 » est notre Titre 1");
            t.Check(document.Paragraphs[0].ListKind == null, "rtf : la numérotation de plan vide d'un titre n'en fait pas une liste");
            t.Check(document.Paragraphs[0].Runs.Count == 1 && document.Paragraphs[0].Runs[0].Bold != true, "rtf : le gras du style de titre n'est pas reporté sur le texte");
            t.Check(document.Paragraphs[1].StyleId == "body" && RunOf(document, "gras").Bold == true, "rtf : le corps reste du corps, son gras gardé");
            t.Equal("title2", document.Paragraphs[2].StyleId, "rtf : « heading 2 » est notre Titre 2");
            t.Check(document.Paragraphs[3].ListKind == "bullet" && document.Paragraphs[3].ListLevel == 0, "rtf : une marque « • » fait une puce");
            t.Check(document.Paragraphs[4].ListKind == "bullet" && document.Paragraphs[4].ListLevel == 1, "rtf : \\ilvl1 fait une puce de second niveau");
            t.Check(document.Paragraphs[5].ListKind == "number" && document.Paragraphs[5].ListLevel == 0, "rtf : une marque « 1. » fait un numéro");
            t.Check(document.Paragraphs[6].ListKind == "number" && document.Paragraphs[6].ListLevel == 1, "rtf : une marque « b) » fait un numéro de second niveau");
            t.Equal("quote", document.Paragraphs[7].StyleId, "rtf : « Block Quotation » est notre Citation");
            var third = styles.Find(document.Paragraphs[8].StyleId);
            t.Check(third.Id != "body" && third.Name == "Titre 3", "rtf : un style au niveau de plan 2 arrive en « Titre 3 » (" + third.Name + ")");
            t.Equal("title2", document.Paragraphs[9].StyleId, "rtf : \\outlinelevel1 posé sur le paragraphe seul fait un Titre 2");
            t.Check(document.Paragraphs[10].StyleId == "body" && document.Paragraphs[10].ListKind == null, "rtf : le paragraphe suivant redevient du corps, hors liste");
        }

        // ------------------------------------------------------------ 8. Citation

        /// <summary>La citation a un style natif partout (« Quote » dans Word, « Quotations » dans
        /// LibreOffice, « Block Quotation » quand LibreOffice écrit du Word) : il entrait en
        /// style neuf, et notre « Citation » sortait sous un nom que personne ne reconnaissait.</summary>
        private static void Quotes(Harness t, string dir)
        {
            Func<string, string, string> ws = delegate(string id, string name)
            {
                return "<w:style w:type=\"paragraph\" w:styleId=\"" + id + "\"><w:name w:val=\"" + name + "\"/><w:pPr><w:ind w:left=\"567\"/></w:pPr></w:style>";
            };
            Func<string, string, string> wp = delegate(string style, string text)
            {
                return "<w:p><w:pPr><w:pStyle w:val=\"" + style + "\"/></w:pPr><w:r><w:t>" + text + "</w:t></w:r></w:p>";
            };
            var docx = Path.Combine(dir, "citations.docx");
            Zip(docx, "[Content_Types].xml", DocxTypes, "_rels/.rels", DocxRels,
                "word/styles.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><w:styles " + W + ">" + ws("BlockQuotation", "Block Quotation") + ws("Quote", "Quote") + ws("BlockText", "Block Text") + ws("Citation", "Quote") + ws("Autre", "Quotidien") + "</w:styles>",
                "word/document.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><w:document " + W + "><w:body>" + wp("BlockQuotation", "a") + wp("Quote", "b") + wp("BlockText", "c") + wp("Citation", "d") + wp("Autre", "e") + "</w:body></w:document>");
            var styles = StyleSheet.CreateDefault();
            var before = styles.Styles.Count;
            var document = Docx.Import(docx, styles);
            t.Check(document.Paragraphs[0].StyleId == "quote" && document.Paragraphs[1].StyleId == "quote" && document.Paragraphs[2].StyleId == "quote" && document.Paragraphs[3].StyleId == "quote",
                "docx : « Block Quotation », « Quote » et « Block Text » sont notre Citation");
            t.Check(styles.Styles.Count == before + 1 && styles.Find(document.Paragraphs[4].StyleId).Name == "Quotidien", "docx : un style qui n'est pas une citation reste un style à lui");

            var odt = Path.Combine(dir, "citations.odt");
            Zip(odt, "mimetype", "application/vnd.oasis.opendocument.text",
                "styles.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><office:document-styles " + OdtNs + "><office:styles><style:style style:name=\"Quotations\" style:family=\"paragraph\"/><style:style style:name=\"Quote\" style:family=\"paragraph\"/></office:styles></office:document-styles>",
                "content.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><office:document-content " + OdtNs + "><office:body><office:text><text:p text:style-name=\"Quotations\">a</text:p><text:p text:style-name=\"Quote\">b</text:p></office:text></office:body></office:document-content>");
            styles = StyleSheet.CreateDefault();
            document = Odt.Import(odt, styles);
            t.Check(document.Paragraphs[0].StyleId == "quote" && document.Paragraphs[1].StyleId == "quote" && styles.Styles.Count == before, "odt : « Quotations » et « Quote » sont notre Citation, sans style neuf");

            // À l'écriture : le nom que Word et LibreOffice tiennent pour la citation.
            var written = new TextDocument();
            written.Paragraphs.Add(P("Avant"));
            written.Paragraphs.Add(P("Qui garde la lumière garde la côte.", "quote"));
            styles = StyleSheet.CreateDefault();
            var outDocx = Path.Combine(dir, "citation-ecrite.docx");
            Docx.Export(written, styles, outDocx);
            t.Check(StyleOf(Entry(outDocx, "word/styles.xml"), "quote").Contains("<w:name w:val=\"Quote\"/>"), "docx écrit : notre Citation porte le nom natif « Quote »");
            t.Equal("quote", Docx.Import(outDocx, StyleSheet.CreateDefault()).Paragraphs[1].StyleId, "docx relu : la citation revient en Citation");
            var outOdt = Path.Combine(dir, "citation-ecrite.odt");
            Odt.Export(written, styles, outOdt);
            t.Check(Entry(outOdt, "styles.xml").Contains("style:name=\"Quotations\"") && Entry(outOdt, "content.xml").Contains("<text:p text:style-name=\"Quotations\">Qui garde"), "odt écrit : notre Citation est le style « Quotations » de LibreOffice");
            t.Equal("quote", Odt.Import(outOdt, StyleSheet.CreateDefault()).Paragraphs[1].StyleId, "odt relu : la citation revient en Citation");
        }

        private static int Count(string text, string fragment)
        {
            var count = 0;
            for (var at = text.IndexOf(fragment, StringComparison.Ordinal); at >= 0; at = text.IndexOf(fragment, at + fragment.Length, StringComparison.Ordinal)) count++;
            return count;
        }

        // ------------------------------------------------------------ 4. Markdown, barré

        private static TextRun RunOf(TextDocument document, string text)
        {
            foreach (var paragraph in document.Paragraphs)
                foreach (var run in paragraph.Runs)
                    if (run.Text == text) return run;
            return null;
        }

        /// <summary>« ~~barré~~ » doit devenir TextRun.Strike à la lecture et le redevenir à
        /// l'écriture, seul ou mêlé au gras et à l'italique, et traverser Word et OpenDocument.</summary>
        private static void MarkdownStrike(Harness t, string dir)
        {
            var document = MarkdownExchange.Import("Du ~~barré~~ simple, du **~~gras barré~~**, du *~~penché barré~~* et du ~~barré **gras** dedans~~.\n\n- ~~article barré~~\n\n# Un ~~titre~~ barré");
            var simple = RunOf(document, "barré");
            t.Check(simple != null && simple.Strike == true && simple.Bold != true, "markdown lu : ~~barré~~ est un run barré");
            var bold = RunOf(document, "gras barré");
            t.Check(bold != null && bold.Strike == true && bold.Bold == true, "markdown lu : **~~gras barré~~** est barré et gras");
            var italic = RunOf(document, "penché barré");
            t.Check(italic != null && italic.Strike == true && italic.Italic == true, "markdown lu : *~~penché barré~~* est barré et italique");
            var inner = RunOf(document, "gras");
            t.Check(inner != null && inner.Strike == true && inner.Bold == true, "markdown lu : le gras dans un passage barré reste barré");
            var item = RunOf(document, "article barré");
            t.Check(item != null && item.Strike == true, "markdown lu : barré dans un article de liste");
            var title = RunOf(document, "titre");
            t.Check(title != null && title.Strike == true, "markdown lu : barré dans un titre");
            foreach (var paragraph in document.Paragraphs)
                t.Check(!Flat(paragraph).Contains("~"), "markdown lu : aucun tilde ne reste dans le texte (" + Flat(paragraph) + ")");

            var written = MarkdownExchange.Export(document);
            t.Check(written.Contains("Du ~~barré~~ simple") && written.Contains("**~~gras barré~~**") && written.Contains("- ~~article barré~~"), "markdown écrit : le barré repart en ~~ ~~ (" + written.Split('\n')[0] + ")");
            var again = MarkdownExchange.Import(written);
            t.Check(RunOf(again, "barré") != null && RunOf(again, "barré").Strike == true && RunOf(again, "gras").Strike == true && RunOf(again, "gras").Bold == true, "markdown : l'aller-retour garde le barré");

            // Deux runs barrés qui se suivent et ne diffèrent que par ce que Markdown ne porte
            // pas (ici la couleur) : « ~~bar~~~~ré~~ », que les autres lecteurs de Markdown
            // montrent en tildes bruts. Un seul passage barré doit sortir.
            var joined = new TextDocument();
            var two = new TextParagraph();
            two.Runs.Add(new TextRun { Text = "bar", Strike = true });
            two.Runs.Add(new TextRun { Text = "ré", Strike = true, Color = "#AA0000" });
            two.Runs.Add(new TextRun { Text = " net " });
            two.Runs.Add(new TextRun { Text = "gr", Bold = true });
            two.Runs.Add(new TextRun { Text = "as", Bold = true, NoProof = true });
            joined.Paragraphs.Add(two);
            var joinedText = MarkdownExchange.Export(joined);
            t.Equal("~~barré~~ net **gras**", joinedText.Trim(), "markdown écrit : des runs voisins aux mêmes marques sortent d'un seul tenant");
            t.Check(two.Runs.Count == 5 && two.Runs[0].Text == "bar" && two.Runs[1].Color == "#AA0000", "…sans toucher au document");
            var joinedBack = MarkdownExchange.Import(joinedText);
            t.Check(RunOf(joinedBack, "barré") != null && RunOf(joinedBack, "barré").Strike == true && RunOf(joinedBack, " net ").Strike != true, "…et se relisent barrés");

            // À travers Word et OpenDocument.
            var styles = StyleSheet.CreateDefault();
            var docx = Path.Combine(dir, "barre.docx");
            Docx.Export(document, styles, docx);
            var viaWord = MarkdownExchange.Export(Docx.Import(docx, styles));
            t.Check(viaWord.Contains("Du ~~barré~~ simple"), "markdown → docx → markdown : le barré traverse Word");
            var odt = Path.Combine(dir, "barre.odt");
            Odt.Export(document, styles, odt);
            var viaOdt = MarkdownExchange.Export(Odt.Import(odt, styles));
            t.Check(viaOdt.Contains("Du ~~barré~~ simple"), "markdown → odt → markdown : le barré traverse OpenDocument");
        }
    }
}
