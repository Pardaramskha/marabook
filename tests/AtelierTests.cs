using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Marabook.Exchange;
using Marabook.Print;

namespace Marabook.Tests
{
    /// <summary>C90 — 2.0.0, lot 29 (21/11) : la lecture des PDF modernes (flux
    /// d'objets) par PdfLite. 24/12 (la Toolbox) : le paquet PDFium, le contrôle
    /// d'impression et le plan de recomposition de Chop-Chop sont partis avec
    /// les outils PDF dans le DLC « Toolbox », et leurs tests avec eux
    /// (marabook-dlc-toolbox, tests/PdfPackageTests.cs) — ne reste ici que ce
    /// qui regarde le lecteur de PDF du cœur.</summary>
    public static class AtelierTests
    {
        public static void Run(Harness t)
        {
            t.Suite("C90 — lot 29 : les PDF modernes (flux d'objets) lus par le cœur");
            ObjectStreams(t);
        }

        private sealed class Pdf
        {
            private readonly MemoryStream _out = new MemoryStream();
            private readonly Encoding _latin = Encoding.GetEncoding(28591);
            public Pdf(string version) { Write("%PDF-" + version + "\n"); }
            public void Write(string text) { var bytes = _latin.GetBytes(text); _out.Write(bytes, 0, bytes.Length); }
            public void Object(int number, string body) { Write(number + " 0 obj\n" + body + "\nendobj\n"); }
            public void Stream(int number, string dict, byte[] data)
            {
                Write(number + " 0 obj\n<< " + dict + " /Length " + data.Length + " >>\nstream\n");
                _out.Write(data, 0, data.Length);
                Write("\nendstream\nendobj\n");
            }
            public byte[] End(string trailer) { Write("trailer\n<< " + trailer + " >>\n%%EOF\n"); return _out.ToArray(); }
        }

        private static byte[] Zlib(string text)
        {
            using (var buffer = new MemoryStream())
            {
                buffer.WriteByte(0x78);
                buffer.WriteByte(0x9C);
                using (var deflate = new DeflateStream(buffer, CompressionMode.Compress, true))
                {
                    var bytes = Encoding.GetEncoding(28591).GetBytes(text);
                    deflate.Write(bytes, 0, bytes.Length);
                }
                return buffer.ToArray();
            }
        }

        private static string Pt(double mm) { return (mm * 72 / 25.4).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture); }

        /// <summary>Une page : son format (mm), sa coupe et son fond perdu en retrait (mm ; négatif = non déclaré), ses polices.</summary>
        private static string PageBody(double width, double height, double trimInset, double bleedInset, string fonts)
        {
            var sb = new StringBuilder("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 " + Pt(width) + " " + Pt(height) + "]");
            if (trimInset >= 0) sb.Append(" /TrimBox [" + Pt(trimInset) + " " + Pt(trimInset) + " " + Pt(width - trimInset) + " " + Pt(height - trimInset) + "]");
            if (bleedInset >= 0) sb.Append(" /BleedBox [" + Pt(bleedInset) + " " + Pt(bleedInset) + " " + Pt(width - bleedInset) + " " + Pt(height - bleedInset) + "]");
            sb.Append(" /Resources << /Font << " + fonts + " >> >> >>");
            return sb.ToString();
        }

        /// <summary>Un PDF d'imprimeur : pages A5 + 5 mm de fond perdu tout autour (coupe à 5 mm, fond perdu à « bleedInset »).</summary>
        private static byte[] PressPdf(int pages, double bleedInset, bool embedded)
        {
            var pdf = new Pdf("1.4");
            pdf.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
            var kids = new StringBuilder();
            for (var i = 0; i < pages; i++) kids.Append(10 + i).Append(" 0 R ");
            pdf.Object(2, "<< /Type /Pages /Count " + pages + " /Kids [" + kids + "] >>");
            pdf.Object(3, "<< /Type /Font /Subtype /TrueType /BaseFont /ABCDEF+Garamond /FontDescriptor 4 0 R >>");
            pdf.Object(4, embedded ? "<< /Type /FontDescriptor /FontName /ABCDEF+Garamond /FontFile2 5 0 R >>" : "<< /Type /FontDescriptor /FontName /ABCDEF+Garamond >>");
            pdf.Stream(5, "", new byte[] { 0, 1, 0, 0 });
            for (var i = 0; i < pages; i++) pdf.Object(10 + i, PageBody(158, 220, 5, bleedInset, "/F1 3 0 R"));
            return pdf.End("/Root 1 0 R /Size 40");
        }

        // ------------------------------------------------------------ les flux d'objets (PDF 1.5)

        private static void ObjectStreams(Harness t)
        {
            // Le catalogue, l'arbre des pages et la page elle-même sont rangés dans un flux d'objets compressé.
            var objects = new[]
            {
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 419.528 595.276] /TrimBox [0 0 419.528 595.276] /Resources << /Font << /F1 6 0 R >> >> >>"
            };
            var table = new StringBuilder();
            var body = new StringBuilder();
            for (var i = 0; i < objects.Length; i++) { table.Append(i + 1).Append(' ').Append(body.Length).Append(' '); body.Append(objects[i]).Append('\n'); }
            var pdf = new Pdf("1.6");
            pdf.Stream(7, "/Type /ObjStm /N 3 /First " + table.Length + " /Filter /FlateDecode", Zlib(table.ToString() + body));
            pdf.Object(6, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
            var bytes = pdf.End("/Root 1 0 R /Size 8");

            var lite = PdfLite.Read(bytes);
            t.Check(lite != null && lite.HasObjectStreams && lite.ObjectStreamsRead && lite.Objects.ContainsKey(1) && lite.Objects.ContainsKey(3), "les objets rangés dans un flux compressé (PDF 1.5 et après) se lisent comme les autres");
            var catalog = lite.Dict(lite.Trailer["Root"]);
            t.Check(catalog != null && lite.Name(catalog, "Type") == "Catalog" && lite.Dict(catalog["Pages"]) != null, "…le catalogue et l'arbre des pages s'y retrouvent");

            // Un flux abîmé : le reste du fichier se lit, et le lecteur dit qu'il n'a pas tout ouvert.
            var broken = new Pdf("1.6");
            broken.Stream(7, "/Type /ObjStm /N 3 /First 20 /Filter /FlateDecode", new byte[] { 0x78, 0x9C, 1, 2, 3, 4, 5, 6, 7, 8 });
            broken.Object(6, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
            var hurt = PdfLite.Read(broken.End("/Root 1 0 R /Size 8"));
            t.Check(hurt != null && hurt.HasObjectStreams && !hurt.ObjectStreamsRead && hurt.Objects.ContainsKey(6), "un flux d'objets illisible ne casse pas la lecture : le lecteur dit qu'il n'a pas tout ouvert");
            // Les PDF d'avant (sans flux d'objets) ne changent pas.
            var old = PdfLite.Read(PressPdf(2, 2, true));
            t.Check(old != null && !old.HasObjectStreams && !old.ObjectStreamsRead && old.Objects.Count >= 6, "un PDF 1.4 sans flux d'objets se lit comme avant");
        }
    }
}
