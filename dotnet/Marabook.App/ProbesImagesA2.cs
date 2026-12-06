using System;
using System.IO;
using System.Text;
using Marabook.Model;
using SkiaSharp;

namespace Marabook.App
{
    /// <summary>La sonde des RESTES DU LOT A des images (2.0.0, 06/12/2026) :
    /// le SVG dessiné par Marabook (A5 bis), le HEIC et l'AVIF par les codecs
    /// du système, le profil de couleur qui suit l'image (A9), les encres
    /// d'origine d'un TIFF CMJN (A8). Jouée en tête de la sonde « images ».
    /// MARABOOK_PROBE_HEIF=<fichier .heic ou .avif> : décode ce fichier pour
    /// de vrai (la sonde n'en embarque pas — elle ne sait pas en fabriquer).</summary>
    public static partial class Probes
    {
        private const string ProbeSvg =
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!-- un dessin d'essai -->\n" +
            "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" width=\"200\" height=\"100\" viewBox=\"0 0 200 100\">" +
            "<style>.bleu { fill: #0000ff; } #rond { fill: lime }</style>" +
            "<defs><linearGradient id=\"g\"><stop offset=\"0\" stop-color=\"#ff0000\"/><stop offset=\"100%\" style=\"stop-color:rgb(255,255,0)\"/></linearGradient>" +
            "<rect id=\"brique\" width=\"10\" height=\"10\" fill=\"#800080\"/></defs>" +
            "<rect width=\"100\" height=\"50\" fill=\"red\"/>" +
            "<rect class=\"bleu\" x=\"100\" width=\"100\" height=\"50\"/>" +
            "<rect y=\"50\" width=\"100\" height=\"50\" fill=\"url(#g)\"/>" +
            "<g transform=\"translate(100,50)\"><circle id=\"rond\" cx=\"50\" cy=\"25\" r=\"20\"/><use xlink:href=\"#brique\" x=\"2\" y=\"2\"/></g>" +
            "<path d=\"M110 60 L 120 60\" stroke=\"black\" stroke-width=\"4\" fill=\"none\"/>" +
            "</svg>";

        /// <summary>Un dessin plus riche, pour la capture : ce qu'on REGARDE.</summary>
        private const string ShowSvg =
            "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 400 240\">" +
            "<defs><radialGradient id=\"soleil\" cx=\"0.35\" cy=\"0.35\"><stop offset=\"0\" stop-color=\"#fff7c2\"/><stop offset=\"1\" stop-color=\"#f59e0b\"/></radialGradient>" +
            "<linearGradient id=\"ciel\" x1=\"0\" y1=\"0\" x2=\"0\" y2=\"1\"><stop offset=\"0\" stop-color=\"#1e3a8a\"/><stop offset=\"1\" stop-color=\"#93c5fd\"/></linearGradient>" +
            "<clipPath id=\"cadre\"><rect x=\"10\" y=\"10\" width=\"380\" height=\"220\" rx=\"18\"/></clipPath>" +
            "<symbol id=\"etoile\" viewBox=\"0 0 20 20\"><polygon points=\"10,1 12.6,7.4 19.5,7.6 14,12 16,18.8 10,14.8 4,18.8 6,12 0.5,7.6 7.4,7.4\" fill=\"#fde68a\"/></symbol></defs>" +
            "<g clip-path=\"url(#cadre)\"><rect width=\"400\" height=\"240\" fill=\"url(#ciel)\"/>" +
            "<circle cx=\"310\" cy=\"70\" r=\"38\" fill=\"url(#soleil)\"/>" +
            "<use href=\"#etoile\" x=\"40\" y=\"30\" width=\"24\" height=\"24\"/><use href=\"#etoile\" x=\"110\" y=\"60\" width=\"14\" height=\"14\"/><use href=\"#etoile\" x=\"180\" y=\"28\" width=\"18\" height=\"18\"/>" +
            "<path d=\"M0 200 C 80 140, 140 230, 220 180 S 340 150, 400 190 L 400 240 L 0 240 Z\" fill=\"#065f46\" fill-opacity=\"0.9\"/>" +
            "<path d=\"M0 215 Q 100 180 200 215 T 400 210\" fill=\"none\" stroke=\"#ecfdf5\" stroke-width=\"3\" stroke-dasharray=\"10 6\" stroke-linecap=\"round\"/>" +
            "<g transform=\"translate(70 150) rotate(-8)\" opacity=\"0.85\"><ellipse cx=\"0\" cy=\"0\" rx=\"46\" ry=\"16\" fill=\"white\"/><ellipse cx=\"28\" cy=\"-10\" rx=\"26\" ry=\"14\" fill=\"white\"/></g></g>" +
            "<rect x=\"10\" y=\"10\" width=\"380\" height=\"220\" rx=\"18\" fill=\"none\" stroke=\"#111827\" stroke-width=\"4\"/>" +
            "<text x=\"200\" y=\"128\" text-anchor=\"middle\" font-family=\"Georgia, serif\" font-size=\"30\" font-weight=\"bold\" fill=\"white\" stroke=\"#111827\" stroke-width=\"0.6\">Marabook <tspan font-style=\"italic\" fill=\"#fde68a\">SVG</tspan></text>" +
            "</svg>";

        /// <summary>Un TIFF CMJN sans compression : cyan plein à gauche, noir seul à droite.</summary>
        private static byte[] ProbeInkTiff(int width, int height)
        {
            var stream = new MemoryStream();
            var writer = new BinaryWriter(stream);
            var tags = new[]
            {
                new[] { 256, 4, 1, width }, new[] { 257, 4, 1, height }, new[] { 258, 3, 4, -1 }, new[] { 259, 3, 1, 1 },
                new[] { 262, 3, 1, 5 }, new[] { 273, 4, 1, -2 }, new[] { 277, 3, 1, 4 }, new[] { 278, 4, 1, height }, new[] { 279, 4, 1, width * height * 4 }
            };
            var bitsAt = 8 + 2 + 12 * tags.Length + 4;
            var pixelsAt = bitsAt + 8;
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
            for (var i = 0; i < 4; i++) writer.Write((short)8);
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                {
                    var left = x < width / 2;
                    writer.Write((byte)(left ? 255 : 0));
                    writer.Write((byte)0);
                    writer.Write((byte)0);
                    writer.Write((byte)(left ? 0 : 255));
                }
            writer.Flush();
            return stream.ToArray();
        }

        private static void SaveShot(string name, byte[] png)
        {
            var shots = Environment.GetEnvironmentVariable("MARABOOK_PROBE_SHOTS");
            if (string.IsNullOrEmpty(shots) || png == null) return;
            try { File.WriteAllBytes(Path.Combine(shots, name), png); } catch (Exception) { }
        }

        private static string Rgba(SKColor c) { return c.Red + "," + c.Green + "," + c.Blue + "," + c.Alpha; }

        private static void ProbeImagesRest()
        {
            Console.WriteLine("-- images, restes du lot A : SVG, HEIC / AVIF, profils de couleur, encres d'origine (2.0.0, 06/12)");
            int w, h;

            // ------------------------------------------------ SVG
            var svg = Encoding.UTF8.GetBytes(ProbeSvg);
            Check(VectorImage.IsSvg(svg) && !VectorImage.IsSvg(Encoding.UTF8.GetBytes("<html><body>pas un dessin</body></html>")) && ImageHeader.TryReadSize(svg, out w, out h) && w == 200 && h == 100,
                "un SVG se reconnaît, et donne sa taille nominale (200 × 100)");
            Check(ClipboardImages.Sniff(svg) == ".svg", "…son format se lit dans ses octets");
            using (var drawn = SvgImage.Render(svg, 400))
            {
                var ok = drawn != null && drawn.Width == 400 && drawn.Height == 200;
                Check(ok, "il se dessine à la largeur demandée : 400 × 200");
                if (ok)
                {
                    Check(Rgba(drawn.GetPixel(100, 50)) == "255,0,0,255" && Rgba(drawn.GetPixel(300, 50)) == "0,0,255,255",
                        "un aplat par attribut (rouge) et un par feuille de style (.bleu) : " + Rgba(drawn.GetPixel(100, 50)) + " / " + Rgba(drawn.GetPixel(300, 50)));
                    Check(Rgba(drawn.GetPixel(300, 150)) == "0,255,0,255" && drawn.GetPixel(215, 190).Alpha == 0,
                        "un groupe déplacé (translate), un style par #id, et le fond resté transparent : " + Rgba(drawn.GetPixel(300, 150)) + " / alpha " + drawn.GetPixel(215, 190).Alpha);
                    var from = drawn.GetPixel(6, 150);
                    var to = drawn.GetPixel(194, 150);
                    Check(from.Red == 255 && from.Green < 30 && to.Red == 255 && to.Green > 225 && to.Blue == 0, "un dégradé linéaire, du rouge au jaune : " + Rgba(from) + " → " + Rgba(to));
                    Check(Rgba(drawn.GetPixel(214, 114)) == "128,0,128,255" && Rgba(drawn.GetPixel(230, 120)) == "0,0,0,255", "un « use » et un trait de chemin : " + Rgba(drawn.GetPixel(214, 114)) + " / " + Rgba(drawn.GetPixel(230, 120)));
                }
            }
            var keptSvg = ImageImport.Keep(svg, ".svg");
            Check(keptSvg != null && ReferenceEquals(keptSvg.Bytes, svg) && keptSvg.Extension == ".svg" && ReferenceEquals(ImageImport.Optimize(svg, ".png").Bytes, svg) && ImageImport.Optimize(svg, ".png").Extension == ".svg",
                "il entre TEL QUEL dans le projet, écrit ou fiche, et reste un .svg quelle que soit l'extension annoncée");
            var onScreen = ImageCache.TryDecode(svg, 0);
            Check(onScreen != null && onScreen.PixelSize.Width == SvgImage.ScreenSide && onScreen.PixelSize.Height == SvgImage.ScreenSide / 2, "l'écran le montre par un tirage de " + SvgImage.ScreenSide + " px de large");
            byte[] alpha;
            var rgb = Platform.Images.ToRgb24Alpha(svg, 1000, out w, out h, out alpha);
            Check(rgb != null && w == 1000 && h == 500 && alpha != null && rgb[0] == 255 && rgb[1] == 0, "le PDF le tire à la taille demandée — ici 1 000 px, cinq fois sa taille nominale, sans flou");
            var asPng = Platform.Images.ToPng(svg);
            Check(asPng != null && ClipboardImages.Sniff(asPng) == ".png", "Word et l'EPUB en reçoivent un PNG");
            var broken = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"><rect width=\"10\"");
            Check(ImageImport.Keep(broken, ".svg") == null && ImageImport.UnreadableAdvice(broken) != null && ImageImport.UnreadableAdvice(svg) == null, "un SVG abîmé est refusé, et dit pourquoi");
            var show = SvgImage.ScreenPng(Encoding.UTF8.GetBytes(ShowSvg));
            Check(show != null, "un dessin plus riche (dégradé radial, découpe arrondie, symboles, tirets, opacité, texte) se dessine");
            SaveShot("svg-dessin.png", show);
            // Un fichier hostile : une entité externe n'est jamais suivie, et rien ne lève.
            var hostile = Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><!DOCTYPE svg [<!ENTITY x SYSTEM \"file:///c:/windows/win.ini\">]><svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"><text>&x;</text><use href=\"#a\" id=\"a\"/></svg>");
            var threw = false;
            try { using (var bitmap = SvgImage.Render(hostile, 20)) { } }
            catch (Exception) { threw = true; }
            Check(!threw, "un SVG hostile (entité externe, « use » qui se cite) ne fait rien lever et ne lit rien ailleurs");

            // ------------------------------------------------ HEIC, AVIF
            var fake = new byte[64];
            Encoding.ASCII.GetBytes("ftypheic").CopyTo(fake, 4);
            fake[3] = 24;
            var fakeAvif = (byte[])fake.Clone();
            Encoding.ASCII.GetBytes("avif").CopyTo(fakeAvif, 8);
            Check(HeifImage.IsHeif(fake) && !HeifImage.IsAvif(fake) && HeifImage.IsAvif(fakeAvif) && ClipboardImages.Sniff(fake) == ".heic" && ClipboardImages.Sniff(fakeAvif) == ".avif" && !HeifImage.IsHeif(svg),
                "un HEIC et un AVIF se reconnaissent à leur en-tête");
            var advice = ImageImport.UnreadableAdvice(fake);
            Check(ImageImport.Keep(fake, ".heic") == null && advice != null && advice.Contains("HEIC") && ImageImport.UnreadableAdvice(fakeAvif).Contains("AVIF"),
                "un fichier qui ne se décode pas est refusé, avec quoi installer : « " + advice + " »");
            var sample = Environment.GetEnvironmentVariable("MARABOOK_PROBE_HEIF");
            if (!string.IsNullOrEmpty(sample) && File.Exists(sample))
            {
                var bytes = File.ReadAllBytes(sample);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var readable = ImageImport.UnreadableAdvice(bytes) == null;
                var keptPhoto = ImageImport.Keep(bytes, Path.GetExtension(sample));
                watch.Stop();
                Check(readable && keptPhoto != null && keptPhoto.Extension == ".png" && keptPhoto.Width > 0 && keptPhoto.Height > 0 && ClipboardImages.Sniff(keptPhoto.Bytes) == ".png",
                    "un vrai " + (HeifImage.IsAvif(bytes) ? "AVIF" : "HEIC") + " entre dans un écrit en PNG sans perte : " + (keptPhoto == null ? "illisible" : keptPhoto.Width + " × " + keptPhoto.Height + " px, " + keptPhoto.Bytes.Length / 1024 + " Ko, " + watch.ElapsedMilliseconds + " ms"));
                if (keptPhoto != null) SaveShot("heif-decode.png", keptPhoto.Bytes);
                var small = ImageImport.Optimize(bytes, Path.GetExtension(sample));
                Check(small.Changed && (small.Extension == ".jpg" || small.Extension == ".png") && Math.Max(small.Width, small.Height) <= ImageImport.MaxSide, "…et dans une fiche, optimisé comme les autres (" + small.Extension + ", " + small.Width + " × " + small.Height + ")");
            }
            else Console.WriteLine("   (MARABOOK_PROBE_HEIF absent : le décodage réel d'un HEIC / AVIF n'est pas joué)");

            // ------------------------------------------------ A9 : le profil suit l'image
            byte[] adobeJpeg;
            using (var space = SKColorSpace.CreateRgb(SKColorSpaceTransferFn.TwoDotTwo, SKColorSpaceXyz.AdobeRgb))
            using (var bitmap = new SKBitmap(new SKImageInfo(60, 40, SKColorType.Rgba8888, SKAlphaType.Opaque, space)))
            {
                bitmap.Erase(new SKColor(200, 50, 50));
                using (var image = SKImage.FromBitmap(bitmap))
                using (var data = image.Encode(SKEncodedImageFormat.Jpeg, 95))
                    adobeJpeg = data.ToArray();
            }
            var profile = ImageProfile.Describe(ImageProfile.Read(adobeJpeg));
            Check(profile != null && profile.Space == IccInfo.Rgb && !profile.IsSrgb, "un JPEG en Adobe RVB porte son profil, que Marabook lit (" + (profile == null ? "aucun" : profile.Name) + ")");
            var turnedAdobe = ImageImport.Apply(adobeJpeg, ".jpg", 1, SKRectI.Empty, true);
            var after = turnedAdobe == null ? null : ImageProfile.Describe(ImageProfile.Read(turnedAdobe.Bytes));
            Check(turnedAdobe != null && turnedAdobe.Width == 40 && turnedAdobe.Height == 60 && after != null && !after.IsSrgb, "pivoté à l'import, il GARDE son profil : ses couleurs ne sont pas relues comme du sRVB");
            rgb = Platform.Images.ToRgb24Alpha(adobeJpeg, 0, out w, out h, out alpha);
            // Le rouge (200, 50, 50) du sRVB a été rangé en Adobe RVB : (172, 54, 54) dans le fichier. Lu sans son profil, il resterait terne.
            Check(rgb != null && Math.Abs(rgb[0] - 200) <= 3 && Math.Abs(rgb[1] - 50) <= 4 && Math.Abs(rgb[2] - 50) <= 4, "décodé pour le PDF, il est converti en sRVB par son profil : (172, 54, 54) dans le fichier redevient (" + (rgb == null ? "-" : rgb[0] + ", " + rgb[1] + ", " + rgb[2]) + ")");
            var said = MainWindow.ImageColorsText(new SelectedImageInfo { Bytes = adobeJpeg });
            Check(said.Length > 0 && said.Contains("RVB") && MainWindow.ImageColorsText(new SelectedImageInfo { Bytes = ImageImport.Synthetic(40, 30, false, false) }).Length == 0,
                "le panneau le dit, et se tait pour une image en sRVB : « " + said + " »");

            // ------------------------------------------------ A8 : les encres d'origine
            var inkTiff = ProbeInkTiff(40, 30);
            var keptInk = ImageImport.Keep(inkTiff, ".tif");
            Check(keptInk != null && keptInk.Extension == ".png" && ReferenceEquals(keptInk.Original, inkTiff) && keptInk.OriginalExtension == ".tif",
                "un TIFF CMJN entre en PNG pour l'écran, et garde son fichier d'origine pour l'imprimeur");
            var turnedInk = ImageImport.Apply(inkTiff, ".tif", 1, SKRectI.Empty, true);
            Check(turnedInk != null && turnedInk.Original == null && ImageImport.Keep(ProbeTiff(40, 30, 1), ".tif").Original == null && ImageImport.Optimize(inkTiff, ".tif").Original == null,
                "…sauf pivoté ou recadré (ses encres ne correspondraient plus), en RVB, ou dans une fiche");
            Check(MainWindow.ImageColorsText(new SelectedImageInfo { Bytes = keptInk == null ? null : keptInk.Bytes, HasPrintOriginal = true }).Contains("CMJN"), "le panneau dit que les encres d'origine sont gardées");
        }
    }
}
