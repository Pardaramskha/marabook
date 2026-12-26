using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Marabook.Exchange;
using Marabook.Model;
using Marabook.Print;

namespace Marabook.Tests
{
    /// <summary>C101 — le chantier des images, lot A (05/12/2026) : le socle
    /// de qualité. Les ppp effectifs et le standard de 300 ppp ; le magasin
    /// dédoublonné par contenu ; les en-têtes JPEG (composantes, marqueur
    /// Adobe, orientation EXIF), WebP et TIFF ; le décodeur TIFF (sans
    /// compression, LZW avec prédicteur, PackBits, Deflate 16 bits, CMJN) ;
    /// la séparation CMJN par le profil ICC livré ; le PDF — JPEG écrit tel
    /// quel, masque doux, gris sur le noir seul, rééchantillonnage au-delà de
    /// 450 ppp, une image posée deux fois incorporée une fois à sa plus
    /// grande taille ; l'alerte d'avant export sous 300 ppp.</summary>
    public static class ImagesLotATests
    {
        public static void Run(Harness t)
        {
            t.Suite("C101 — images, lot A : 300 ppp, originaux gardés, TIFF, ICC, PDF (05/12)");
            Quality(t);
            Dedupe(t);
            Headers(t);
            TiffFiles(t);
            Separation(t);
            Pdf(t);
            ExportAlert(t);
            MeasureOpening();
        }

        /// <summary>MARABOOK_MESURE_IMAGES=« 480 » : le temps d'ouverture d'un projet qui porte
        /// ce poids d'images (en Mo, par images de 8 Mo), pour chiffrer le coût des images à l'ouverture.</summary>
        private static void MeasureOpening()
        {
            int megabytes;
            if (!int.TryParse(Environment.GetEnvironmentVariable("MARABOOK_MESURE_IMAGES") ?? "", out megabytes) || megabytes <= 0) return;
            var dir = Path.Combine(Path.GetTempPath(), "marabook-mesure-images-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var project = Project.CreateNew();
                var text = project.Category(Project.KeyWritings).Children[0];
                text.Document = TextDocument.FromPlainText("Images :");
                var random = new Random(7);
                for (var i = 0; i < megabytes / 8; i++)
                {
                    var bytes = new byte[8 * 1024 * 1024];
                    random.NextBytes(bytes);
                    text.Document.Paragraphs[0].Runs.Add(new TextRun { ImageId = project.AddImage(bytes, ".jpg") });
                }
                var path = Path.Combine(dir, "lourd.plot");
                var watch = System.Diagnostics.Stopwatch.StartNew();
                Marabook.Persistence.PlotFile.Save(project, path);
                var saved = watch.ElapsedMilliseconds;
                watch.Restart();
                var back = Marabook.Persistence.PlotFile.Load(path, new List<string>());
                var loaded = watch.ElapsedMilliseconds;
                watch.Restart();
                Marabook.Persistence.PlotFile.Save(back, path);
                var resaved = watch.ElapsedMilliseconds;
                Console.WriteLine("  mesure : projet de " + megabytes + " Mo d'images (" + back.Images.Count + " images) — premier enregistrement " + saved + " ms, ouverture " + loaded + " ms, réenregistrement " + resaved + " ms");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        // ------------------------------------------------------------ 300 ppp

        private static void Quality(Harness t)
        {
            // 3 000 px sur 10 pouces de papier (960 px d'écran) : 300 ppp pile.
            t.Check(Math.Abs(ImageQuality.EffectivePpi(3000, 960) - 300) < 0.001, "3 000 px sur 10 pouces : 300 ppp");
            t.Equal(ImageQuality.Good, ImageQuality.Level(300), "300 ppp : au standard");
            t.Equal(ImageQuality.Good, ImageQuality.Level(299.6), "299,6 ppp se lit 300 : au standard");
            t.Equal(ImageQuality.Under, ImageQuality.Level(220), "220 ppp : sous le standard");
            t.Equal(ImageQuality.Under, ImageQuality.Level(150), "150 ppp : encore « sous le standard »");
            t.Equal(ImageQuality.Low, ImageQuality.Level(149), "149 ppp : basse définition");
            t.Equal(ImageQuality.Good, ImageQuality.Level(0), "résolution inconnue : rien à reprocher");
            t.Check(Math.Abs(ImageQuality.MaxWidthPxAtPrint(3000) - 960) < 0.001, "3 000 px tiennent 300 ppp jusqu'à 960 px d'écran (25,4 cm)");
            t.Equal("312 ppp", ImageQuality.PpiLabel(311.7), "l'étiquette arrondit au ppp");
            t.Check(ImageQuality.Verdict(120).Contains("basse définition") && ImageQuality.Verdict(200).Contains("300 ppp") && ImageQuality.Verdict(400) == "qualité d'impression", "le verdict en clair");
            // Sans taille posée : les pixels, réduits à la zone de texte ; en placement libre, à la page.
            t.Check(Math.Abs(ImageQuality.EstimatedWidthPx(null, 3000, 2000, 500, 700, 800, 1100) - 500) < 0.001, "taille estimée : réduite à la zone de texte");
            t.Check(Math.Abs(ImageQuality.EstimatedWidthPx(new ImageLayout { Free = true }, 3000, 2000, 500, 700, 800, 1100) - 800) < 0.001, "…à la page en placement libre");
            t.Check(Math.Abs(ImageQuality.EstimatedWidthPx(new ImageLayout { Width = 240, Height = 160 }, 3000, 2000, 500, 700, 800, 1100) - 240) < 0.001, "…ou la taille que l'auteur a posée");
            double w, h;
            ImageLayout.NaturalSize(new ImageLayout(), 0, 0, out w, out h);
            t.Check(w == 120 && h == 80, "illisible : le cadre de substitution, comme avant");
        }

        // ------------------------------------------------------------ dédoublonnage

        private static void Dedupe(Harness t)
        {
            var project = Project.CreateNew();
            var bytes = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
            var first = project.AddImage(bytes, ".png");
            var again = project.AddImage(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, ".PNG");
            t.Check(first == again && project.Images.Count == 1, "les mêmes octets ne sont stockés qu'une fois (l'extension sans égard à la casse)");
            var other = project.AddImage(new byte[] { 1, 2, 3, 4, 5, 6, 7, 9 }, ".png");
            t.Check(other != first && project.Images.Count == 2, "un octet de différence : une autre image");
            var typed = project.AddImage(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, ".jpg");
            t.Check(typed != first && project.Images.Count == 3, "une autre extension : une autre image");
            t.Check(project.FindSameImage(null, ".png") == null && project.FindSameImage(new byte[0], ".png") == null, "rien ne se dédoublonne sur du vide");
        }

        // ------------------------------------------------------------ en-têtes

        /// <summary>Un JPEG réduit à ses en-têtes : assez pour le cœur, qui ne décode jamais.</summary>
        internal static byte[] Jpeg(int width, int height, int components, bool adobe, int orientation, byte sof = 0xC0, byte precision = 8)
        {
            var s = new MemoryStream();
            s.Write(new byte[] { 0xFF, 0xD8 }, 0, 2);
            if (orientation > 0)
            {
                var exif = new byte[]
                {
                    0xFF, 0xE1, 0x00, 0x22, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0,
                    (byte)'I', (byte)'I', 0x2A, 0x00, 0x08, 0x00, 0x00, 0x00,
                    0x01, 0x00,
                    0x12, 0x01, 0x03, 0x00, 0x01, 0x00, 0x00, 0x00, (byte)orientation, 0x00, 0x00, 0x00,
                    0x00, 0x00, 0x00, 0x00
                };
                s.Write(exif, 0, exif.Length);
            }
            if (adobe)
            {
                var marker = new byte[] { 0xFF, 0xEE, 0x00, 0x0E, (byte)'A', (byte)'d', (byte)'o', (byte)'b', (byte)'e', 0x00, 0x64, 0x00, 0x00, 0x00, 0x00, 0x02 };
                s.Write(marker, 0, marker.Length);
            }
            var length = 8 + 3 * components;
            s.Write(new byte[] { 0xFF, sof, (byte)(length >> 8), (byte)length, precision, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, (byte)components }, 0, 10);
            for (var c = 0; c < components; c++) s.Write(new byte[] { (byte)(c + 1), 0x11, 0x00 }, 0, 3);
            s.Write(new byte[] { 0xFF, 0xD9 }, 0, 2);
            return s.ToArray();
        }

        private static byte[] Riff(string chunk, byte[] payload)
        {
            var s = new MemoryStream();
            var ascii = Encoding.ASCII;
            s.Write(ascii.GetBytes("RIFF"), 0, 4);
            s.Write(BitConverter.GetBytes(payload.Length + 12), 0, 4);
            s.Write(ascii.GetBytes("WEBP"), 0, 4);
            s.Write(ascii.GetBytes(chunk), 0, 4);
            s.Write(BitConverter.GetBytes(payload.Length), 0, 4);
            s.Write(payload, 0, payload.Length);
            return s.ToArray();
        }

        private static void Headers(Harness t)
        {
            var plain = ImageHeader.ReadJpeg(Jpeg(640, 480, 3, false, 0));
            t.Check(plain != null && plain.Width == 640 && plain.Height == 480 && plain.Components == 3 && plain.Precision == 8 && plain.PdfReady && plain.QuarterTurns == 0,
                "un JPEG ordinaire : dimensions, trois composantes, prêt pour le PDF");
            var cmyk = ImageHeader.ReadJpeg(Jpeg(100, 50, 4, true, 0));
            t.Check(cmyk != null && cmyk.Components == 4 && cmyk.Adobe && cmyk.AdobeTransform == 2 && cmyk.PdfReady, "un JPEG CMJN d'Adobe : quatre composantes, marqueur lu");
            var turned = ImageHeader.ReadJpeg(Jpeg(4000, 3000, 3, false, 6));
            t.Check(turned != null && turned.Orientation == 6 && turned.QuarterTurns == 1 && turned.Width == 4000, "orientation EXIF 6 : un quart de tour à droite pour le redresser");
            t.Equal(2, ImageHeader.ReadJpeg(Jpeg(10, 10, 3, false, 3)).QuarterTurns, "orientation 3 : un demi-tour");
            t.Equal(3, ImageHeader.ReadJpeg(Jpeg(10, 10, 3, false, 8)).QuarterTurns, "orientation 8 : trois quarts de tour");
            t.Check(!ImageHeader.ReadJpeg(Jpeg(10, 10, 3, false, 0, 0xC3)).PdfReady, "un JPEG sans perte (SOF3) n'entre pas tel quel dans un PDF");
            t.Check(!ImageHeader.ReadJpeg(Jpeg(10, 10, 3, false, 0, 0xC0, 12)).PdfReady, "…ni un JPEG de 12 bits");
            t.Check(ImageHeader.ReadJpeg(Jpeg(10, 10, 1, false, 0, 0xC2)).PdfReady, "un JPEG progressif en gris, si");
            t.Check(ImageHeader.ReadJpeg(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }) == null && ImageHeader.ReadJpeg(null) == null, "ce qui n'est pas un JPEG rend null");

            int w, h;
            var extended = new byte[10];
            extended[4] = 0xFF; extended[5] = 0x03; extended[6] = 0x00; // 1 024 − 1
            extended[7] = 0xFF; extended[8] = 0x02; extended[9] = 0x00; // 768 − 1
            t.Check(ImageHeader.TryReadSize(Riff("VP8X", Pad(extended, 14)), out w, out h) && w == 1024 && h == 768, "WebP étendu (VP8X) : " + w + " × " + h);
            var bits = (uint)(799 | (599 << 14));
            var lossless = new byte[] { 0x2F, (byte)bits, (byte)(bits >> 8), (byte)(bits >> 16), (byte)(bits >> 24) };
            t.Check(ImageHeader.TryReadSize(Riff("VP8L", Pad(lossless, 14)), out w, out h) && w == 800 && h == 600, "WebP sans perte (VP8L) : " + w + " × " + h);
            var lossy = new byte[] { 0, 0, 0, 0x9D, 0x01, 0x2A, 0x40, 0x01, 0xF0, 0x00 };
            t.Check(ImageHeader.TryReadSize(Riff("VP8 ", Pad(lossy, 14)), out w, out h) && w == 320 && h == 240, "WebP avec perte (VP8) : " + w + " × " + h);
            t.Check(Array.IndexOf(ImportedImages.Supported, ".webp") >= 0 && Array.IndexOf(ImportedImages.Supported, ".tif") >= 0, "WebP et TIFF sont des formats pris en charge");
            t.Check(Array.IndexOf(ImportedImages.Patterns(), "*.webp") >= 0 && ImportedImages.MaxBytes == 150L * 1024 * 1024, "le filtre des sélecteurs et le plafond de 150 Mo");
        }

        private static byte[] Pad(byte[] bytes, int length)
        {
            var padded = new byte[Math.Max(length, bytes.Length)];
            Buffer.BlockCopy(bytes, 0, padded, 0, bytes.Length);
            return padded;
        }

        // ------------------------------------------------------------ TIFF

        /// <summary>Un TIFF d'une seule bande, petit-boutiste.</summary>
        internal static byte[] TiffFile(int width, int height, int[] bitsPerSample, int compression, int photometric, byte[] strip, int predictor = 1, int extraSample = -1, byte[] icc = null)
        {
            var entries = new List<KeyValuePair<int, int[]>>();
            Action<int, int[]> add = delegate(int tag, int[] values) { entries.Add(new KeyValuePair<int, int[]>(tag, values)); };
            add(256, new[] { width });
            add(257, new[] { height });
            add(258, bitsPerSample);
            add(259, new[] { compression });
            add(262, new[] { photometric });
            add(273, new[] { 0 }); // l'adresse de la bande, posée plus bas
            add(277, new[] { bitsPerSample.Length });
            add(278, new[] { height });
            add(279, new[] { strip.Length });
            if (predictor != 1) add(317, new[] { predictor });
            if (extraSample >= 0) add(338, new[] { extraSample });
            if (icc != null) add(34675, new int[0]); // le profil ICC : des octets, rangés après le répertoire
            var ifdSize = 2 + 12 * entries.Count + 4;
            var extraAt = 8 + ifdSize;
            var extra = new MemoryStream();
            var s = new MemoryStream();
            var w = new BinaryWriter(s);
            w.Write((byte)'I'); w.Write((byte)'I'); w.Write((short)42); w.Write(8);
            w.Write((short)entries.Count);
            var stripEntryValueAt = -1L;
            foreach (var entry in entries)
            {
                var isLong = entry.Key == 256 || entry.Key == 257 || entry.Key == 273 || entry.Key == 279;
                w.Write((short)entry.Key);
                if (entry.Key == 34675)
                {
                    w.Write((short)7);
                    w.Write(icc.Length);
                    w.Write(extraAt + (int)extra.Length);
                    extra.Write(icc, 0, icc.Length);
                    continue;
                }
                w.Write((short)(isLong ? 4 : 3));
                w.Write(entry.Value.Length);
                if (entry.Key == 273) stripEntryValueAt = s.Position;
                if (isLong) w.Write(entry.Value[0]);
                else if (entry.Value.Length <= 2)
                {
                    w.Write((short)entry.Value[0]);
                    w.Write((short)(entry.Value.Length > 1 ? entry.Value[1] : 0));
                }
                else
                {
                    w.Write(extraAt + (int)extra.Length);
                    foreach (var value in entry.Value) extra.Write(BitConverter.GetBytes((short)value), 0, 2);
                }
            }
            w.Write(0);
            w.Write(extra.ToArray());
            var stripAt = (int)s.Position;
            w.Write(strip);
            w.Flush();
            var bytes = s.ToArray();
            BitConverter.GetBytes(stripAt).CopyTo(bytes, (int)stripEntryValueAt);
            return bytes;
        }

        /// <summary>Le LZW du TIFF, côté écriture (pour l'essai) : codes de 9 à
        /// 12 bits, bit fort d'abord, table vidée avant de déborder.</summary>
        private static byte[] LzwEncode(byte[] data)
        {
            var output = new MemoryStream();
            long buffer = 0;
            var held = 0;
            var width = 9;
            Action<int> emit = delegate(int code)
            {
                buffer = (buffer << width) | (uint)code;
                held += width;
                while (held >= 8) { output.WriteByte((byte)(buffer >> (held - 8))); held -= 8; }
            };
            var table = new Dictionary<string, int>();
            var next = 258;
            emit(256);
            var current = "";
            foreach (var value in data)
            {
                var extended = current + (char)value;
                if (extended.Length == 1 || table.ContainsKey(extended)) { current = extended; continue; }
                emit(current.Length == 1 ? current[0] : table[current]);
                table[extended] = next++;
                if (next == 4094)
                {
                    emit(256);
                    table.Clear();
                    next = 258;
                    width = 9;
                }
                else if (next > 2047) width = 12;
                else if (next > 1023) width = 11;
                else if (next > 511) width = 10;
                current = ((char)value).ToString();
            }
            if (current.Length > 0) emit(current.Length == 1 ? current[0] : table[current]);
            emit(257);
            if (held > 0) output.WriteByte((byte)(buffer << (8 - held)));
            return output.ToArray();
        }

        internal static byte[] ZlibOf(byte[] data)
        {
            using (var buffer = new MemoryStream())
            {
                buffer.WriteByte(0x78);
                buffer.WriteByte(0x9C);
                using (var deflate = new DeflateStream(buffer, CompressionMode.Compress, true)) deflate.Write(data, 0, data.Length);
                buffer.Write(new byte[4], 0, 4); // la somme de contrôle, que le décodeur ne lit pas
                return buffer.ToArray();
            }
        }

        private static void TiffFiles(Harness t)
        {
            // Sans compression, RVB 8 bits, 2 × 2 : rouge, vert / bleu, blanc.
            var raw = new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 255 };
            var plain = TiffFile(2, 2, new[] { 8, 8, 8 }, 1, 2, raw);
            int w, h;
            t.Check(Tiff.IsTiff(plain) && ImageHeader.TryReadSize(plain, out w, out h) && w == 2 && h == 2, "l'en-tête d'un TIFF donne ses dimensions");
            var image = Tiff.Decode(plain);
            t.Check(image != null && image.Width == 2 && image.Height == 2 && !image.HasAlpha, "TIFF sans compression : décodé");
            t.Check(image != null && Pixel(image, 0) == "255,0,0,255" && Pixel(image, 1) == "0,255,0,255" && Pixel(image, 2) == "0,0,255,255" && Pixel(image, 3) == "255,255,255,255",
                "…ses quatre pixels sont les bons");

            // LZW avec prédicteur horizontal, 64 × 64 : assez de codes pour passer de 9 à 12 bits et vider la table.
            const int side = 64;
            var pixels = new byte[side * side * 3];
            uint seed = 12345;
            for (var i = 0; i < pixels.Length; i++)
            {
                seed = seed * 1103515245 + 12345;
                pixels[i] = (byte)((i / 3 % side) * 3 + ((seed >> 16) & 0x1F)); // un dégradé bruité : ni trivial, ni aléatoire
            }
            var differenced = (byte[])pixels.Clone();
            for (var y = 0; y < side; y++)
                for (var x = side * 3 - 1; x >= 3; x--)
                    differenced[y * side * 3 + x] = (byte)(differenced[y * side * 3 + x] - differenced[y * side * 3 + x - 3]);
            var lzw = Tiff.Decode(TiffFile(side, side, new[] { 8, 8, 8 }, 5, 2, LzwEncode(differenced), 2));
            var same = lzw != null;
            for (var i = 0; same && i < side * side; i++)
                if (lzw.Rgba[i * 4] != pixels[i * 3] || lzw.Rgba[i * 4 + 1] != pixels[i * 3 + 1] || lzw.Rgba[i * 4 + 2] != pixels[i * 3 + 2]) same = false;
            t.Check(same, "TIFF LZW avec prédicteur : les 4 096 pixels reviennent à l'identique");
            var lzwPlain = Tiff.Decode(TiffFile(side, side, new[] { 8, 8, 8 }, 5, 2, LzwEncode(pixels)));
            same = lzwPlain != null;
            for (var i = 0; same && i < side * side; i++)
                if (lzwPlain.Rgba[i * 4] != pixels[i * 3] || lzwPlain.Rgba[i * 4 + 2] != pixels[i * 3 + 2]) same = false;
            t.Check(same, "TIFF LZW sans prédicteur : identique aussi (la table se vide et repart)");

            // PackBits, gris 8 bits, 4 × 1 : une répétition puis un littéral.
            var packed = new byte[] { 0xFE, 0x40, 0x00, 0xC8 }; // −2 : trois fois 64 ; 0 : un octet, 200
            var gray = Tiff.Decode(TiffFile(4, 1, new[] { 8 }, 32773, 1, packed));
            t.Check(gray != null && Pixel(gray, 0) == "64,64,64,255" && Pixel(gray, 2) == "64,64,64,255" && Pixel(gray, 3) == "200,200,200,255", "TIFF PackBits en gris");
            var inverted = Tiff.Decode(TiffFile(4, 1, new[] { 8 }, 32773, 0, packed));
            t.Check(inverted != null && Pixel(inverted, 0) == "191,191,191,255", "« le blanc vaut zéro » : les gris sont inversés");

            // Deflate, RVBA 16 bits, alpha non prémultiplié : l'octet fort de chaque composante.
            var deep = new byte[] { 0x00, 0xFF, 0x00, 0x80, 0x00, 0x00, 0x00, 0x40 }; // R = FF00, V = 8000, B = 0000, A = 4000
            var sixteen = Tiff.Decode(TiffFile(1, 1, new[] { 16, 16, 16, 16 }, 8, 2, ZlibOf(deep), 1, 2));
            t.Check(sixteen != null && sixteen.Was16Bit && sixteen.HasAlpha && Pixel(sixteen, 0) == "255,128,0,64", "TIFF Deflate 16 bits avec alpha : ramené à 8 bits (" + (sixteen == null ? "-" : Pixel(sixteen, 0)) + ")");

            // CMJN : pas d'encre = blanc ; magenta + jaune = rouge ; noir seul = noir.
            var inks = new byte[] { 0, 0, 0, 0, 0, 255, 255, 0, 0, 0, 0, 255 };
            var cmyk = Tiff.Decode(TiffFile(3, 1, new[] { 8, 8, 8, 8 }, 1, 5, inks));
            t.Check(cmyk != null && cmyk.WasCmyk && Pixel(cmyk, 0) == "255,255,255,255" && Pixel(cmyk, 1) == "255,0,0,255" && Pixel(cmyk, 2) == "0,0,0,255", "TIFF CMJN : converti pour l'écran");

            // Ce qui n'est pas lu rend null, sans lever.
            t.Check(Tiff.Decode(TiffFile(2, 2, new[] { 8, 8, 8 }, 7, 2, raw)) == null, "un TIFF à compression JPEG n'est pas lu : null");
            t.Check(Tiff.Decode(TiffFile(8, 1, new[] { 1 }, 1, 1, new byte[] { 0xAA })) == null, "…ni une image au trait en 1 bit");
            t.Check(Tiff.Decode(new byte[] { 1, 2, 3 }) == null && Tiff.Decode(null) == null, "…ni ce qui n'est pas un TIFF");
            var truncated = new byte[plain.Length - 6];
            Buffer.BlockCopy(plain, 0, truncated, 0, truncated.Length);
            t.Check(Tiff.Decode(truncated) == null, "un TIFF tronqué rend null");
        }

        private static string Pixel(TiffImage image, int index)
        {
            return image.Rgba[index * 4] + "," + image.Rgba[index * 4 + 1] + "," + image.Rgba[index * 4 + 2] + "," + image.Rgba[index * 4 + 3];
        }

        // ------------------------------------------------------------ séparation ICC

        private static void Separation(Harness t)
        {
            var profile = IccProfiles.Embedded();
            t.Check(profile != null, "le profil ISO Coated v2 est livré");
            if (profile == null) return;
            var separation = IccCmyk.For(profile.Bytes);
            t.Check(separation != null, "sa table B2A se lit : la séparation ICC est disponible");
            if (separation == null) return;
            t.Check(ReferenceEquals(separation, IccCmyk.For(profile.Bytes)), "le convertisseur d'un profil est bâti une fois");
            t.Check(IccCmyk.For(null) == null && IccCmyk.For(new byte[200]) == null, "sans profil CMJN, pas de convertisseur (la formule prend le relais)");

            double l, a, b;
            IccCmyk.SrgbToLab(1, 1, 1, out l, out a, out b);
            t.Check(Math.Abs(l - 100) < 0.01 && Math.Abs(a) < 0.01 && Math.Abs(b) < 0.01, "le blanc sRVB vaut Lab 100, 0, 0");
            IccCmyk.SrgbToLab(1, 0, 0, out l, out a, out b);
            t.Check(Math.Abs(l - 54.29) < 0.5 && Math.Abs(a - 80.8) < 1 && Math.Abs(b - 69.9) < 1, "le rouge sRVB vaut Lab 54, 81, 70 sous D50 (" + l.ToString("0.0") + ", " + a.ToString("0.0") + ", " + b.ToString("0.0") + ")");

            var ink = new byte[4];
            separation.Convert(255, 255, 255, ink, 0);
            t.Check(ink[0] <= 3 && ink[1] <= 3 && ink[2] <= 3 && ink[3] <= 3, "le blanc : pas d'encre (" + Inks(ink) + ")");
            separation.Convert(0, 0, 0, ink, 0);
            var total = ink[0] + ink[1] + ink[2] + ink[3];
            t.Check(ink[3] >= 200 && total <= 3.5 * 255 && total >= 2.4 * 255, "le noir : un noir soutenu, sous l'encrage total de la condition (" + Inks(ink) + ", " + (total * 100 / 255) + " %)");
            separation.Convert(255, 0, 0, ink, 0);
            t.Check(ink[0] <= 40 && ink[1] >= 200 && ink[2] >= 200 && ink[3] <= 40, "le rouge : magenta et jaune (" + Inks(ink) + ")");
            separation.Convert(0, 0, 255, ink, 0);
            t.Check(ink[0] >= 200 && ink[1] >= 170 && ink[2] <= 60, "le bleu : cyan et magenta (" + Inks(ink) + ")");
            separation.Convert(128, 128, 128, ink, 0);
            t.Check(ink[0] > 40 && ink[0] < 190 && Math.Abs(ink[1] - ink[2]) < 40 && ink[3] < 160, "un gris moyen : des encres mesurées, pas un aplat (" + Inks(ink) + ")");

            var pixels = separation.Convert(new byte[] { 255, 255, 255, 255, 0, 0, 255, 0, 0, 10, 20, 30 });
            t.Check(pixels.Length == 16 && pixels[4] == pixels[8] && pixels[5] == pixels[9] && pixels[6] == pixels[10] && pixels[7] == pixels[11], "des pixels RVB vers des pixels CMJN, quatre octets chacun (deux rouges voisins : mêmes encres)");
        }

        private static string Inks(byte[] ink)
        {
            return "C " + ink[0] * 100 / 255 + " M " + ink[1] * 100 / 255 + " J " + ink[2] * 100 / 255 + " N " + ink[3] * 100 / 255;
        }

        // ------------------------------------------------------------ PDF

        /// <summary>Un codec d'essai : il rend les pixels qu'on lui donne, et retient ce qu'on lui a demandé.</summary>
        internal sealed class FakeCodec : IImageCodec
        {
            public int PixelWidth = 2, PixelHeight = 2;
            public byte[] Rgb, Alpha;
            public double LastMaxWidth = -1;
            public int Decodes;

            public bool TryGetSize(byte[] bytes, out int width, out int height)
            {
                if (ImageHeader.TryReadSize(bytes, out width, out height) && height > 0) return true;
                width = PixelWidth;
                height = PixelHeight;
                return true;
            }

            public byte[] ToRgb24(byte[] bytes, double maxWidthPx, out int width, out int height) { width = 0; height = 0; return null; }
            public byte[] ToPng(byte[] bytes) { return null; }
            public byte[] Optimize(byte[] bytes, string extension, out string newExtension) { newExtension = extension; return bytes; }
            public byte[] Faithful(byte[] bytes, string extension, out string newExtension) { newExtension = extension; return bytes; }

            public byte[] ToRgb24Alpha(byte[] bytes, double maxWidthPx, out int width, out int height, out byte[] alpha)
            {
                LastMaxWidth = maxWidthPx;
                Decodes++;
                width = 2;
                height = 2;
                alpha = Alpha == null ? null : (byte[])Alpha.Clone();
                return (byte[])Rgb.Clone();
            }
        }

        internal static string BuildPdf(Project project, PdfExportOptions options, params TextRun[] images)
        {
            var document = new TextDocument();
            foreach (var image in images)
            {
                var paragraph = new TextParagraph();
                paragraph.Runs.Add(new TextRun { Text = "Une ligne. " });
                paragraph.Runs.Add(image);
                document.Paragraphs.Add(paragraph);
            }
            var engine = new CompositionEngine(document, StyleSheet.CreateDefault(), new PageSetup(), project, true, new StubGlyphMetrics());
            engine.ComposeAll();
            return Encoding.GetEncoding(28591).GetString(PdfWriter.Build(new[] { new PdfPart { Composition = engine.Current } }, options));
        }

        internal static TextRun Run(string id, double width, double height)
        {
            return new TextRun { ImageId = id, Image = new ImageLayout { Width = width, Height = height } };
        }

        internal static int CountOf(string text, string what)
        {
            var count = 0;
            for (var i = text.IndexOf(what, StringComparison.Ordinal); i >= 0; i = text.IndexOf(what, i + what.Length, StringComparison.Ordinal)) count++;
            return count;
        }

        private static void Pdf(Harness t)
        {
            var saved = Platform.Images;
            var codec = new FakeCodec { Rgb = new byte[] { 200, 10, 10, 10, 200, 10, 10, 10, 200, 90, 90, 90 } };
            Platform.Images = codec;
            try
            {
                var icc = IccProfiles.Embedded();
                var rgb = new PdfExportOptions();
                var cmyk = new PdfExportOptions { Cmyk = true, IccProfile = icc == null ? null : icc.Bytes };
                var pdfx = new PdfExportOptions { Cmyk = true, PdfX = true, Title = "Essai", IccProfile = icc == null ? null : icc.Bytes };

                // — Un JPEG entre tel quel.
                var project = Project.CreateNew();
                var photo = Jpeg(600, 400, 3, false, 0);
                var photoId = project.AddImage(photo, ".jpg");
                var pdf = BuildPdf(project, rgb, Run(photoId, 150, 100));
                t.Check(pdf.Contains("/Subtype /Image /Width 600 /Height 400 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length " + photo.Length),
                    "un JPEG entre TEL QUEL dans le PDF : DCTDecode, à ses 600 × 400 pixels, ses octets comptés");
                t.Check(pdf.Contains(Encoding.GetEncoding(28591).GetString(photo)) && codec.Decodes == 0, "…ses octets sont ceux du fichier, et rien n'a été décodé");
                t.Check(pdf.Contains("/ProcSet [/PDF /Text /ImageB /ImageC]"), "le fichier déclare ses images, grises comprises");

                var grayId = project.AddImage(Jpeg(300, 200, 1, false, 0), ".jpg");
                t.Check(BuildPdf(project, cmyk, Run(grayId, 150, 100)).Contains("/Width 300 /Height 200 /ColorSpace /DeviceGray /BitsPerComponent 8 /Filter /DCTDecode"),
                    "un JPEG en gris reste en gris dans un PDF CMJN : le noir seul");
                var inkId = project.AddImage(Jpeg(300, 200, 4, true, 0), ".jpg");
                t.Check(BuildPdf(project, pdfx, Run(inkId, 150, 100)).Contains("/ColorSpace /DeviceCMYK /BitsPerComponent 8 /Decode [1 0 1 0 1 0 1 0] /Filter /DCTDecode"),
                    "un JPEG CMJN d'Adobe entre tel quel, ses encres remises à l'endroit");
                // Un JPEG RVB dans un PDF CMJN : il faut le séparer — décodé, puis écrit sans perte.
                var before = codec.Decodes;
                var separated = BuildPdf(project, cmyk, Run(photoId, 150, 100));
                t.Check(codec.Decodes == before + 1 && !separated.Contains("/DCTDecode") && separated.Contains("/Width 2 /Height 2 /ColorSpace /DeviceCMYK /BitsPerComponent 8 /Filter /FlateDecode"),
                    "un JPEG RVB dans un PDF CMJN est décodé et séparé");

                // — Une image à transparence : masque doux en RVB, aplatie en PDF/X.
                var drawing = new byte[] { 9, 9, 9, 9, 1 };
                var drawingId = project.AddImage(drawing, ".png");
                codec.Alpha = new byte[] { 255, 128, 0, 255 };
                var soft = BuildPdf(project, rgb, Run(drawingId, 100, 100));
                t.Check(soft.Contains("/ColorSpace /DeviceRGB /BitsPerComponent 8 /SMask ") && CountOf(soft, "/Subtype /Image") == 2 && soft.Contains("/Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 8 /Filter /FlateDecode"),
                    "la transparence devient un masque doux : l'image, et son alpha en niveaux de gris");
                var flat = BuildPdf(project, pdfx, Run(drawingId, 100, 100));
                t.Check(!flat.Contains("/SMask") && CountOf(flat, "/Subtype /Image") == 1 && flat.Contains("/ColorSpace /DeviceCMYK"), "PDF/X-1a interdit la transparence : l'image est aplatie sur le blanc, sans masque");
                var report = PdfXInspector.Inspect(Encoding.GetEncoding(28591).GetBytes(flat));
                t.Check(report.Conforms, "…et le fichier passe le contrôle PDF/X de Marabook (" + string.Join(" ", report.Problems.ToArray()) + ")");
                var softCmyk = BuildPdf(project, cmyk, Run(drawingId, 100, 100));
                t.Check(softCmyk.Contains("/SMask "), "un PDF CMJN ordinaire garde la transparence");
                codec.Alpha = null;

                // — Une image toute en gris part en DeviceGray.
                codec.Rgb = new byte[] { 0, 0, 0, 80, 80, 80, 160, 160, 160, 255, 255, 255 };
                var grayPdf = BuildPdf(project, cmyk, Run(drawingId, 100, 100));
                t.Check(grayPdf.Contains("/Width 2 /Height 2 /ColorSpace /DeviceGray") && !grayPdf.Contains("/DeviceCMYK /BitsPerComponent"), "une image toute en gris part en DeviceGray : sur le noir seul en CMJN");
                codec.Rgb = new byte[] { 200, 10, 10, 10, 200, 10, 10, 10, 200, 90, 90, 90 };

                // — La définition : tous les pixels jusqu'à 450 ppp, 300 ppp au-delà.
                codec.PixelWidth = 3000;
                codec.PixelHeight = 2000;
                BuildPdf(project, rgb, Run(drawingId, 480, 320)); // 3 000 px sur 5 pouces : 600 ppp
                t.Check(Math.Abs(codec.LastMaxWidth - 1500) < 0.001, "600 ppp : rééchantillonnée à 300 ppp (1 500 px pour 5 pouces, demandé " + codec.LastMaxWidth + ")");
                codec.PixelWidth = 2400;
                BuildPdf(project, rgb, Run(drawingId, 576, 384)); // 2 400 px sur 6 pouces : 400 ppp
                t.Check(codec.LastMaxWidth == 0, "400 ppp : tous ses pixels sont gardés (demandé " + codec.LastMaxWidth + ")");
                codec.PixelWidth = 3000;
                // Posée deux fois : incorporée une fois, à la définition de sa plus grande pose.
                before = codec.Decodes;
                var twice = BuildPdf(project, rgb, Run(drawingId, 96, 64), Run(drawingId, 480, 320));
                t.Check(codec.Decodes == before + 1 && CountOf(twice, "/Subtype /Image") == 1 && Math.Abs(codec.LastMaxWidth - 1500) < 0.001,
                    "une image posée deux fois est incorporée UNE fois, pour sa plus grande pose (demandé " + codec.LastMaxWidth + ", " + (codec.Decodes - before) + " décodage, " + CountOf(twice, "/Subtype /Image") + " image)");

                // — En CMJN, la séparation passe par le profil ICC, pas par la formule.
                if (icc != null)
                {
                    var noProfile = new PdfExportOptions { Cmyk = true };
                    codec.PixelWidth = 2; codec.PixelHeight = 2;
                    var withIcc = PdfWriter.Build(new[] { Part(project, Run(drawingId, 100, 100)) }, cmyk);
                    var naive = NaiveCmykStream(codec.Rgb);
                    var text = Encoding.GetEncoding(28591).GetString(withIcc);
                    t.Check(!text.Contains(Encoding.GetEncoding(28591).GetString(naive)), "les encres d'une image ne sont plus celles de la formule d'école");
                    t.Check(Encoding.GetEncoding(28591).GetString(PdfWriter.Build(new[] { Part(project, Run(drawingId, 100, 100)) }, noProfile)).Contains("/DeviceCMYK"), "sans profil dans les options, celui de la condition FOGRA39 est pris");
                }
            }
            finally { Platform.Images = saved; }
        }

        private static PdfPart Part(Project project, TextRun image)
        {
            var document = new TextDocument();
            var paragraph = new TextParagraph();
            paragraph.Runs.Add(new TextRun { Text = "Une ligne. " });
            paragraph.Runs.Add(image);
            document.Paragraphs.Add(paragraph);
            var engine = new CompositionEngine(document, StyleSheet.CreateDefault(), new PageSetup(), project, true, new StubGlyphMetrics());
            engine.ComposeAll();
            return new PdfPart { Composition = engine.Current };
        }

        /// <summary>Le flux qu'aurait écrit la formule d'avant le lot A, compressé comme le fait le PDF.</summary>
        private static byte[] NaiveCmykStream(byte[] rgb)
        {
            var pixels = new byte[rgb.Length / 3 * 4];
            for (int i = 0, o = 0; i < rgb.Length; i += 3)
            {
                double r = rgb[i] / 255.0, g = rgb[i + 1] / 255.0, b = rgb[i + 2] / 255.0;
                var k = 1 - Math.Max(r, Math.Max(g, b));
                double c = 0, m = 0, y = 0;
                if (k > 0.999) k = 1;
                else { c = (1 - r - k) / (1 - k); m = (1 - g - k) / (1 - k); y = (1 - b - k) / (1 - k); }
                pixels[o++] = (byte)Math.Round(c * 255); pixels[o++] = (byte)Math.Round(m * 255); pixels[o++] = (byte)Math.Round(y * 255); pixels[o++] = (byte)Math.Round(k * 255);
            }
            using (var buffer = new MemoryStream())
            {
                using (var deflate = new DeflateStream(buffer, CompressionMode.Compress, true)) deflate.Write(pixels, 0, pixels.Length);
                return buffer.ToArray();
            }
        }

        // ------------------------------------------------------------ l'alerte d'avant export

        private static void ExportAlert(Harness t)
        {
            var project = Project.CreateNew();
            var text = new BinderItem { Kind = ItemKind.Text, Title = "Chapitre illustré" };
            project.Category(Project.KeyWritings).Children.Add(text);
            project.RelinkParents();
            var small = project.AddImage(Jpeg(600, 400, 3, false, 0), ".jpg");   // sans taille posée : réduite à la zone de texte
            var large = project.AddImage(Jpeg(3000, 2000, 3, false, 0), ".jpg");
            var paragraph = new TextParagraph();
            paragraph.Runs.Add(new TextRun { Text = "Deux images. " });
            paragraph.Runs.Add(new TextRun { ImageId = small, Image = new ImageLayout { Name = "vignette.jpg" } });
            paragraph.Runs.Add(new TextRun { ImageId = large, Image = new ImageLayout { Name = "planche.jpg", Width = 480, Height = 320 } }); // 600 ppp
            text.Document.Paragraphs.Add(paragraph);

            var presets = ExportPresets.BuiltIn();
            var bat = ExportPresets.Find(presets, ExportPresets.Bat).Clone();
            var plan = ExportPlan.Build(project, new[] { text.Id }, bat, null);
            var weak = plan.WeakImages(project, bat);
            t.Check(weak.Count == 1 && weak[0].Name == "vignette.jpg" && weak[0].Level == ImageQuality.Low, "une seule image sous 300 ppp : la vignette de 600 px étalée sur la colonne (" + (weak.Count > 0 ? ImageQuality.PpiLabel(weak[0].Ppi) : "-") + ")");
            ExportWarning found = null;
            foreach (var warning in plan.Warnings) if (warning.Text.Contains("300 ppp")) found = warning;
            t.Check(found != null && found.Text.Contains("1 image est sous les 300 ppp") && found.Text.Contains("basse définition") && found.Detail.Contains("vignette.jpg") && found.Detail.Contains("Chapitre illustré"),
                "l'export le dit, et nomme l'image et son écrit : " + (found == null ? "-" : found.Text));
            t.Check(found != null && found.Level == (bat.Cmyk ? ExportWarning.Warn : ExportWarning.Info), "un défaut pour un fichier d'imprimeur (CMJN), une information sinon");

            // Ramenée à sa taille de 300 ppp, plus rien à redire.
            paragraph.Runs[1].Image.Width = ImageQuality.MaxWidthPxAtPrint(600);
            paragraph.Runs[1].Image.Height = paragraph.Runs[1].Image.Width * 400 / 600;
            var fixedPlan = ExportPlan.Build(project, new[] { text.Id }, bat, null);
            var still = false;
            foreach (var warning in fixedPlan.Warnings) if (warning.Text.Contains("300 ppp")) still = true;
            t.Check(!still && fixedPlan.WeakImages(project, bat).Count == 0, "ramenée à 300 ppp (5,1 cm de large), l'alerte disparaît");

            // Un EPUB ne s'imprime pas : pas d'alerte de résolution.
            var epub = ExportPresets.Find(presets, ExportPresets.EpubPublish).Clone();
            paragraph.Runs[1].Image.Width = 0; paragraph.Runs[1].Image.Height = 0;
            var epubPlan = ExportPlan.Build(project, new[] { text.Id }, epub, null);
            still = false;
            foreach (var warning in epubPlan.Warnings) if (warning.Text.Contains("300 ppp")) still = true;
            t.Check(!still, "pas d'alerte de résolution pour un EPUB");
        }
    }
}
