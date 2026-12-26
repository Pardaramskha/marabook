using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Marabook.Exchange;
using Marabook.Model;
using Marabook.Print;
using SkiaSharp;

namespace Marabook.App
{
    /// <summary>La sonde du LOT A DES IMAGES (2.0.0, 05/12/2026) : les deux
    /// régimes d'import (fidèle pour les écrits, optimisé ailleurs), le JPEG
    /// couché redressé, le TIFF gardé en PNG, le WebP, les pixels et l'alpha
    /// du codec, l'image brute du presse-papiers ; puis, dans un écrit ouvert :
    /// le dépôt fidèle, la résolution du panneau et « Ramener à 300 ppp », le
    /// collage d'image et son dédoublonnage, l'alerte d'avant export ; enfin
    /// le PDF réel — JPEG tel quel, masque doux, CMJN par le profil, PDF/X.
    /// MARABOOK_PROBE_ONLY=images la joue seule.</summary>
    public static partial class Probes
    {
        /// <summary>Un JPEG auquel on ajoute une orientation EXIF (l'appareil tenu debout).</summary>
        private static byte[] WithExif(byte[] jpeg, int orientation)
        {
            var exif = new byte[]
            {
                0xFF, 0xE1, 0x00, 0x22, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0,
                (byte)'I', (byte)'I', 0x2A, 0x00, 0x08, 0x00, 0x00, 0x00,
                0x01, 0x00,
                0x12, 0x01, 0x03, 0x00, 0x01, 0x00, 0x00, 0x00, (byte)orientation, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00
            };
            var result = new byte[jpeg.Length + exif.Length];
            result[0] = jpeg[0];
            result[1] = jpeg[1];
            Buffer.BlockCopy(exif, 0, result, 2, exif.Length);
            Buffer.BlockCopy(jpeg, 2, result, 2 + exif.Length, jpeg.Length - 2);
            return result;
        }

        /// <summary>Un TIFF RVB sans compression, d'une bande : rouge à gauche, bleu à droite.</summary>
        private static byte[] ProbeTiff(int width, int height, int compression)
        {
            var stream = new MemoryStream();
            var writer = new BinaryWriter(stream);
            var tags = new[]
            {
                new[] { 256, 4, 1, width }, new[] { 257, 4, 1, height }, new[] { 258, 3, 3, -1 }, new[] { 259, 3, 1, compression },
                new[] { 262, 3, 1, 2 }, new[] { 273, 4, 1, -2 }, new[] { 277, 3, 1, 3 }, new[] { 278, 4, 1, height }, new[] { 279, 4, 1, width * height * 3 }
            };
            var bitsAt = 8 + 2 + 12 * tags.Length + 4;
            var pixelsAt = bitsAt + 6;
            writer.Write((byte)'I'); writer.Write((byte)'I'); writer.Write((short)42); writer.Write(8);
            writer.Write((short)tags.Length);
            foreach (var tag in tags)
            {
                writer.Write((short)tag[0]);
                writer.Write((short)tag[1]);
                writer.Write(tag[2]);
                if (tag[3] == -1) writer.Write(bitsAt);
                else if (tag[3] == -2) writer.Write(pixelsAt);
                else if (tag[1] == 3) { writer.Write((short)tag[3]); writer.Write((short)0); }
                else writer.Write(tag[3]);
            }
            writer.Write(0);
            writer.Write((short)8); writer.Write((short)8); writer.Write((short)8);
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                {
                    var left = x < width / 2;
                    writer.Write((byte)(left ? 220 : 20));
                    writer.Write((byte)30);
                    writer.Write((byte)(left ? 20 : 220));
                }
            writer.Flush();
            return stream.ToArray();
        }

        private static async Task ProbeImages(MainWindow shell)
        {
            var project = shell.Project;
            ProbeImagesRest(); // les restes du lot A (06/12) : SVG, HEIC / AVIF, profils, encres
            Console.WriteLine("-- images, lot A : originaux gardés, 300 ppp, TIFF, collage, PDF (2.0.0, 05/12)");
            var added = new List<BinderItem>();
            var folder = Path.Combine(Path.GetTempPath(), "marabook-sonde-images-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                // ------------------------------------------------ les deux régimes d'import
                var bigPng = ImageImport.Synthetic(3000, 2000, false, true);
                var bigJpeg = ImageImport.Synthetic(3000, 2000, false, false);
                var kept = ImageImport.Keep(bigPng, ".png");
                Check(kept != null && !kept.Changed && ReferenceEquals(kept.Bytes, bigPng) && kept.Width == 3000 && kept.Height == 2000,
                    "fidèle : une image de 3 000 px entre telle quelle, octet pour octet");
                var optimized = ImageImport.Optimize(bigPng, ".png");
                Check(optimized.Changed && optimized.Width == ImageImport.MaxSide, "optimisé (fiches, tuiles) : inchangé, toujours ramenée à 2 048 px");
                var croppedJpeg = ImageImport.Apply(bigJpeg, ".jpg", 0, new SKRectI(0, 0, 2500, 1500), true);
                Check(croppedJpeg != null && croppedJpeg.Width == 2500 && croppedJpeg.Height == 1500 && croppedJpeg.Extension == ".jpg",
                    "fidèle, recadrée : un JPEG reste un JPEG, à ses 2 500 × 1 500 px (jamais réduite)");
                var turnedPng = ImageImport.Apply(bigPng, ".png", 1, SKRectI.Empty, true);
                Check(turnedPng != null && turnedPng.Width == 2000 && turnedPng.Height == 3000 && turnedPng.Extension == ".png", "fidèle, pivotée : un PNG reste un PNG sans perte, 2 000 × 3 000 px");
                var untouched = ImageImport.Apply(bigJpeg, ".jpg", 0, SKRectI.Empty, true);
                Check(untouched != null && !untouched.Changed && ReferenceEquals(untouched.Bytes, bigJpeg), "fidèle, ni recadrée ni pivotée : le fichier d'origine, même au-delà de 1,2 Mo (" + bigJpeg.Length / 1024 + " Ko)");

                // ------------------------------------------------ le JPEG couché par son appareil
                var lying = WithExif(ImageImport.Synthetic(400, 300, false, false), 6);
                Check(ImageImport.ExifTurns(lying) == 1, "orientation EXIF 6 : un quart de tour pour redresser");
                var upright = ImageImport.Keep(lying, ".jpg");
                Check(upright != null && upright.Changed && upright.Width == 300 && upright.Height == 400 && ImageImport.ExifTurns(upright.Bytes) == 0,
                    "fidèle : le JPEG couché entre redressé (300 × 400), sans plus d'orientation à appliquer");
                var uprightSmall = ImageImport.Optimize(lying, ".jpg");
                Check(uprightSmall.Width == 300 && uprightSmall.Height == 400, "optimisé : redressé aussi");
                var dialog = new ImageEditDialog(null, lying, ".jpg", true);
                Check(dialog.TurnsForProbe == 1, "la fenêtre d'import s'ouvre sur l'image redressée");
                dialog.Close();

                // ------------------------------------------------ TIFF et WebP
                var tiff = ProbeTiff(40, 30, 1);
                var fromTiff = ImageImport.Keep(tiff, ".tif");
                var tiffOk = fromTiff != null && fromTiff.Extension == ".png" && fromTiff.Width == 40 && fromTiff.Height == 30;
                if (tiffOk)
                    using (var decoded = SKBitmap.Decode(fromTiff.Bytes))
                    {
                        var leftPixel = decoded.GetPixel(2, 2);
                        var rightPixel = decoded.GetPixel(37, 2);
                        tiffOk = leftPixel.Red == 220 && leftPixel.Blue == 20 && rightPixel.Red == 20 && rightPixel.Blue == 220;
                    }
                Check(tiffOk, "un TIFF entre dans un écrit en PNG sans perte, ses pixels intacts");
                var jpegTiff = ProbeTiff(40, 30, 7);
                Check(ImageImport.IsUnreadableTiff(jpegTiff) && ImageImport.Keep(jpegTiff, ".tif") == null && !ImageImport.IsUnreadableTiff(tiff), "un TIFF d'une variante non lue est refusé, et dit pourquoi");
                var optimizedTiff = ImageImport.Optimize(tiff, ".tif");
                Check(optimizedTiff.Changed && optimizedTiff.Extension != ".tif" && optimizedTiff.Width == 40, "optimisé : un TIFF devient lisible aussi (" + optimizedTiff.Extension + ")");
                byte[] webp;
                using (var source = SKBitmap.Decode(ImageImport.Synthetic(400, 300, false, true)))
                using (var encodedImage = SKImage.FromBitmap(source))
                using (var data = encodedImage.Encode(SKEncodedImageFormat.Webp, 90))
                    webp = data.ToArray();
                int w, h;
                Check(ImageHeader.TryReadSize(webp, out w, out h) && w == 400 && h == 300, "l'en-tête d'un WebP donne ses dimensions sans décoder (" + w + " × " + h + ")");
                var webpKept = ImageImport.Keep(webp, ".webp");
                Check(ImageCache.TryDecode(webp, 0) != null && ReferenceEquals(webpKept.Bytes, webp), "un WebP se décode et entre tel quel");

                // ------------------------------------------------ les pixels et l'alpha du codec (PDF)
                byte[] alpha;
                var rgb = Platform.Images.ToRgb24Alpha(ImageImport.Synthetic(40, 30, true, true), 0, out w, out h, out alpha);
                Check(rgb != null && w == 40 && h == 30 && alpha != null && alpha[0] == 0 && alpha[alpha.Length - 1] == 255, "le codec rend les pixels et, à part, l'alpha d'une image à transparence");
                rgb = Platform.Images.ToRgb24Alpha(ImageImport.Synthetic(40, 30, false, true), 0, out w, out h, out alpha);
                Check(rgb != null && alpha == null && rgb[0] == 90 && rgb[1] == 110 && rgb[2] == 220, "…pas d'alpha pour une image opaque, et ses couleurs exactes");
                rgb = Platform.Images.ToRgb24Alpha(bigPng, 300, out w, out h, out alpha);
                Check(rgb != null && w == 300 && h == 200, "…réduite à la largeur demandée (" + w + " × " + h + ")");
                rgb = Platform.Images.ToRgb24Alpha(tiff, 0, out w, out h, out alpha);
                Check(rgb != null && w == 40 && rgb[0] == 220, "…un TIFF resté dans un vieux projet se décode aussi");
                string faithfulExtension;
                Check(ReferenceEquals(Platform.Images.Faithful(bigPng, ".png", out faithfulExtension), bigPng) && faithfulExtension == ".png", "le codec du cœur garde fidèle (imports .docx, .odt, Markdown)");

                // ------------------------------------------------ l'image brute du presse-papiers
                var dib = new byte[40 + 16];
                BitConverter.GetBytes(40).CopyTo(dib, 0);
                BitConverter.GetBytes(2).CopyTo(dib, 4);
                BitConverter.GetBytes(2).CopyTo(dib, 8);
                BitConverter.GetBytes((short)1).CopyTo(dib, 12);
                BitConverter.GetBytes((short)24).CopyTo(dib, 14);
                for (var i = 40; i < dib.Length; i++) dib[i] = 0x80; // deux lignes de deux pixels gris, complétées à 4 octets
                var bmp = ClipboardImages.DibToBmp(dib);
                var fromDib = bmp == null ? null : ImageImport.ToPng(bmp);
                Check(bmp != null && bmp[0] == 'B' && bmp[1] == 'M' && BitConverter.ToInt32(bmp, 10) == 54 && fromDib != null && ClipboardImages.Sniff(fromDib) == ".png" && ImageHeader.TryReadSize(fromDib, out w, out h) && w == 2 && h == 2,
                    "une image brute du presse-papiers (capture d'écran) devient un PNG de 2 × 2");
                Check(ClipboardImages.Sniff(bigJpeg) == ".jpg" && ClipboardImages.Sniff(webp) == ".webp" && ClipboardImages.Sniff(tiff) == ".tif" && ClipboardImages.Sniff(new byte[20]) == null && ClipboardImages.DibToBmp(new byte[10]) == null,
                    "le format d'une image collée se lit dans ses octets, l'extension ne compte pas");

                // ------------------------------------------------ dans un écrit
                var writings = project.Category(Project.KeyWritings);
                var book = new BinderItem { Kind = ItemKind.Book, Title = "Livre illustré (sonde)" };
                book.Parent = writings;
                writings.Children.Add(book);
                added.Add(book);
                var text = new BinderItem { Kind = ItemKind.Text, Title = "Chapitre illustré (sonde)", Document = new TextDocument() };
                for (var i = 0; i < 4; i++)
                {
                    var paragraph = new TextParagraph();
                    paragraph.Runs.Add(new TextRun { Text = "Un paragraphe du chapitre illustré, assez long pour faire plus d'une ligne dans la colonne de la page, et que le texte ait à couler autour des images." });
                    text.Document.Paragraphs.Add(paragraph);
                }
                text.Parent = book;
                book.Children.Add(text);
                shell.Binder.Rebuild();
                shell.Binder.SelectItem(text.Id);
                await Settle();
                await Settle();
                var composed = shell.Composed;
                if (composed == null || shell.Editor == null || !shell.Editor.IsVisible) { Check(false, "l'écrit de la sonde est ouvert dans l'éditeur"); return; }

                // — Le dépôt : fidèle.
                var planche = Path.Combine(folder, "planche.png");
                File.WriteAllBytes(planche, bigPng);
                var imagesBefore = project.Images.Count;
                Check(composed.DropImageFiles(new[] { planche }, new Point(260, 260)) == 1, "une image déposée sur la page est posée");
                await Settle();
                var run = composed.SelectedImage;
                var stored = run == null ? null : project.FindImage(run.ImageId);
                Check(stored != null && stored.Bytes.Length == bigPng.Length && stored.Extension == ".png" && project.Images.Count == imagesBefore + 1,
                    "…gardée telle quelle dans le projet : " + (stored == null ? "-" : stored.Bytes.Length / 1024 + " Ko, " + stored.Extension) + " (avant le lot A : un JPEG de 2 048 px)");
                var info = shell.Editor.SelectedImageInfo();
                Check(info != null && info.PixelWidth == 3000 && info.PixelHeight == 2000 && ImageQuality.Level(info.Ppi) == ImageQuality.Good,
                    "le panneau lit ses 3 000 × 2 000 px ; à la largeur de la colonne, elle tient l'impression (" + (info == null ? "-" : ImageQuality.PpiLabel(info.Ppi)) + ")");
                Check(!shell.Editor.FitSelectedImageToPrint(), "« Ramener à 300 ppp » ne touche pas une image qui les tient déjà");
                var panelTexts = shell.GetVisualDescendants().OfType<TextBlock>().Select(delegate(TextBlock block) { return block.Text ?? ""; }).ToList();
                Check(panelTexts.Any(delegate(string value) { return value.Contains(" ppp — qualité d'impression"); }) && panelTexts.Any(delegate(string value) { return value.StartsWith("À 300 ppp, elle s'imprime jusqu'à 25,4"); }),
                    "le rail dit sa résolution à l'impression et sa taille maximale à 300 ppp (25,4 × 16,9 cm)");
                Shot(shell, "images-1-panneau-bonne-resolution.png");

                // — Une petite image : sous le standard, puis ramenée à 300 ppp.
                var vignette = Path.Combine(folder, "vignette.jpg");
                var smallJpeg = ImageImport.Synthetic(400, 300, false, false);
                File.WriteAllBytes(vignette, smallJpeg);
                Check(composed.DropImageFiles(new[] { vignette }, new Point(300, 520)) == 1, "une vignette de 400 px est posée");
                await Settle();
                info = shell.Editor.SelectedImageInfo();
                Check(info != null && info.PixelWidth == 400 && ImageQuality.Level(info.Ppi) == ImageQuality.Low, "posée à ses 400 px d'écran, elle est en basse définition (" + (info == null ? "-" : ImageQuality.PpiLabel(info.Ppi)) + ")");
                panelTexts = shell.GetVisualDescendants().OfType<TextBlock>().Select(delegate(TextBlock block) { return block.Text ?? ""; }).ToList();
                var fitButton = shell.GetVisualDescendants().OfType<Button>().FirstOrDefault(delegate(Button button) { return button.GetVisualDescendants().OfType<TextBlock>().Any(delegate(TextBlock block) { return block.Text == "Ramener à 300 ppp"; }); });
                Check(panelTexts.Any(delegate(string value) { return value.Contains("basse définition"); }) && fitButton != null && fitButton.IsEffectivelyVisible, "le rail le dit en clair et propose « Ramener à 300 ppp »");
                Shot(shell, "images-2-panneau-basse-definition.png");
                // L'alerte d'avant export nomme la vignette.
                var bat = ExportPresets.Find(ExportPresets.BuiltIn(), ExportPresets.Bat).Clone();
                var plan = ExportPlan.Build(project, new[] { text.Id }, bat, null);
                var weak = plan.WeakImages(project, bat);
                Check(weak.Count == 1 && weak[0].Name == "vignette.jpg" && plan.Warnings.Any(delegate(ExportWarning warning) { return warning.Text.Contains("300 ppp") && warning.Detail.Contains("vignette.jpg"); }),
                    "l'export pour l'imprimeur signale la vignette, et elle seule (" + weak.Count + ")");
                Check(shell.Editor.FitSelectedImageToPrint(), "« Ramener à 300 ppp » la réduit");
                await Settle();
                info = shell.Editor.SelectedImageInfo();
                Check(info != null && Math.Abs(info.Ppi - 300) < 1 && Math.Abs(info.WidthPx - 128) < 0.5, "…à 128 px d'écran, soit 3,4 cm : 300 ppp pile (" + (info == null ? "-" : ImageQuality.PpiLabel(info.Ppi) + ", " + info.WidthPx.ToString("0.#") + " px") + ")");
                Check(ExportPlan.Build(project, new[] { text.Id }, bat, null).WeakImages(project, bat).Count == 0, "…et l'export n'a plus rien à redire");
                Check(composed.Undo(), "Ctrl+Z défait la réduction");
                await Settle();
                info = shell.Editor.SelectedImageInfo();
                Check(info == null || ImageQuality.Level(info.Ppi) == ImageQuality.Low, "…l'image retrouve sa taille d'avant");
                if (shell.Editor.SelectedImageInfo() != null) shell.Editor.FitSelectedImageToPrint();
                await Settle();

                // — Coller une image.
                composed.PlaceCaret(3, 5, false);
                await Settle();
                var transparent = ImageImport.Synthetic(600, 400, true, true);
                imagesBefore = project.Images.Count;
                var pasted = composed.PasteImages(new List<ClipboardImage> { new ClipboardImage { Bytes = transparent, Extension = ".png", Name = ClipboardImages.PastedName + ".png" } });
                await Settle();
                run = composed.SelectedImage;
                Check(pasted == 1 && run != null && run.Image != null && run.Image.Name == "Image collée.png" && project.Images.Count == imagesBefore + 1 && project.FindImage(run.ImageId).Bytes.Length == transparent.Length,
                    "une image collée entre au curseur, fidèle, et se sélectionne");
                var firstId = run == null ? null : run.ImageId;
                composed.PlaceCaret(0, 3, false);
                pasted = composed.PasteImages(new List<ClipboardImage> { new ClipboardImage { Bytes = (byte[])transparent.Clone(), Extension = ".png", Name = "encore.png" } });
                await Settle();
                Check(pasted == 1 && composed.SelectedImage != null && composed.SelectedImage.ImageId == firstId && project.Images.Count == imagesBefore + 1,
                    "la même image collée une seconde fois ne pèse rien de plus : dédoublonnée dans le projet (" + project.Images.Count + " images)");
                Check(composed.PasteImages(new List<ClipboardImage> { new ClipboardImage { Bytes = new byte[] { 1, 2, 3, 4 }, Extension = ".png", Name = "rien.png" } }) == 0 && composed.PasteImages(new List<ClipboardImage>()) == 0,
                    "ce qui n'est pas une image lisible n'est pas collé");
                // Un TIFF copié dans l'Explorateur : collé en PNG.
                pasted = composed.PasteImages(new List<ClipboardImage> { new ClipboardImage { Bytes = tiff, Extension = ".tif", Name = "scan.tif" } });
                await Settle();
                run = composed.SelectedImage;
                Check(pasted == 1 && run != null && project.FindImage(run.ImageId).Extension == ".png", "un fichier TIFF collé entre en PNG");
                Shot(shell, "images-3-ecrit-illustre.png");

                // ------------------------------------------------ le PDF réel
                try
                {
                    var composition = composed.CurrentComposition;
                    var latin = Encoding.GetEncoding(28591);
                    var count = 0;
                    foreach (var page in composition.Pages) count += page.Images.Count;
                    Check(count == 5, "cinq images posées dans l'écrit (" + count + ")");
                    var rgbPdf = PdfWriter.Build(new[] { new PdfPart { Composition = composition } }, new PdfExportOptions { Title = "Sonde" });
                    var rgbText = latin.GetString(rgbPdf);
                    Check(rgbText.Contains("/Width 400 /Height 300 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length " + smallJpeg.Length),
                        "PDF : le JPEG est écrit tel quel (DCTDecode), à ses octets près");
                    Check(rgbText.Contains("/SMask ") && rgbText.Contains("/Width 600 /Height 400 /ColorSpace /DeviceGray"), "PDF : l'image à transparence garde sa transparence (masque doux)");
                    Check(rgbText.Contains("/Width 1890 /Height 1260 /ColorSpace /DeviceRGB"), "PDF : la planche, à 476 ppp sur la largeur de la colonne, est ramenée aux 300 ppp de l'impression (1 890 × 1 260 px)");
                    var images = 0;
                    for (var at = rgbText.IndexOf("/Subtype /Image", StringComparison.Ordinal); at >= 0; at = rgbText.IndexOf("/Subtype /Image", at + 10, StringComparison.Ordinal)) images++;
                    Check(images == 5, "PDF : quatre images et un masque — l'image collée deux fois n'y est qu'une fois (" + images + ")");

                    var icc = IccProfiles.FindFogra39();
                    var xPdf = PdfWriter.Build(new[] { new PdfPart { Composition = composition } }, new PdfExportOptions { Title = "Sonde", Cmyk = true, PdfX = true, IccProfile = icc == null ? null : icc.Bytes });
                    var xText = latin.GetString(xPdf);
                    Check(!xText.Contains("/SMask") && !xText.Contains("/DeviceRGB") && xText.Contains("/Width 400 /Height 300 /ColorSpace /DeviceCMYK /BitsPerComponent 8 /Filter /FlateDecode"),
                        "PDF/X-1a : tout est en CMJN, le JPEG RVB a été séparé, la transparence aplatie");
                    var report = PdfXInspector.Inspect(xPdf);
                    Check(report.Conforms, "PDF/X-1a : le fichier passe le contrôle de Marabook (" + string.Join(" ", report.Problems.ToArray()) + ")");
                    Check(IccCmyk.For(icc == null ? null : icc.Bytes) != null, "la séparation passe par le profil ICC livré (" + (icc == null ? "absent" : icc.Description) + ")");
                    Console.WriteLine("  mesure : PDF RVB " + rgbPdf.Length / 1024 + " Ko, PDF/X CMJN " + xPdf.Length / 1024 + " Ko pour cinq images");
                    var shots = Environment.GetEnvironmentVariable("MARABOOK_PROBE_SHOTS");
                    if (!string.IsNullOrEmpty(shots))
                    {
                        File.WriteAllBytes(Path.Combine(shots, "images-rvb.pdf"), rgbPdf);
                        File.WriteAllBytes(Path.Combine(shots, "images-pdfx.pdf"), xPdf);
                    }
                    // Le rendu par un vrai lecteur : Poppler, s'il est installé sur le poste
                    // (MARABOOK_PROBE_POPPLER = le dossier de pdfinfo et pdftoppm) — les deux fichiers s'ouvrent, et
                    // leur première page est photographiée pour l'œil.
                    var pdfiumFolder = ProbePdfReader.Folder; // 24/12 : Poppler, depuis que PDFium est dans le DLC Toolbox
                    if (string.IsNullOrEmpty(pdfiumFolder) || !Directory.Exists(pdfiumFolder))
                        Console.WriteLine("  Poppler n'est pas donné (MARABOOK_PROBE_POPPLER) : le rendu réel des PDF n'est pas joué.");
                    else
                    {
                        try
                        {
                            var files = new[] { rgbPdf, xPdf };
                            var names = new[] { "images-rvb", "images-pdfx" };
                            for (var f = 0; f < files.Length; f++)
                            {
                                using (var opened = ProbePdfReader.Open(files[f]))
                                {
                                    Check(opened != null && opened.PageCount == composition.Pages.Count, "Poppler (pdfinfo) ouvre " + names[f] + ".pdf (" + (opened == null ? ProbePdfReader.LastError : opened.PageCount + " pages") + ")");
                                    if (opened == null) continue;
                                    for (var pageIndex = 0; pageIndex < opened.PageCount; pageIndex++)
                                    {
                                        int renderedWidth, renderedHeight;
                                        var pixels = opened.Render(pageIndex, 1100, out renderedWidth, out renderedHeight);
                                        var inked = 0;
                                        if (pixels != null)
                                            for (var i = 0; i < pixels.Length; i += 4)
                                                if (Math.Abs(pixels[i] - pixels[i + 2]) > 60) inked++; // un point de couleur franche (bleu ou rouge) : le texte, noir, n'en a pas
                                        Check(pixels != null && inked > renderedWidth * renderedHeight / 100, "…sa page " + (pageIndex + 1) + " se dessine, images comprises (" + (pixels == null ? 0 : inked * 100 / (renderedWidth * renderedHeight)) + " % de la page)");
                                        if (pixels == null || string.IsNullOrEmpty(shots)) continue;
                                        using (var bitmap = new SKBitmap(new SKImageInfo(renderedWidth, renderedHeight, SKColorType.Bgra8888, SKAlphaType.Premul)))
                                        {
                                            System.Runtime.InteropServices.Marshal.Copy(pixels, 0, bitmap.GetPixels(), pixels.Length);
                                            using (var image = SKImage.FromBitmap(bitmap))
                                            using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
                                                File.WriteAllBytes(Path.Combine(shots, names[f] + "-page" + (pageIndex + 1) + ".png"), data.ToArray());
                                        }
                                    }
                                }
                            }
                        }
                        finally { }
                    }
                }
                catch (Exception error) { Check(false, "le PDF de l'écrit illustré : " + error.Message); }

                // ------------------------------------------------ le VRAI presse-papiers
                try
                {
                    var top = TopLevel.GetTopLevel(shell);
                    // MARABOOK_PROBE_CLIPBOARD=« 64x48 » : une image brute de cette taille a été posée dans le
                    // presse-papiers du système AVANT la sonde (comme le fait une capture d'écran) — elle est lue
                    // auprès du système, puis collée par Ctrl+V. Sur macOS (08/12), jouer la sonde avec « --visible » :
                    // sans écran, le presse-papiers est celui de la sonde, pas celui du Mac.
                    var expected = Environment.GetEnvironmentVariable("MARABOOK_PROBE_CLIPBOARD");
                    if (string.IsNullOrEmpty(expected))
                        Console.WriteLine("  pas d'image brute posée d'avance (MARABOOK_PROBE_CLIPBOARD) : la lecture auprès du système n'est pas jouée.");
                    else
                    {
                        var raw = await ClipboardImages.Read(top);
                        int rawWidth = 0, rawHeight = 0;
                        var rawOk = raw.Count == 1 && raw[0].Extension == ".png" && ImageHeader.TryReadSize(raw[0].Bytes, out rawWidth, out rawHeight) && rawWidth + "x" + rawHeight == expected;
                        Check(rawOk, "l'image brute du presse-papiers du système (capture d'écran) est lue en PNG de " + rawWidth + " × " + rawHeight + " px");
                        var storeBefore = project.Images.Count;
                        composed.PlaceCaret(2, 4, false);
                        await composed.PasteAsync();
                        await Settle();
                        var landed = composed.SelectedImage;
                        Check(landed != null && landed.Image != null && landed.Image.Name == "Image collée.png" && project.Images.Count == storeBefore + 1,
                            "Ctrl+V la pose au curseur, sous le nom « Image collée.png »");
                        if (landed != null) Shot(shell, "images-4-capture-collee.png");
                    }
                    // Une image posée par une application sous le format « PNG » (navigateur, logiciel de dessin).
                    // Sans écran seulement (25/12) : en fenêtre visible le presse-papiers est celui du SYSTÈME, qui ne
                    // rend pas tel quel un format nommé posé par Avalonia (0 octet sur macOS) — là, la lecture auprès
                    // du système se joue avec MARABOOK_PROBE_CLIPBOARD, ci-dessus.
                    if (!ProbeInput.IsHeadless(top))
                        Console.WriteLine("  fenêtre visible : l'image posée sous le format « PNG » n'est pas jouée (presse-papiers du système).");
                    else
                    {
                    var fromApp = ImageImport.Synthetic(320, 200, false, true);
                    var data = new Avalonia.Input.DataObject();
                    data.Set("PNG", fromApp);
                    await top.Clipboard.SetDataObjectAsync(data);
                    await Settle();
                    var named = await ClipboardImages.Read(top);
                    Check(named.Count == 1 && named[0].Extension == ".png" && named[0].Bytes.Length == fromApp.Length, "une image posée sous le format « PNG » par une application est lue telle quelle (" + (named.Count == 1 ? named[0].Bytes.Length : 0) + " octets)");
                    var imagesNow = project.Images.Count;
                    composed.PlaceCaret(1, 2, false);
                    await composed.PasteAsync();
                    await Settle();
                    var fromClipboard = composed.SelectedImage;
                    Check(fromClipboard != null && project.Images.Count == imagesNow + 1 && project.FindImage(fromClipboard.ImageId).Bytes.Length == fromApp.Length,
                        "Ctrl+V la colle dans l'écrit, à ses octets près");
                    }
                    // Du texte dans le presse-papiers : c'est le texte qui est collé, comme avant.
                    await top.Clipboard.SetTextAsync("mot collé");
                    await Settle();
                    string clipboardBack = null;
                    try { clipboardBack = await top.Clipboard.GetTextAsync(); } catch (Exception) { }
                    if (clipboardBack != "mot collé" && !ProbeInput.IsHeadless(top))
                    {
                        // Le presse-papiers du système ne rend pas le texte posé (Xvfb sans gestionnaire) : rien à coller (25/12).
                        Console.WriteLine("  fenêtre visible : le presse-papiers du système ne rend pas le texte posé (« " + (clipboardBack ?? "rien") + " ») — le collage de texte n'est pas joué.");
                    }
                    else
                    {
                    var imagesBeforeText = project.Images.Count;
                    composed.PlaceCaret(1, 0, false);
                    await composed.PasteAsync();
                    await Settle();
                    Check(project.Images.Count == imagesBeforeText && text.Document.Paragraphs[1].ToPlainText().StartsWith("mot collé"), "avec du texte dans le presse-papiers, Ctrl+V colle le texte, comme avant");
                    }
                }
                catch (Exception error) { Check(false, "le vrai presse-papiers : " + error.Message); }
            }
            catch (Exception error) { Check(false, "sonde des images : " + error); }
            finally
            {
                try { Directory.Delete(folder, true); } catch { }
                var home = project.Category(Project.KeyWritings);
                shell.Binder.SelectItem(home.Id);
                await Settle();
                foreach (var item in added)
                    if (item != null && item.Parent != null) item.Parent.Children.Remove(item);
                shell.Binder.Rebuild();
                await Settle();
            }
        }
    }
}
