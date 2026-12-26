using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Marabook.Exchange;
using Marabook.Model;
using Marabook.Persistence;
using Marabook.Print;

namespace Marabook.Tests
{
    /// <summary>C105 — le chantier des images, restes du lot A (06/12/2026).
    /// A9 : le profil ICC qu'une image porte (JPEG, PNG, WebP, TIFF), son
    /// en-tête, et sa déclaration dans le PDF pour un JPEG écrit tel quel.
    /// A8 : les encres d'origine d'un TIFF CMJN, gardées à côté de l'image
    /// (entrée « originals/ » du .plot) et écrites telles quelles dans un PDF
    /// en CMJN. A10 b : les images d'un projet lues à la demande.</summary>
    public static class ImagesLotA2Tests
    {
        public static void Run(Harness t)
        {
            t.Suite("C105 — images, restes du lot A : profils ICC, encres CMJN d'origine, images à la demande (06/12)");
            Profiles(t);
            ProfileInPdf(t);
            Inks(t);
            InksInPdf(t);
            Vector(t);
            Lazy(t);
            LazyCopy(t);
        }

        // ------------------------------------------------------------ A10 b : les images lues à la demande

        private static byte[] Noise(int length, int seed)
        {
            var bytes = new byte[length];
            new Random(seed).NextBytes(bytes);
            bytes[0] = 0x89; bytes[1] = (byte)'P'; bytes[2] = (byte)'N'; bytes[3] = (byte)'G'; // un faux PNG : seul son poids compte ici
            return bytes;
        }

        private static BinderItem TextWith(Project project, params string[] imageIds)
        {
            var item = project.Category(Project.KeyWritings).Children[0];
            item.Document = TextDocument.FromPlainText("Des images :");
            foreach (var id in imageIds) item.Document.Paragraphs[0].Runs.Add(new TextRun { ImageId = id });
            return item;
        }

        private static bool HasEntry(string path, string name)
        {
            using (var archive = ZipFile.OpenRead(path)) return archive.GetEntry(name) != null;
        }

        /// <summary>Une copie du projet enregistrée ailleurs puis supprimée (06/12) : les images endormies se relisent dans leur fichier d'avant.</summary>
        private static void LazyCopy(Harness t)
        {
            var dir = Path.Combine(Path.GetTempPath(), "marabook-tests-c105c-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var bytes = Noise(52000, 7);
                var project = Project.CreateNew();
                var id = project.AddImage(bytes, ".png");
                TextWith(project, id, id);
                var home = Path.Combine(dir, "projet.plot");
                var copy = Path.Combine(dir, "copie.plot");
                PlotFile.Save(project, home);
                var loaded = PlotFile.Load(home, new List<string>());
                var image = loaded.FindImage(id);
                PlotFile.Save(loaded, copy);
                t.Check(image.Data.IsAsleep, "une copie enregistrée ailleurs ne réveille pas les images");
                File.Delete(copy);
                var lost = StoredBytes.Lost;
                t.Check(Same(image.Bytes, bytes) && StoredBytes.Lost == lost, "la copie supprimée, l'image endormie se relit dans son fichier d'avant");
                // Et quand la copie reste : c'est le projet d'origine qui disparaît.
                loaded = PlotFile.Load(home, new List<string>());
                image = loaded.FindImage(id);
                PlotFile.Save(loaded, copy);
                File.Delete(home);
                t.Check(Same(image.Bytes, bytes), "le fichier d'origine supprimé, elle se lit dans la copie");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }
        private static void Lazy(Harness t)
        {
            var dir = Path.Combine(Path.GetTempPath(), "marabook-tests-c105b-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                byte[] first = Noise(60000, 1), second = Noise(45000, 2), inks = Noise(30000, 3);
                var project = Project.CreateNew();
                var a = project.AddImage(first, ".png");
                var b = project.AddImage(second, ".png", inks, ".tif");
                TextWith(project, a, b);
                var path = Path.Combine(dir, "album.plot");
                PlotFile.Save(project, path);

                // — À l'ouverture, rien n'est lu.
                var reads = StoredBytes.Reads;
                var loaded = PlotFile.Load(path, new List<string>());
                ProjectImage ia = loaded.FindImage(a), ib = loaded.FindImage(b);
                t.Check(StoredBytes.Reads == reads && ia != null && ib != null && ia.Data.IsAsleep && ib.Data.IsAsleep && ib.PrintData.IsAsleep,
                    "à l'ouverture d'un .plot, aucune image n'est lue : elles dorment dans le fichier");
                t.Check(ia.Length == 60000 && ib.Length == 45000 && ib.HasOriginal && !ia.HasOriginal && StoredBytes.Reads == reads, "leur poids et la présence d'un original se savent sans les lire");
                t.Check(loaded.FindSameImage(Noise(50000, 9), ".png") == null && StoredBytes.Reads == reads, "chercher un doublon ne réveille pas une image d'un autre poids");
                // — Enregistrer ne les lit pas non plus : recopiées par bloc.
                var result = PlotFile.Write(PlotFile.Prepare(loaded), path, false, null, loaded.DiskIndex);
                t.Check(result.LostImages == 0 && result.Copied >= 3 && StoredBytes.Reads == reads && ia.Data.IsAsleep, "enregistrer ne les lit pas : leurs entrées sont recopiées telles quelles (" + result.Copied + " recopiées)");
                // — À la demande, elles arrivent, intactes, une fois.
                t.Check(Same(ia.Bytes, first) && StoredBytes.Reads == reads + 1 && !ia.Data.IsAsleep && ib.Data.IsAsleep, "demandée, une image arrive intacte — elle seule");
                t.Check(ReferenceEquals(ia.Bytes, ia.Bytes) && StoredBytes.Reads == reads + 1, "…et reste en mémoire : jamais relue");
                t.Check(loaded.FindSameImage(second, ".png") == b && Same(ib.Original, inks), "un doublon du même poids est reconnu ; l'original d'imprimeur arrive de même");
                // — Réveillée ou non, tout se réenregistre et se relit.
                result = PlotFile.Write(PlotFile.Prepare(loaded), path, false, null, result.Index);
                var again = PlotFile.Load(path, new List<string>());
                t.Check(result.LostImages == 0 && Same(again.FindImage(a).Bytes, first) && Same(again.FindImage(b).Bytes, second) && Same(again.FindImage(b).Original, inks), "réenregistré avec des images réveillées et d'autres non : le fichier les porte toutes, intactes");

                // — « Enregistrer sous » : elles suivent, et l'ancien fichier peut disparaître.
                var fresh = PlotFile.Load(path, new List<string>());
                var other = Path.Combine(dir, "copie.plot");
                reads = StoredBytes.Reads;
                var moved = PlotFile.Write(PlotFile.Prepare(fresh), other, false, null, fresh.DiskIndex);
                File.Delete(path);
                if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
                t.Check(moved.LostImages == 0 && StoredBytes.Reads == reads && Same(fresh.FindImage(a).Bytes, first) && Same(fresh.FindImage(b).Original, inks),
                    "« Enregistrer sous » : les images suivent dans le nouveau fichier sans être lues, et l'ancien peut disparaître");

                // — Une image retirée du texte n'est plus écrite, mais un Ctrl+Z doit la retrouver.
                var edited = PlotFile.Load(other, new List<string>());
                var text = edited.Category(Project.KeyWritings).Children[0];
                var run = text.Document.Paragraphs[0].Runs[text.Document.Paragraphs[0].Runs.Count - 1];
                text.Document.Paragraphs[0].Runs.Remove(run);
                var kept = edited.FindImage(b);
                var trimmed = PlotFile.Write(PlotFile.Prepare(edited), other, false, null, edited.DiskIndex);
                t.Check(!HasEntry(other, "images/" + b + ".png") && !HasEntry(other, "originals/" + b + ".tif") && !kept.Data.IsAsleep && Same(kept.Bytes, second) && Same(kept.Original, inks),
                    "une image retirée du texte n'est plus écrite — mais elle a été réveillée AVANT que le fichier ne soit réécrit sans elle");
                text.Document.Paragraphs[0].Runs.Add(run);
                trimmed = PlotFile.Write(PlotFile.Prepare(edited), other, false, null, trimmed.Index);
                var undone = PlotFile.Load(other, new List<string>());
                t.Check(trimmed.LostImages == 0 && Same(undone.FindImage(b).Bytes, second) && Same(undone.FindImage(b).Original, inks), "…l'annulation la ramène, et l'enregistrement suivant la réécrit entière");

                // — Un AUTRE projet réécrit le fichier : les images du premier sont réveillées avant.
                var reader = PlotFile.Load(other, new List<string>());
                var intruder = Project.CreateNew();
                PlotFile.Save(intruder, other);
                t.Check(Same(reader.FindImage(a).Bytes, first) && Same(reader.FindImage(b).Bytes, second), "le fichier réécrit par un autre projet : les images qui y dormaient ont été réveillées à temps");

                // — Le fichier remplacé de l'extérieur : la copie « .bak » d'à côté sert de secours.
                var third = Path.Combine(dir, "secours.plot");
                PlotFile.Save(project, third);
                var sleeper = PlotFile.Load(third, new List<string>());
                File.Copy(third, third + ".bak", true);
                File.WriteAllBytes(third, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
                t.Check(Same(sleeper.FindImage(a).Bytes, first), "le .plot remplacé par autre chose : l'image est relue dans sa copie « .bak »");
                // — Plus de fichier du tout : rien ne lève, l'image manque, l'enregistrement le compte.
                File.Delete(third + ".bak");
                var lost = StoredBytes.Lost;
                t.Check(sleeper.FindImage(b).Bytes == null && StoredBytes.Lost == lost + 1 && sleeper.FindImage(b).Length == 45000, "sans fichier ni copie, l'image manque — sans rien faire lever");
                var after = PlotFile.Write(PlotFile.Prepare(sleeper), Path.Combine(dir, "apres.plot"), false, null, null);
                t.Check(after.LostImages == 2 && File.Exists(Path.Combine(dir, "apres.plot")) && Same(PlotFile.Load(Path.Combine(dir, "apres.plot"), new List<string>()).FindImage(a).Bytes, first),
                    "le projet s'enregistre quand même, garde l'image déjà réveillée, et compte celles qui sont perdues (" + after.LostImages + " : l'image et son original)");

                // — Une image née dans la session ne dort jamais avant d'avoir été écrite.
                var born = Project.CreateNew();
                var c = born.AddImage(first, ".png");
                t.Check(!born.FindImage(c).Data.IsAsleep && born.FindImage(c).Length == 60000, "une image ajoutée dans la session est en mémoire");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        // ------------------------------------------------------------ A5 bis : ce que le cœur sait d'un SVG

        private sealed class VectorCodec : IImageCodec
        {
            public double LastMaxWidth = -1;
            public bool TryGetSize(byte[] bytes, out int width, out int height) { return ImageHeader.TryReadSize(bytes, out width, out height); }
            public byte[] ToRgb24(byte[] bytes, double maxWidthPx, out int width, out int height) { width = 0; height = 0; return null; }
            public byte[] ToPng(byte[] bytes) { return VectorImage.IsSvg(bytes) ? new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 1, 2, 3 } : null; }
            public byte[] Optimize(byte[] bytes, string extension, out string newExtension) { newExtension = extension; return bytes; }
            public byte[] Faithful(byte[] bytes, string extension, out string newExtension) { newExtension = extension; return bytes; }
            public byte[] ToRgb24Alpha(byte[] bytes, double maxWidthPx, out int width, out int height, out byte[] alpha)
            {
                LastMaxWidth = maxWidthPx;
                width = 2; height = 2; alpha = null;
                return new byte[] { 200, 10, 10, 10, 200, 10, 10, 10, 200, 90, 90, 90 };
            }
        }

        private static byte[] Svg(string attributes) { return Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?>\n<!-- dessin -->\n<svg xmlns=\"http://www.w3.org/2000/svg\" " + attributes + "><rect width=\"10\" height=\"10\"/></svg>"); }

        private static void Vector(Harness t)
        {
            var svg = Svg("width=\"200\" height=\"100\" viewBox=\"0 0 20 10\"");
            int w, h;
            t.Check(VectorImage.IsSvg(svg) && VectorImage.IsSvg(Encoding.UTF8.GetBytes("\uFEFF  <svg xmlns=\"http://www.w3.org/2000/svg\">".Replace("\uFEFF", "") + "</svg>"))
                && !VectorImage.IsSvg(Encoding.UTF8.GetBytes("<html><body><svg width=\"1\"/></body></html>")) && !VectorImage.IsSvg(ImagesLotATests.Jpeg(60, 40, 3, false, 0)) && !VectorImage.IsSvg(null),
                "un SVG se reconnaît à sa racine — pas une page web qui en contient un, pas une photo");
            t.Check(ImageHeader.TryReadSize(svg, out w, out h) && w == 200 && h == 100, "sa taille nominale : ses attributs width et height (" + w + " × " + h + ")");
            t.Check(ImageHeader.TryReadSize(Svg("viewBox=\"0 0 64 48\""), out w, out h) && w == 64 && h == 48, "…sinon son viewBox (" + w + " × " + h + ")");
            t.Check(ImageHeader.TryReadSize(Svg("width=\"2in\" viewBox=\"0 0 40 10\""), out w, out h) && w == 192 && h == 48, "…une seule dimension, en pouces : l'autre suit le viewBox (" + w + " × " + h + ")");
            t.Check(ImageHeader.TryReadSize(Svg("width=\"50mm\" height=\"72pt\""), out w, out h) && w == 189 && h == 96, "…en millimètres et en points (" + w + " × " + h + ")");
            t.Check(ImageHeader.TryReadSize(Svg("width=\"100%\""), out w, out h) && w == 300 && h == 150, "…sans rien d'utilisable : 300 × 150, la règle des navigateurs (" + w + " × " + h + ")");
            var threw = false;
            try
            {
                // Une entité externe n'est jamais suivie ; un fichier coupé ne lève pas.
                VectorImage.TryReadSize(Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><!DOCTYPE svg [<!ENTITY x SYSTEM \"file:///c:/windows/win.ini\">]><svg width=\"&x;\" height=\"10\"/>"), out w, out h);
                VectorImage.TryReadSize(Encoding.UTF8.GetBytes("<svg width=\"10\" hei"), out w, out h);
            }
            catch (Exception) { threw = true; }
            t.Check(!threw, "un SVG hostile ou coupé ne fait rien lever");

            var saved = Platform.Images;
            var codec = new VectorCodec();
            Platform.Images = codec;
            try
            {
                // Dans le PDF : tiré à 600 ppp de la taille posée, quelle que soit sa taille nominale.
                var project = Project.CreateNew();
                var id = project.AddImage(svg, ".svg");
                ImagesLotATests.BuildPdf(project, new PdfExportOptions(), ImagesLotATests.Run(id, 96, 48)); // un pouce de large
                t.Check(codec.LastMaxWidth == 600, "dans le PDF, un SVG posé sur un pouce est tiré à 600 px : 600 ppp (demandé " + codec.LastMaxWidth + ")");
                ImagesLotATests.BuildPdf(project, new PdfExportOptions(), ImagesLotATests.Run(id, 480, 240));
                t.Check(codec.LastMaxWidth == 3000, "…posé sur cinq pouces, à 3 000 px — il n'a pas de pixels à lui, sa taille nominale ne compte pas (demandé " + codec.LastMaxWidth + ")");

                // L'alerte d'avant export ne lui reproche rien, même posé en grand.
                var text = new BinderItem { Kind = ItemKind.Text, Title = "Chapitre dessiné" };
                project.Category(Project.KeyWritings).Children.Add(text);
                project.RelinkParents();
                var paragraph = new TextParagraph();
                paragraph.Runs.Add(new TextRun { Text = "Un dessin, une photo. " });
                paragraph.Runs.Add(new TextRun { ImageId = id, Image = new ImageLayout { Name = "dessin.svg", Width = 480, Height = 240 } });
                var small = project.AddImage(ImagesLotATests.Jpeg(120, 80, 3, false, 0), ".jpg");
                paragraph.Runs.Add(new TextRun { ImageId = small, Image = new ImageLayout { Name = "photo.jpg", Width = 480, Height = 320 } });
                text.Document.Paragraphs.Add(paragraph);
                var bat = ExportPresets.Find(ExportPresets.BuiltIn(), ExportPresets.Bat).Clone();
                var weak = ExportPlan.Build(project, new[] { text.Id }, bat, null).WeakImages(project, bat);
                t.Check(weak.Count == 1 && weak[0].Name == "photo.jpg", "l'alerte de résolution d'avant export nomme la petite photo, pas le dessin vectoriel (" + weak.Count + ")");

                // Word reçoit un PNG.
                var path = Path.Combine(Path.GetTempPath(), "marabook-tests-c105-" + Guid.NewGuid().ToString("N") + ".docx");
                try
                {
                    Docx.Export(text.Document, StyleSheet.CreateDefault(), path, null, null, project);
                    using (var archive = ZipFile.OpenRead(path))
                    {
                        var png = false; var raw = false;
                        foreach (var entry in archive.Entries) { if (entry.FullName.EndsWith(".png", StringComparison.Ordinal)) png = true; if (entry.FullName.EndsWith(".svg", StringComparison.Ordinal)) raw = true; }
                        t.Check(png && !raw, "dans un .docx, le SVG part en PNG (Word ne le lit pas)");
                    }
                }
                finally { try { File.Delete(path); } catch { } }
            }
            finally { Platform.Images = saved; }
        }

        private static readonly Encoding Latin = Encoding.GetEncoding(28591);

        // ------------------------------------------------------------ des profils d'essai

        private static void U32(Stream s, int value) { s.Write(new[] { (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value }, 0, 4); }
        private static void Ascii(Stream s, string text) { var bytes = Encoding.ASCII.GetBytes(text); s.Write(bytes, 0, bytes.Length); }

        internal static readonly double[] AdobePrimaries = { 0.6097, 0.3111, 0.0195, 0.2053, 0.6257, 0.0609, 0.1492, 0.0632, 0.7446 };
        internal static readonly double[] SrgbPrimaries = { 0.4360, 0.2225, 0.0139, 0.3851, 0.7169, 0.0971, 0.1431, 0.0606, 0.7141 };

        /// <summary>Un profil ICC réduit à ce que Marabook en lit : l'en-tête, le nom, les trois primaires.</summary>
        internal static byte[] Icc(string space, string name, double[] primaries, bool unicodeName = false)
        {
            var tags = new List<KeyValuePair<string, byte[]>>();
            var desc = new MemoryStream();
            if (unicodeName)
            {
                var text = Encoding.BigEndianUnicode.GetBytes(name);
                Ascii(desc, "mluc"); U32(desc, 0); U32(desc, 1); U32(desc, 12); Ascii(desc, "frFR"); U32(desc, text.Length); U32(desc, 28);
                desc.Write(text, 0, text.Length);
            }
            else
            {
                var text = Encoding.ASCII.GetBytes(name + "\0");
                Ascii(desc, "desc"); U32(desc, 0); U32(desc, text.Length);
                desc.Write(text, 0, text.Length);
            }
            tags.Add(new KeyValuePair<string, byte[]>("desc", desc.ToArray()));
            if (primaries != null)
                for (var i = 0; i < 3; i++)
                {
                    var xyz = new MemoryStream();
                    Ascii(xyz, "XYZ "); U32(xyz, 0);
                    for (var c = 0; c < 3; c++) U32(xyz, (int)Math.Round(primaries[i * 3 + c] * 65536));
                    tags.Add(new KeyValuePair<string, byte[]>(new[] { "rXYZ", "gXYZ", "bXYZ" }[i], xyz.ToArray()));
                }
            var body = new MemoryStream();
            var table = new MemoryStream();
            U32(table, tags.Count);
            var at = 128 + 4 + 12 * tags.Count;
            foreach (var tag in tags)
            {
                Ascii(table, tag.Key); U32(table, at + (int)body.Length); U32(table, tag.Value.Length);
                body.Write(tag.Value, 0, tag.Value.Length);
                while (body.Length % 4 != 0) body.WriteByte(0);
            }
            var profile = new MemoryStream();
            var header = new byte[128];
            profile.Write(header, 0, 128);
            table.WriteTo(profile);
            body.WriteTo(profile);
            var bytes = profile.ToArray();
            bytes[0] = (byte)(bytes.Length >> 24); bytes[1] = (byte)(bytes.Length >> 16); bytes[2] = (byte)(bytes.Length >> 8); bytes[3] = (byte)bytes.Length;
            Encoding.ASCII.GetBytes("mntr").CopyTo(bytes, 12);
            Encoding.ASCII.GetBytes(space).CopyTo(bytes, 16);
            Encoding.ASCII.GetBytes("XYZ ").CopyTo(bytes, 20);
            Encoding.ASCII.GetBytes("acsp").CopyTo(bytes, 36);
            return bytes;
        }

        /// <summary>Un JPEG d'essai qui porte ce profil, découpé en segments APP2 de « chunk » octets.</summary>
        internal static byte[] JpegWithProfile(byte[] jpeg, byte[] profile, int chunk)
        {
            var s = new MemoryStream();
            s.Write(jpeg, 0, 2);
            var count = (profile.Length + chunk - 1) / chunk;
            for (var i = 0; i < count; i++)
            {
                var size = Math.Min(chunk, profile.Length - i * chunk);
                var length = 2 + 14 + size;
                s.Write(new byte[] { 0xFF, 0xE2, (byte)(length >> 8), (byte)length }, 0, 4);
                Ascii(s, "ICC_PROFILE");
                s.Write(new byte[] { 0, (byte)(i + 1), (byte)count }, 0, 3);
                s.Write(profile, i * chunk, size);
            }
            s.Write(jpeg, 2, jpeg.Length - 2);
            return s.ToArray();
        }

        private static void PngChunk(Stream s, string type, byte[] data)
        {
            U32(s, data.Length); Ascii(s, type); s.Write(data, 0, data.Length); U32(s, 0); // la somme de contrôle, que le lecteur ne regarde pas
        }

        private static byte[] PngWithProfile(byte[] profile)
        {
            var s = new MemoryStream();
            s.Write(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10 }, 0, 8);
            PngChunk(s, "IHDR", new byte[] { 0, 0, 0, 4, 0, 0, 0, 3, 8, 2, 0, 0, 0 });
            if (profile != null)
            {
                var data = new MemoryStream();
                Ascii(data, "Profil"); data.WriteByte(0); data.WriteByte(0);
                var packed = ImagesLotATests.ZlibOf(profile);
                data.Write(packed, 0, packed.Length);
                PngChunk(s, "iCCP", data.ToArray());
            }
            PngChunk(s, "IDAT", new byte[] { 1, 2, 3 });
            PngChunk(s, "IEND", new byte[0]);
            return s.ToArray();
        }

        private static byte[] WebpWithProfile(byte[] profile)
        {
            var s = new MemoryStream();
            Ascii(s, "RIFF"); s.Write(new byte[4], 0, 4); Ascii(s, "WEBP");
            Ascii(s, "VP8X"); s.Write(new byte[] { 10, 0, 0, 0 }, 0, 4); s.Write(new byte[] { 0x20, 0, 0, 0, 3, 0, 0, 2, 0, 0 }, 0, 10);
            Ascii(s, "ICCP"); s.Write(BitConverter.GetBytes(profile.Length), 0, 4); s.Write(profile, 0, profile.Length);
            if (profile.Length % 2 == 1) s.WriteByte(0);
            Ascii(s, "VP8 "); s.Write(new byte[] { 4, 0, 0, 0, 1, 2, 3, 4 }, 0, 8);
            return s.ToArray();
        }

        private static bool Same(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (var i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // ------------------------------------------------------------ A9 : le profil qu'une image porte

        private static void Profiles(Harness t)
        {
            var adobe = Icc("RGB ", "Adobe RGB (1998)", AdobePrimaries);
            var info = ImageProfile.Describe(adobe);
            t.Check(info != null && info.Space == IccInfo.Rgb && info.Components == 3 && info.Name == "Adobe RGB (1998)" && !info.IsSrgb, "un profil Adobe RVB se lit : espace RVB, trois composantes, son nom — et ce n'est pas du sRVB");
            var srgb = ImageProfile.Describe(Icc("RGB ", "Profil d'appareil", SrgbPrimaries));
            t.Check(srgb != null && srgb.IsSrgb, "un profil aux primaires du sRVB est reconnu pour tel, quel que soit son nom");
            t.Check(ImageProfile.Describe(Icc("RGB ", "sRGB IEC61966-2.1", null)).IsSrgb, "…comme un profil qui se nomme sRGB");
            var p3 = ImageProfile.Describe(Icc("RGB ", "Display P3", new[] { 0.5151, 0.2412, -0.0011, 0.2920, 0.6922, 0.0419, 0.1571, 0.0666, 0.7841 }, true));
            t.Check(p3 != null && p3.Name == "Display P3" && !p3.IsSrgb, "le nom d'un profil récent (UTF-16) se lit aussi : « " + (p3 == null ? "-" : p3.Name) + " »");
            var press = ImageProfile.Describe(Icc("CMYK", "Coated FOGRA39", null));
            t.Check(press != null && press.Components == 4 && !press.IsSrgb && ImageProfile.Describe(Icc("GRAY", "Gris", null)).Components == 1, "un profil CMJN a quatre composantes, un profil de gris une seule");
            t.Check(ImageProfile.Describe(null) == null && ImageProfile.Describe(new byte[400]) == null && ImageProfile.Describe(Icc("Lab ", "Lab", null)) == null, "ce qui n'est pas un profil (ou un espace que le PDF ne déclare pas) rend null");

            // Dans un JPEG : des segments APP2 numérotés, recollés dans l'ordre.
            var photo = ImagesLotATests.Jpeg(600, 400, 3, false, 0);
            var tagged = JpegWithProfile(photo, adobe, 100);
            t.Check(Same(ImageProfile.Read(tagged), adobe), "le profil d'un JPEG, découpé en " + ((adobe.Length + 99) / 100) + " segments, est recollé à l'identique");
            t.Check(ImageProfile.Read(photo) == null, "un JPEG sans profil : rien");
            t.Check(ImageHeader.ReadJpeg(tagged) != null && ImageHeader.ReadJpeg(tagged).Width == 600, "le profil ne gêne pas la lecture de l'en-tête du JPEG");
            // Dans un PNG (bloc iCCP, compressé), un WebP (bloc ICCP) et un TIFF (balise 34675).
            t.Check(Same(ImageProfile.Read(PngWithProfile(adobe)), adobe) && ImageProfile.Read(PngWithProfile(null)) == null, "le profil d'un PNG se décompresse à l'identique ; sans bloc iCCP, rien");
            t.Check(Same(ImageProfile.Read(WebpWithProfile(adobe)), adobe), "le profil d'un WebP se lit dans son conteneur");
            var tiff = ImagesLotATests.TiffFile(2, 2, new[] { 8, 8, 8 }, 1, 2, new byte[12], 1, -1, adobe);
            t.Check(Same(Tiff.ReadIccProfile(tiff), adobe) && Same(ImageProfile.Read(tiff), adobe) && Tiff.Decode(tiff) != null, "le profil d'un TIFF se lit dans sa balise, et le TIFF se décode toujours");
            t.Check(Tiff.ReadIccProfile(ImagesLotATests.TiffFile(2, 2, new[] { 8, 8, 8 }, 1, 2, new byte[12])) == null, "un TIFF sans profil : rien");
            // Un fichier abîmé ne lève pas.
            var cut = new byte[tagged.Length - 60];
            Buffer.BlockCopy(tagged, 0, cut, 0, cut.Length);
            var threw = false;
            try
            {
                ImageProfile.Read(cut);
                ImageProfile.Read(new byte[] { 0xFF, 0xD8, 0xFF, 0xE2, 0xFF, 0xFF, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 });
                ImageProfile.Read(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10, 0x7F, 0xFF, 0xFF, 0xFF, (byte)'i', (byte)'C', (byte)'C', (byte)'P', 0, 0, 0, 0 });
            }
            catch (Exception) { threw = true; }
            t.Check(!threw, "un fichier tronqué ou menteur sur ses longueurs ne fait rien lever");
            t.Check(ImageProfile.Label(tagged) == "Adobe RGB (1998) (RVB)" && ImageProfile.Label(photo) == "" && ImageProfile.Label(JpegWithProfile(photo, Icc("RGB ", "sRGB", SrgbPrimaries), 4000)) == "",
                "le panneau nomme le profil d'une image, et se tait pour du sRVB (« " + ImageProfile.Label(tagged) + " »)");
        }

        private static List<PdfStream> ImagesOf(PdfLite pdf)
        {
            var list = new List<PdfStream>();
            foreach (var value in pdf.Objects.Values)
            {
                var stream = value as PdfStream;
                if (stream != null && pdf.Name(stream.Dict, "Subtype") == "Image") list.Add(stream);
            }
            return list;
        }

        private static void ProfileInPdf(Harness t)
        {
            var saved = Platform.Images;
            var codec = new ImagesLotATests.FakeCodec { Rgb = new byte[] { 200, 10, 10, 10, 200, 10, 10, 10, 200, 90, 90, 90 } };
            Platform.Images = codec;
            try
            {
                var adobe = Icc("RGB ", "Adobe RGB (1998)", AdobePrimaries);
                var project = Project.CreateNew();
                var first = project.AddImage(JpegWithProfile(ImagesLotATests.Jpeg(600, 400, 3, false, 0), adobe, 4000), ".jpg");
                var second = project.AddImage(JpegWithProfile(ImagesLotATests.Jpeg(300, 200, 3, false, 0), adobe, 4000), ".jpg");
                var rgb = new PdfExportOptions();
                var text = ImagesLotATests.BuildPdf(project, rgb, ImagesLotATests.Run(first, 150, 100), ImagesLotATests.Run(second, 150, 100));
                t.Check(ImagesLotATests.CountOf(text, "/ColorSpace [/ICCBased ") == 2 && ImagesLotATests.CountOf(text, "/DCTDecode") == 2 && codec.Decodes == 0,
                    "un JPEG en Adobe RVB entre tel quel dans un PDF en RVB, et son espace est [/ICCBased …] au lieu de /DeviceRGB");
                t.Check(ImagesLotATests.CountOf(text, " /N 3 /Alternate /DeviceRGB") == 1, "deux images du même profil : le profil n'est écrit qu'une fois");
                // Le fichier se relit : l'espace de l'image mène bien au profil, octet pour octet.
                var pdf = PdfLite.Read(Latin.GetBytes(text));
                var images = ImagesOf(pdf);
                var space = images.Count == 0 ? null : pdf.Get(images[0].Dict, "ColorSpace") as List<object>;
                var profile = space == null || space.Count != 2 ? null : pdf.Resolve(space[1]) as PdfStream;
                t.Check(images.Count == 2 && profile != null && Same(pdf.Decode(profile), adobe) && (double)pdf.Get(profile.Dict, "N") == 3,
                    "…relu, l'espace de l'image mène au profil d'origine, intact");

                // Rien à déclarer : du sRVB, pas de profil, ou un profil qui n'est pas de l'espace de l'image.
                var plain = project.AddImage(JpegWithProfile(ImagesLotATests.Jpeg(640, 400, 3, false, 0), Icc("RGB ", "sRGB IEC61966-2.1", SrgbPrimaries), 4000), ".jpg");
                var gray = project.AddImage(JpegWithProfile(ImagesLotATests.Jpeg(320, 200, 1, false, 0), adobe, 4000), ".jpg");
                text = ImagesLotATests.BuildPdf(project, rgb, ImagesLotATests.Run(plain, 150, 100), ImagesLotATests.Run(gray, 150, 100));
                t.Check(!text.Contains("/ICCBased") && text.Contains("/Width 640 /Height 400 /ColorSpace /DeviceRGB") && text.Contains("/Width 320 /Height 200 /ColorSpace /DeviceGray"),
                    "un JPEG en sRVB reste en /DeviceRGB ; un JPEG gris qui porte un profil RVB reste en /DeviceGray");
                // Un JPEG CMJN avec son profil d'encres : déclaré en RVB (l'écran saura le montrer), tel quel pour l'imprimeur.
                var inks = project.AddImage(JpegWithProfile(ImagesLotATests.Jpeg(300, 200, 4, true, 0), Icc("CMYK", "Coated FOGRA39", null), 4000), ".jpg");
                text = ImagesLotATests.BuildPdf(project, rgb, ImagesLotATests.Run(inks, 150, 100));
                t.Check(text.Contains("/ColorSpace [/ICCBased ") && text.Contains(" /N 4 /Alternate /DeviceCMYK") && text.Contains("/Decode [1 0 1 0 1 0 1 0]"), "un JPEG CMJN déclare son profil d'encres dans un PDF en RVB");

                // En CMJN, rien n'est déclaré : l'image RVB est séparée, les encres partent telles quelles — et le PDF/X reste conforme.
                var icc = IccProfiles.Embedded();
                var pdfx = new PdfExportOptions { Cmyk = true, PdfX = true, Title = "Essai", IccProfile = icc == null ? null : icc.Bytes };
                var before = codec.Decodes;
                text = ImagesLotATests.BuildPdf(project, pdfx, ImagesLotATests.Run(first, 150, 100), ImagesLotATests.Run(inks, 150, 100));
                t.Check(!text.Contains("/ICCBased") && codec.Decodes == before + 1 && text.Contains("/ColorSpace /DeviceCMYK /BitsPerComponent 8 /Decode [1 0 1 0 1 0 1 0] /Filter /DCTDecode"),
                    "dans un PDF en CMJN, aucun profil d'image : le JPEG RVB est séparé, le JPEG CMJN part tel quel");
                var report = PdfXInspector.Inspect(Latin.GetBytes(text));
                t.Check(report.Conforms, "…et le fichier passe toujours le contrôle PDF/X (" + string.Join(" ", report.Problems.ToArray()) + ")");
            }
            finally { Platform.Images = saved; }
        }

        // ------------------------------------------------------------ A8 : les encres d'origine

        private static readonly byte[] ThreeInks = { 0, 0, 0, 0, 0, 255, 255, 0, 0, 0, 0, 255 }; // blanc, rouge (M + J), noir seul

        private static void Inks(Harness t)
        {
            var tiff = ImagesLotATests.TiffFile(3, 1, new[] { 8, 8, 8, 8 }, 1, 5, ThreeInks);
            var rgb = ImagesLotATests.TiffFile(2, 2, new[] { 8, 8, 8 }, 1, 2, new byte[12]);
            t.Check(Tiff.IsCmyk(tiff) && !Tiff.IsCmyk(rgb) && !Tiff.IsCmyk(null) && !Tiff.IsCmyk(new byte[] { 1, 2, 3 }), "un TIFF CMJN se reconnaît à son en-tête");
            var decoded = Tiff.DecodeInks(tiff);
            t.Check(decoded != null && Same(decoded.Cmyk, ThreeInks) && decoded.Rgba[4] == 255 && decoded.Rgba[5] == 0, "ses encres reviennent telles que le fichier les porte — à côté des pixels RVB de l'écran");
            t.Check(Tiff.DecodeInks(rgb) == null && Tiff.Decode(tiff).Cmyk == null, "un TIFF RVB n'a pas d'encres ; le décodage ordinaire ne les garde pas");
            // 16 bits : l'octet fort de chaque encre.
            var deep = Tiff.DecodeInks(ImagesLotATests.TiffFile(1, 1, new[] { 16, 16, 16, 16 }, 1, 5, new byte[] { 0x00, 0x80, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x40 }));
            t.Check(deep != null && deep.Cmyk[0] == 0x80 && deep.Cmyk[1] == 0xFF && deep.Cmyk[2] == 0 && deep.Cmyk[3] == 0x40, "un TIFF CMJN en 16 bits garde l'octet fort de chaque encre");

            // Le magasin : l'original voyage avec l'image.
            var project = Project.CreateNew();
            var screen = new byte[] { 9, 8, 7, 6, 5 };
            var id = project.AddImage(screen, ".png", tiff, ".TIF");
            t.Check(Same(project.FindImage(id).Original, tiff) && project.FindImage(id).OriginalExtension == ".tif", "l'original d'imprimeur est gardé à côté de l'image d'écran");
            var bare = project.AddImage(new byte[] { 1, 1, 2, 3 }, ".png");
            t.Check(project.FindImage(bare).Original == null && project.AddImage(new byte[] { 1, 1, 2, 3 }, ".png", tiff, ".tif") == bare && Same(project.FindImage(bare).Original, tiff),
                "une image déjà au magasin sans son original le reçoit quand on la réimporte");
            t.Check(project.AddImage(screen, ".png") == id && Same(project.FindImage(id).Original, tiff), "réimportée sans original, elle garde celui qu'elle a");

            // Le .plot : une entrée « originals/ », relue à l'ouverture ; rien dans la sauvegarde de secours.
            var dir = Path.Combine(Path.GetTempPath(), "marabook-tests-c105-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var item = project.Category(Project.KeyWritings).Children[0];
                item.Document = TextDocument.FromPlainText("Une image :");
                item.Document.Paragraphs[0].Runs.Add(new TextRun { ImageId = id });
                var path = Path.Combine(dir, "encres.plot");
                PlotFile.Save(project, path);
                using (var archive = ZipFile.OpenRead(path))
                    t.Check(archive.GetEntry("originals/" + id + ".tif") != null && archive.GetEntry("originals/" + bare + ".tif") == null && archive.GetEntry("images/" + id + ".png") != null,
                        "le .plot porte l'original sous l'identifiant de l'image — et seulement pour une image que le projet cite");
                var back = PlotFile.Load(path, new List<string>());
                var loaded = back.FindImage(id);
                t.Check(loaded != null && Same(loaded.Bytes, screen) && Same(loaded.Original, tiff) && loaded.OriginalExtension == ".tif", "rouvert, le projet retrouve l'image ET son original");
                var rescue = Path.Combine(dir, "secours.plot");
                PlotFile.Save(project, rescue, true);
                using (var archive = ZipFile.OpenRead(rescue))
                {
                    var any = false;
                    foreach (var entry in archive.Entries) if (entry.FullName.StartsWith("originals/", StringComparison.Ordinal) || entry.FullName.StartsWith("images/", StringComparison.Ordinal)) any = true;
                    t.Check(!any, "la sauvegarde de secours (textes seuls) n'emporte ni les images ni leurs originaux");
                }
                t.Check(PlotReadme.Text(48).Contains("originals/"), "le LISEZMOI du .plot dit ce qu'est « originals/ »");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        private static void InksInPdf(Harness t)
        {
            var saved = Platform.Images;
            var codec = new ImagesLotATests.FakeCodec { Rgb = new byte[] { 200, 10, 10, 10, 200, 10, 10, 10, 200, 90, 90, 90 } };
            Platform.Images = codec;
            try
            {
                var icc = IccProfiles.Embedded();
                var cmyk = new PdfExportOptions { Cmyk = true, IccProfile = icc == null ? null : icc.Bytes };
                var pdfx = new PdfExportOptions { Cmyk = true, PdfX = true, Title = "Essai", IccProfile = icc == null ? null : icc.Bytes };
                var project = Project.CreateNew();
                var id = project.AddImage(new byte[] { 9, 8, 7, 6, 5 }, ".png", ImagesLotATests.TiffFile(3, 1, new[] { 8, 8, 8, 8 }, 1, 5, ThreeInks), ".tif");

                var text = ImagesLotATests.BuildPdf(project, cmyk, ImagesLotATests.Run(id, 150, 50));
                var pdf = PdfLite.Read(Latin.GetBytes(text));
                var images = ImagesOf(pdf);
                t.Check(codec.Decodes == 0 && images.Count == 1 && pdf.Name(images[0].Dict, "ColorSpace") == "DeviceCMYK" && (double)pdf.Get(images[0].Dict, "Width") == 3 && Same(pdf.Decode(images[0]), ThreeInks),
                    "un TIFF CMJN dans un PDF en CMJN : ses encres d'origine, octet pour octet — rien n'est séparé une seconde fois");
                t.Check(Same(pdf.Decode(images[0]), ThreeInks) && pdf.Decode(images[0])[11] == 255 && pdf.Decode(images[0])[8] == 0, "…son noir reste sur le noir seul (0 0 0 100), ce qu'aucune séparation ne rendrait");
                var report = PdfXInspector.Inspect(Latin.GetBytes(ImagesLotATests.BuildPdf(project, pdfx, ImagesLotATests.Run(id, 150, 50))));
                t.Check(report.Conforms, "…et en PDF/X-1a le fichier reste conforme (" + string.Join(" ", report.Problems.ToArray()) + ")");

                // En RVB, c'est l'image d'écran qui part, comme toute image.
                text = ImagesLotATests.BuildPdf(project, new PdfExportOptions(), ImagesLotATests.Run(id, 150, 50));
                t.Check(codec.Decodes == 1 && text.Contains("/ColorSpace /DeviceRGB") && !text.Contains("/DeviceCMYK"), "dans un PDF en RVB, c'est sa version d'écran qui part");

                // Avec un alpha : un masque doux, ou — en PDF/X — l'encre qui s'efface.
                var veiled = project.AddImage(new byte[] { 4, 4, 4, 4 }, ".png",
                    ImagesLotATests.TiffFile(2, 1, new[] { 8, 8, 8, 8, 8 }, 1, 5, new byte[] { 255, 0, 0, 0, 255, 0, 200, 0, 100, 0 }, 1, 2), ".tif");
                text = ImagesLotATests.BuildPdf(project, cmyk, ImagesLotATests.Run(veiled, 100, 50));
                pdf = PdfLite.Read(Latin.GetBytes(text));
                images = ImagesOf(pdf);
                PdfStream ink = null, mask = null;
                foreach (var image in images) { if (pdf.Name(image.Dict, "ColorSpace") == "DeviceCMYK") ink = image; else mask = image; }
                t.Check(images.Count == 2 && ink != null && mask != null && ink.Dict.ContainsKey("SMask") && Same(pdf.Decode(ink), new byte[] { 255, 0, 0, 0, 0, 200, 0, 100 }) && Same(pdf.Decode(mask), new byte[] { 255, 0 }),
                    "un TIFF CMJN à transparence : ses encres, et son alpha en masque doux");
                text = ImagesLotATests.BuildPdf(project, pdfx, ImagesLotATests.Run(veiled, 100, 50));
                pdf = PdfLite.Read(Latin.GetBytes(text));
                images = ImagesOf(pdf);
                t.Check(images.Count == 1 && !images[0].Dict.ContainsKey("SMask") && Same(pdf.Decode(images[0]), new byte[] { 255, 0, 0, 0, 0, 0, 0, 0 }), "…en PDF/X-1a, pas de masque : là où l'image est transparente, il n'y a plus d'encre");

                // Au-delà de 450 ppp, les encres sont ramenées à 300 ppp comme toute image.
                var wide = new byte[3000 * 2 * 4];
                for (var i = 0; i < wide.Length; i += 4) { wide[i] = 100; wide[i + 3] = (byte)(i / 4 % 3000 < 1500 ? 0 : 200); }
                var big = project.AddImage(new byte[] { 7, 7, 7 }, ".png", ImagesLotATests.TiffFile(3000, 2, new[] { 8, 8, 8, 8 }, 1, 5, wide), ".tif");
                text = ImagesLotATests.BuildPdf(project, cmyk, ImagesLotATests.Run(big, 480, 20)); // 3 000 px sur 5 pouces : 600 ppp
                pdf = PdfLite.Read(Latin.GetBytes(text));
                images = ImagesOf(pdf);
                var shrunk = images.Count == 1 ? pdf.Decode(images[0]) : null;
                t.Check(images.Count == 1 && (double)pdf.Get(images[0].Dict, "Width") == 1500 && (double)pdf.Get(images[0].Dict, "Height") == 1 && shrunk != null && shrunk.Length == 6000 && shrunk[0] == 100 && shrunk[3] == 0 && shrunk[5999] == 200,
                    "600 ppp : les encres sont ramenées à 300 ppp (1 500 px), par moyenne — un aplat reste un aplat");

                // Un original qui ne se relit pas : l'image suit la voie de toutes les autres.
                var broken = project.AddImage(new byte[] { 3, 3, 3, 3, 3, 3 }, ".png", new byte[] { (byte)'I', (byte)'I', 42, 0, 8, 0, 0, 0, 0, 0 }, ".tif");
                var before = codec.Decodes;
                text = ImagesLotATests.BuildPdf(project, cmyk, ImagesLotATests.Run(broken, 100, 100));
                t.Check(codec.Decodes == before + 1 && text.Contains("/DeviceCMYK"), "un original illisible ne perd pas l'image : elle est séparée depuis sa version d'écran");
            }
            finally { Platform.Images = saved; }
        }
    }
}
