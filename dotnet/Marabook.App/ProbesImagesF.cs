using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using Marabook.Exchange;
using Marabook.Model;
using SkiaSharp;

namespace Marabook.App
{
    /// <summary>La sonde du LOT F DES IMAGES (2.0.0, 07/12/2026) : les exports,
    /// joués par le vrai gestionnaire d'export avec le vrai décodeur. Un écrit
    /// porte une image simple légendée, un cadre rogné-tourné-décoré et une
    /// image habillée ; il part en Word, EPUB, OpenDocument et Markdown, puis
    /// revient de Word. Avec MARABOOK_PROBE_SHOTS, les fichiers produits sont
    /// gardés dans « lot-f » pour être ouverts à la main.
    /// Jouée avec MARABOOK_PROBE_ONLY=images, à la suite des autres lots.</summary>
    public static partial class Probes
    {
        /// <summary>Une photo d'essai : moitié gauche chaude, moitié droite froide, un disque blanc au milieu.</summary>
        private static byte[] TwoTonePng(int width, int height)
        {
            using (var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque))
            using (var canvas = new SKCanvas(bitmap))
            {
                canvas.Clear(new SKColor(200, 60, 30));
                using (var paint = new SKPaint { Color = new SKColor(30, 80, 200) })
                    canvas.DrawRect(width / 2f, 0, width / 2f, height, paint);
                using (var paint = new SKPaint { Color = SKColors.White, IsAntialias = true })
                    canvas.DrawCircle(width * 0.5f, height * 0.5f, Math.Min(width, height) * 0.2f, paint);
                using (var image = SKImage.FromBitmap(bitmap))
                using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
                    return data.ToArray();
            }
        }

        private static byte[] ZipBytes(string path, string name)
        {
            using (var zip = ZipFile.OpenRead(path))
            {
                var entry = zip.GetEntry(name);
                if (entry == null) return null;
                using (var stream = entry.Open())
                using (var buffer = new MemoryStream())
                {
                    stream.CopyTo(buffer);
                    return buffer.ToArray();
                }
            }
        }

        private static async Task ProbeImagesExports(MainWindow shell)
        {
            var project = shell.Project;
            Console.WriteLine("-- images, lot F : les exports — Word aller et retour, EPUB en figures, OpenDocument, Markdown (2.0.0, 07/12)");
            BinderItem text = null;
            var folder = Path.Combine(Path.GetTempPath(), "marabook-sonde-images-f-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var writings = project.Category(Project.KeyWritings);
                text = new BinderItem { Kind = ItemKind.Text, Title = "Carnet de phares (sonde)", Document = new TextDocument() };
                var id = project.AddImage(TwoTonePng(1200, 600), ".png");
                var column = project.Page.ContentWidthPx;
                var filler = "Le phare tient la pointe depuis deux siècles, et les gardiens s'y sont relayés sans que la lampe s'éteigne une seule nuit ; on dit que le dernier d'entre eux comptait les navires comme d'autres comptent les jours.";

                var intro = new TextParagraph();
                intro.Runs.Add(new TextRun { Text = filler });
                text.Document.Paragraphs.Add(intro);
                // 1. Une image simple, légendée et créditée.
                var simple = new TextParagraph();
                simple.Runs.Add(new TextRun { ImageId = id, Image = new ImageLayout { Width = 300, Height = 150, Alt = "Le phare, de jour", Caption = "Le phare de la pointe", Credit = "Photo A. Martin", Numbered = true } });
                text.Document.Paragraphs.Add(simple);
                var middle = new TextParagraph();
                middle.Runs.Add(new TextRun { Text = filler });
                text.Document.Paragraphs.Add(middle);
                // 2. Un cadre carré : rogné sur la moitié gauche, tourné, bordé, arrondi, ombré, en gris.
                var framedLayout = new ImageLayout
                {
                    Width = 180, Height = 180, Framed = true, PanX = 0, Rotation = 12, BorderWidth = 3, BorderColor = "#224466", Corner = 16,
                    Shadow = 0.6, Gray = true, Contrast = 25, Alt = "Le phare, détail", Caption = "Détail de la lanterne", Numbered = true
                };
                var framed = new TextParagraph();
                framed.Runs.Add(new TextRun { ImageId = id, Image = framedLayout });
                text.Document.Paragraphs.Add(framed);
                // 3. Une image habillée, à gauche du texte.
                var wrapped = new TextParagraph();
                wrapped.Runs.Add(new TextRun { ImageId = id, Image = new ImageLayout { Width = 160, Height = 80, X = 0, Wrap = ImageLayout.WrapAround } });
                wrapped.Runs.Add(new TextRun { Text = filler + " " + filler });
                text.Document.Paragraphs.Add(wrapped);
                writings.Children.Add(text);
                project.RelinkParents();
                shell.Binder.Rebuild();
                await Settle();
                var ids = new[] { text.Id };

                // ---- Word : le cadre part en réglages, et revient.
                var docx = Path.Combine(folder, "carnet.docx");
                shell.ExportForProbe(HousePreset(ExportPresets.WordA4), ids, docx);
                var xml = ZipText(docx, "word/document.xml");
                Check(xml.Contains("<a:srcRect l=\"0\" t=\"0\" r=\"50000\" b=\"0\"/>") && xml.Contains("<a:xfrm rot=\"720000\">"),
                    "F3 — Word : le cadre rogné sur la moitié gauche part en a:srcRect (50 % cachés à droite), tourné de 12°");
                Check(xml.Contains("prst=\"roundRect\"") && xml.Contains("<a:srgbClr val=\"224466\"/>") && xml.Contains("<a:outerShdw ") && xml.Contains("<a:grayscl/>") && xml.Contains("contrast=\""),
                    "…avec son décor (coins, bordure, ombre) et ses retouches (gris, contraste)");
                Check(xml.Contains("Figure 1 — Le phare de la pointe") && xml.Contains(">Photo A. Martin<") && xml.Contains("Figure 2 — Détail de la lanterne")
                    && ZipText(docx, "word/styles.xml").Contains("w:styleId=\"caption\""),
                    "…les légendes numérotées et le crédit en paragraphes « Légendes d'image »");
                var media = ZipBytes(docx, "word/media/image1.png");
                int mediaWidth, mediaHeight;
                Check(media != null && Platform.Images.TryGetSize(media, out mediaWidth, out mediaHeight) && mediaWidth == 1200,
                    "…et l'image d'ORIGINE, entière (1 200 px) : Word peut reprendre le rognage");
                var sink = Project.CreateNew(); // les retours se font dans un projet à part : le projet sondé ne garde rien
                var back = Docx.Import(docx, sink.Styles, sink);
                ImageLayout readFramed = null, readSimple = null;
                foreach (var paragraph in back.Paragraphs)
                    foreach (var run in paragraph.Runs)
                    {
                        if (run.ImageId == null || run.Image == null) continue;
                        if (run.Image.Framed && run.Image.Rotation > 1) readFramed = run.Image;
                        else if (run.Image.Caption == "Le phare de la pointe") readSimple = run.Image;
                    }
                Check(readFramed != null && readFramed.Fit == ImageLayout.FitFill && Math.Abs(readFramed.PanX) < 0.01 && Math.Abs(readFramed.Rotation - 12) < 0.01
                    && Math.Abs(readFramed.BorderWidth - 3) < 0.01 && readFramed.BorderColor == "#224466" && Math.Abs(readFramed.Corner - 16) < 0.05
                    && Math.Abs(readFramed.Shadow - 0.6) < 0.01 && readFramed.Gray && Math.Abs(readFramed.Contrast - 25) < 0.2
                    && readFramed.Caption == "Détail de la lanterne" && readFramed.Numbered && readFramed.Alt == "Le phare, détail",
                    "F3, le retour — réimporté, le cadre retrouve rognage, rotation, décor, retouches, légende et texte alternatif");
                Check(readSimple != null && !readSimple.Framed && readSimple.Numbered && readSimple.Credit == "Photo A. Martin" && Math.Abs(readSimple.Width - 300) < 0.5,
                    "…et l'image simple revient simple, légendée et créditée");
                Check(back.Paragraphs.Count == text.Document.Paragraphs.Count, "…les paragraphes de légende ont quitté le texte");

                // ---- EPUB : des figures.
                var epub = Path.Combine(folder, "carnet.epub");
                shell.ExportForProbe(HousePreset(ExportPresets.Epub), ids, epub);
                string chapter = null;
                var rendered = new List<string>();
                using (var zip = ZipFile.OpenRead(epub))
                    foreach (var entry in zip.Entries)
                    {
                        if (entry.FullName.Contains("images/fig")) rendered.Add(entry.FullName);
                        if (!entry.FullName.EndsWith(".xhtml")) continue;
                        using (var reader = new StreamReader(entry.Open(), System.Text.Encoding.UTF8))
                        {
                            var content = reader.ReadToEnd();
                            if (content.Contains("Le phare tient la pointe")) chapter = content;
                        }
                    }
                var percent = (int)Math.Round(300 / column * 100);
                Check(chapter != null && chapter.Contains("<figure class=\"fig\" style=\"width: " + percent + "%;\"><img src=\"images/img1.png\" alt=\"Le phare, de jour\"/><figcaption>Figure 1 — Le phare de la pointe<span class=\"credit\">Photo A. Martin</span></figcaption></figure>"),
                    "F1 — EPUB : l'image simple en figure, à sa taille relative (" + percent + " %), avec légende et crédit");
                Check(chapter != null && chapter.Contains("<figure class=\"fig fig-left\"") && chapter.IndexOf("<figure class=\"fig fig-left\"", StringComparison.Ordinal) < chapter.LastIndexOf("<p class=\"s-body\">Le phare tient", StringComparison.Ordinal),
                    "…l'image habillée flotte à gauche, juste avant son paragraphe");
                Check(rendered.Count == 1 && chapter != null && chapter.Contains("<img src=\"images/fig1.png\" alt=\"Le phare, détail\"/><figcaption>Figure 2 — Détail de la lanterne</figcaption>"),
                    "…le cadre part RENDU (une image de plus dans l'EPUB), sous sa légende numérotée");
                if (rendered.Count == 1)
                {
                    var png = ZipBytes(epub, rendered[0]);
                    int width, height;
                    byte[] alpha;
                    var rgb = Platform.Images.ToRgb24Alpha(png, 0, out width, out height, out alpha);
                    // Un carré de 180 px tourné de 12° : emprise de 180 × (cos 12° + sin 12°) ≈ 213,5 px, rendue à 300 ppp (× 3,125).
                    var expected = (int)Math.Ceiling(180 * (Math.Cos(12 * Math.PI / 180) + Math.Sin(12 * Math.PI / 180)) * ImageExport.MaxScale - 0.001);
                    Check(rgb != null && width == expected && height == expected, "le PNG rendu se relit : " + width + " × " + height + " px (l'emprise du cadre tourné, à 300 ppp)");
                    var center = (height / 2) * width + width / 4;
                    var isGray = rgb != null && Math.Abs(rgb[center * 3] - rgb[center * 3 + 1]) <= 1 && Math.Abs(rgb[center * 3 + 1] - rgb[center * 3 + 2]) <= 1;
                    Check(rgb != null && alpha != null && alpha[0] == 0 && alpha[center] == 255 && isGray,
                        "…coin transparent (cadre tourné, coins arrondis), cœur opaque et en niveaux de gris");
                    var shots = Environment.GetEnvironmentVariable("MARABOOK_PROBE_SHOTS");
                    if (!string.IsNullOrEmpty(shots)) File.WriteAllBytes(Path.Combine(shots, "images-f-cadre-rendu.png"), png);
                }

                // ---- OpenDocument.
                var odtPreset = HousePreset(ExportPresets.WordA4);
                odtPreset.Format = ExportFormats.Odt;
                var odt = Path.Combine(folder, "carnet.odt");
                shell.ExportForProbe(odtPreset, ids, odt);
                var odtContent = ZipText(odt, "content.xml");
                Check(Occurrences(odtContent, "<draw:frame ") == 3 && ZipBytes(odt, "Pictures/image1.png") != null && ZipBytes(odt, "Pictures/image2.png") != null && ZipBytes(odt, "Pictures/image3.png") == null,
                    "F2 — OpenDocument : trois images posées, deux fichiers (l'image d'origine et le cadre rendu)");
                Check(odtContent.Contains("<svg:title>Le phare, de jour</svg:title>") && odtContent.Contains("Figure 2 — Détail de la lanterne") && odtContent.Contains("style:wrap=\"right\""),
                    "…texte alternatif, légendes et habillage compris");
                var odtBack = Odt.Import(odt, sink.Styles, sink);
                var odtImages = 0;
                var odtCaptions = 0;
                foreach (var paragraph in odtBack.Paragraphs)
                    foreach (var run in paragraph.Runs)
                        if (run.ImageId != null) { odtImages++; if (run.Image != null && run.Image.HasCaption) odtCaptions++; }
                Check(odtImages == 3 && odtCaptions == 2, "…et réimporté, il rend ses trois images, deux avec leur légende");

                // ---- Markdown.
                var mdPreset = HousePreset(ExportPresets.WordA4);
                mdPreset.Format = ExportFormats.Markdown;
                var md = Path.Combine(folder, "carnet.md");
                shell.ExportForProbe(mdPreset, ids, md);
                var markdown = File.ReadAllText(md);
                var imageFolder = Path.Combine(folder, "carnet-images");
                Check(markdown.Contains("![Le phare, de jour](carnet-images/image1.png \"Figure 1 — Le phare de la pointe · Photo A. Martin\")")
                    && File.Exists(Path.Combine(imageFolder, "image1.png")) && File.Exists(Path.Combine(imageFolder, "image2.png")),
                    "F2 — Markdown : les images citées, écrites dans « carnet-images » à côté du .md");
                var mdBack = MarkdownExchange.Import(markdown, folder, sink);
                var mdImages = 0;
                foreach (var paragraph in mdBack.Paragraphs)
                    foreach (var run in paragraph.Runs)
                        if (run.ImageId != null) mdImages++;
                Check(mdImages == 3, "…et réimporté depuis son dossier, il retrouve ses trois images");

                var keep = Environment.GetEnvironmentVariable("MARABOOK_PROBE_SHOTS");
                if (!string.IsNullOrEmpty(keep))
                {
                    var target = Path.Combine(keep, "lot-f");
                    Directory.CreateDirectory(Path.Combine(target, "carnet-images"));
                    foreach (var file in Directory.GetFiles(folder)) File.Copy(file, Path.Combine(target, Path.GetFileName(file)), true);
                    foreach (var file in Directory.GetFiles(imageFolder)) File.Copy(file, Path.Combine(target, "carnet-images", Path.GetFileName(file)), true);
                }
            }
            finally
            {
                try { Directory.Delete(folder, true); } catch { }
                if (text != null && text.Parent != null) text.Parent.Children.Remove(text);
                shell.Binder.Rebuild();
                await Settle();
            }
        }
    }
}
