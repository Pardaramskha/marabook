using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Marabook.Model;
using Marabook.Persistence;
using Marabook.Print;

namespace Marabook.Tests
{
    /// <summary>C98 — 2.0.0 (04/12) : l'incorporation des polices, vue du cœur — lire un fichier de police
    /// (famille, graisse, italique, collection .ttc et sortie d'une face), l'inventaire des familles du
    /// projet, le choix de la face qui sert une demande, le rangement sans doublon, et l'aller-retour
    /// par le .plot (v48) : bascule, faces, fichiers au bit près, rien dans le secours.</summary>
    public static class ProjectFontsTests
    {
        public static void Run(Harness t)
        {
            t.Suite("C98 — polices incorporées : fichiers de police, choix d'une face, aller-retour par le .plot");
            var regularPath = FindAsset(Path.Combine("assets", Path.Combine("fonts", "EBGaramond-Regular.ttf")));
            var boldPath = FindAsset(Path.Combine("assets", Path.Combine("fonts", "EBGaramond-Bold.ttf")));
            if (regularPath == null || boldPath == null) { t.Check(false, "assets/fonts/EBGaramond-*.ttf introuvables depuis " + AppContext.BaseDirectory); return; }
            var regular = File.ReadAllBytes(regularPath);
            var bold = File.ReadAllBytes(boldPath);
            Files(t, regular, bold);
            Choice(t, regular, bold);
            RoundTrip(t, regular, bold);
        }

        private static void Files(Harness t, byte[] regular, byte[] bold)
        {
            t.Check(SfntTools.LooksLikeFont(regular) && !SfntTools.IsCollection(regular) && SfntTools.FaceCount(regular) == 1 && SfntTools.ExtensionOf(regular) == ".ttf", "un fichier TrueType se reconnaît : une face, « .ttf »");
            t.Check(!SfntTools.LooksLikeFont(null) && !SfntTools.LooksLikeFont(new byte[4]) && !SfntTools.LooksLikeFont(System.Text.Encoding.ASCII.GetBytes("ceci n'est pas une police")) && SfntTools.FaceCount(new byte[40]) == 0, "…et ce qui n'en est pas un, non");
            t.Check(SfntTools.FamilyNames(regular, 0).Exists(delegate(string name) { return name == "EB Garamond"; }), "son nom de famille se lit (« EB Garamond » : " + string.Join(", ", SfntTools.FamilyNames(regular, 0).ToArray()) + ")");
            t.Equal(400, SfntTools.WeightOf(regular, 0), "la graisse du maigre");
            t.Equal(700, SfntTools.WeightOf(bold, 0), "la graisse du gras");
            t.Check(!SfntTools.ItalicOf(regular, 0) && !SfntTools.IsVariable(regular, 0), "ni italique, ni variable");
            t.Check(ReferenceEquals(SfntTools.Extract(regular, 0), regular) && SfntTools.Extract(regular, 1) == null, "sortir la face d'un fichier simple rend le fichier ; une face qui n'existe pas, rien");

            // Une collection (.ttc) bâtie des deux fichiers : deux faces, chacune retrouvée par son nom et sa graisse.
            var collection = Collection(regular, bold);
            t.Check(SfntTools.IsCollection(collection) && SfntTools.FaceCount(collection) == 2 && SfntTools.ExtensionOf(collection) == ".ttc", "une collection se reconnaît : deux faces");
            t.Equal(1, SfntTools.FindFace(collection, new[] { "eb garamond" }, 700, false), "la face grasse de la collection (par le nom, sans casse, puis la graisse)");
            t.Equal(0, SfntTools.FindFace(collection, new[] { "EB Garamond" }, 400, false), "…et la maigre");
            t.Equal(-1, SfntTools.FindFace(collection, new[] { "Une autre famille" }, 400, false), "aucune face pour un autre nom");
            var extracted = SfntTools.Extract(collection, 1);
            t.Check(extracted != null && !SfntTools.IsCollection(extracted) && SfntTools.FaceCount(extracted) == 1 && SfntTools.WeightOf(extracted, 0) == 700
                && SfntTools.FamilyNames(extracted, 0).Contains("EB Garamond"), "la face sortie de la collection est un fichier autonome : son nom, sa graisse");
            var parsed = extracted == null ? null : TrueTypeFont.Load(extracted, 0, "repli");
            var original = TrueTypeFont.Load(bold, 0, "repli");
            t.Check(parsed != null && parsed.WeightClass == 700 && parsed.UnitsPerEm == original.UnitsPerEm && parsed.Ascender == original.Ascender && parsed.PostScriptName == original.PostScriptName,
                "…que le lecteur de polices du PDF lit comme l'original (cadratin, ascendante, nom PostScript)");
            var truncated = new byte[collection.Length / 3];
            Array.Copy(collection, truncated, truncated.Length);
            t.Check(SfntTools.Extract(truncated, 1) == null && SfntTools.FamilyNames(truncated, 1).Count == 0, "un fichier tronqué ne lève rien : pas de face, pas de nom");
        }

        private static void Choice(Harness t, byte[] regular, byte[] bold)
        {
            var project = Project.CreateNew();
            t.Check(!project.EmbedFonts && project.FontFaces.Count == 0 && project.FontFiles.Count == 0, "un projet neuf n'incorpore rien (la bascule est coupée d'office)");
            var families = ProjectFonts.Families(project);
            t.Check(families.Count > 0 && families.Contains(project.Page.FooterFont), "l'inventaire compte les styles et la police des folios (" + string.Join(", ", families.ToArray()) + ")");
            project.Styles.Styles[0].FontFamily = "EB Garamond";
            project.Styles.Styles[0].Weight = null;
            project.Styles.Styles[0].Bold = false;
            t.Check(ProjectFonts.Families(project).Contains("EB Garamond"), "…et une famille posée sur un style");
            var weights = ProjectFonts.Weights(project, "eb garamond");
            t.Check(weights.Count == 2 && weights[0] == 400 && weights[1] == 700, "les graisses à chercher : le maigre et le gras toujours");

            t.Check(ProjectFonts.Add(project, "EB Garamond", 400, false, false, regular, ".ttf"), "une face se range dans le projet");
            t.Check(!ProjectFonts.Add(project, "eb garamond", 500, false, false, regular, ".ttf"), "le même fichier pour la même famille ne se range qu'une fois (un demi-gras qui rend le fichier du maigre)");
            t.Check(ProjectFonts.Add(project, "EB Garamond", 700, false, false, bold, ".ttf") && project.FontFaces.Count == 2 && project.FontFiles.Count == 2, "le gras à côté : deux faces, deux fichiers");
            t.Check(!ProjectFonts.Add(project, "EB Garamond", 400, false, false, null, ".ttf") && !ProjectFonts.Add(project, "", 400, false, false, regular, ".ttf"), "ni fichier vide, ni famille sans nom");
            t.Equal((long)regular.Length + bold.Length, ProjectFonts.BytesOf(project, "EB GARAMOND"), "le poids d'une famille : ses fichiers");
            t.Equal((long)regular.Length + bold.Length, ProjectFonts.TotalBytes(project), "le poids de tout ce qui est incorporé");
            t.Check(ProjectFonts.FileName(regular, ".ttf") == ProjectFonts.FileName((byte[])regular.Clone(), ".ttf") && ProjectFonts.FileName(regular, ".ttf") != ProjectFonts.FileName(bold, ".ttf")
                && ProjectFonts.FileName(regular, ".ttf").EndsWith(".ttf"), "le nom d'un fichier est son empreinte : le même contenu, le même nom");

            Func<int, bool, int> best = delegate(int weight, bool italic) { var face = ProjectFonts.Best(project.FontFaces, "eb garamond", weight, italic); return face == null ? -1 : face.Weight; };
            t.Equal(400, best(400, false), "le maigre pour du maigre");
            t.Equal(700, best(700, false), "le gras pour du gras");
            t.Equal(400, best(500, false), "le médium, à 100 du maigre et 200 du gras : le maigre");
            t.Equal(700, best(600, false), "le demi-gras, à 100 du gras : le gras");
            t.Equal(400, best(400, true), "de l'italique sans face italique : le maigre (il sera penché)");
            t.Check(ProjectFonts.Best(project.FontFaces, "Autre", 400, false) == null && ProjectFonts.Best(null, "EB Garamond", 400, false) == null, "une famille qui n'est pas incorporée : rien, le poste répondra");
            // Avec une italique : elle passe avant toute droite, même plus proche en graisse.
            ProjectFonts.Add(project, "EB Garamond", 400, true, false, Tweaked(regular), ".ttf");
            var slanted = ProjectFonts.Best(project.FontFaces, "EB Garamond", 700, true);
            t.Check(slanted != null && slanted.Italic && slanted.Weight == 400, "du gras italique avec une italique maigre et un gras droit : l'italique d'abord");
            t.Check(ProjectFonts.Has(project, "eb garamond") && !ProjectFonts.Has(project, "Autre") && ProjectFonts.FacesOf(project, "EB Garamond").Count == 3, "le projet sait ce qu'il emporte");
            t.Check(ProjectFonts.FaceLabel(400, false, false) == "Maigre" && ProjectFonts.FaceLabel(400, true, false) == "Italique" && ProjectFonts.FaceLabel(700, true, false) == "Gras italique"
                && ProjectFonts.FaceLabel(600, false, false) == "Demi-gras" && ProjectFonts.FaceLabel(400, false, true) == "Variable" && ProjectFonts.FaceLabel(450, false, false) == "Graisse 450", "les faces se disent : Maigre, Italique, Gras italique, Demi-gras, Variable");

            // Ce qui ne sert plus s'en va.
            t.Check(!ProjectFonts.Prune(project, ProjectFonts.Families(project)) && project.FontFaces.Count == 3, "tant que le projet emploie la famille, rien ne part");
            project.Styles.Styles[0].FontFamily = "Times New Roman";
            t.Check(ProjectFonts.Prune(project, ProjectFonts.Families(project)) && project.FontFaces.Count == 0 && project.FontFiles.Count == 0, "la famille ne sert plus : ses faces et ses fichiers quittent le projet");
            ProjectFonts.Add(project, "Times New Roman", 400, false, false, regular, ".ttf");
            project.FontFiles["orphelin.ttf"] = bold;
            t.Check(ProjectFonts.Prune(project, ProjectFonts.Families(project)) && project.FontFiles.Count == 1 && !project.FontFiles.ContainsKey("orphelin.ttf"), "un fichier qu'aucune face ne demande part aussi");
            t.Check(ProjectFonts.Clear(project) && project.FontFaces.Count == 0 && project.FontFiles.Count == 0 && !ProjectFonts.Clear(project), "la bascule coupée : plus rien d'incorporé");
        }

        private static void RoundTrip(Harness t, byte[] regular, byte[] bold)
        {
            var dir = Path.Combine(Path.GetTempPath(), "marabook-tests-c98-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var project = Project.CreateNew();
                project.Styles.Styles[0].FontFamily = "EB Garamond";
                project.EmbedFonts = true;
                ProjectFonts.Add(project, "EB Garamond", 400, false, false, regular, ".ttf");
                ProjectFonts.Add(project, "EB Garamond", 700, false, true, bold, ".ttf");
                var path = Path.Combine(dir, "polices.plot");
                PlotFile.Save(project, path);
                var entries = Entries(path);
                t.Equal(2, entries.FindAll(delegate(string name) { return name.StartsWith("fonts/", StringComparison.Ordinal); }).Count, "le .plot emporte les deux fichiers de police (entrées « fonts/ »)");
                var warnings = new List<string>();
                var loaded = PlotFile.Load(path, warnings);
                t.Equal(49, loaded.LoadedFormatVersion, "le format du jour (v49, la table des matières réglable)");
                t.Check(loaded.EmbedFonts && loaded.FontFaces.Count == 2 && loaded.FontFiles.Count == 2 && warnings.Count == 0, "relu : la bascule, deux faces, deux fichiers, sans réserve");
                var back = ProjectFonts.Best(loaded.FontFaces, "EB Garamond", 700, false);
                t.Check(back != null && back.Weight == 700 && back.Variable && !back.Italic && Same(loaded.FontFiles[back.File], bold), "…le gras, sa marque « variable », son fichier au bit près");
                var thin = ProjectFonts.Best(loaded.FontFaces, "EB Garamond", 400, false);
                t.Check(thin != null && thin.Weight == 400 && !thin.Variable && Same(loaded.FontFiles[thin.File], regular), "…le maigre de même");
                t.Check(PlotAnalysis.Analyze(path, loaded).Sections.Exists(delegate(PlotAnalysis.Section section) { return section.Details.Exists(delegate(PlotAnalysis.Detail detail) { return detail.Name == "Polices incorporées" && detail.Bytes > 0; }); }),
                    "l'analyseur de .plot pèse les polices incorporées");

                // Le secours (textes seuls) n'emporte pas les polices, comme il n'emporte pas les images.
                var rescue = Path.Combine(dir, "secours.plot");
                PlotFile.Save(project, rescue, true);
                t.Equal(0, Entries(rescue).FindAll(delegate(string name) { return name.StartsWith("fonts/", StringComparison.Ordinal); }).Count, "le secours (textes seuls) n'emporte pas les fichiers de police");
                var rescued = PlotFile.Load(rescue, warnings = new List<string>());
                t.Check(rescued.EmbedFonts && rescued.FontFaces.Count == 0 && warnings.Count > 0, "…relu, la bascule tient, les faces sans fichier sont oubliées et le dire : le prochain enregistrement les reprendra au poste");

                // Bascule coupée : rien dans le fichier, même s'il reste des octets en mémoire.
                project.EmbedFonts = false;
                var plain = Path.Combine(dir, "sans.plot");
                PlotFile.Save(project, plain);
                var without = PlotFile.Load(plain);
                t.Check(Entries(plain).FindAll(delegate(string name) { return name.StartsWith("fonts/", StringComparison.Ordinal); }).Count == 0 && !without.EmbedFonts && without.FontFaces.Count == 0 && without.FontFiles.Count == 0,
                    "bascule coupée : aucune police dans le fichier");
                t.Check(new FileInfo(plain).Length < new FileInfo(path).Length, "…qui pèse moins lourd");
            }
            finally { Directory.Delete(dir, true); }
        }

        private static bool Same(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (var i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        /// <summary>Le même fichier à un octet près (en fin de fichier) : une autre empreinte.</summary>
        private static byte[] Tweaked(byte[] font)
        {
            var copy = new byte[font.Length + 4];
            Array.Copy(font, copy, font.Length);
            copy[copy.Length - 1] = 1;
            return copy;
        }

        private static List<string> Entries(string path)
        {
            var names = new List<string>();
            using (var archive = ZipFile.OpenRead(path))
                foreach (var entry in archive.Entries) names.Add(entry.FullName);
            return names;
        }

        /// <summary>Une collection .ttc de deux polices : l'en-tête « ttcf », puis chaque fichier posé
        /// entier, les décalages de ses tables repoussés d'autant.</summary>
        private static byte[] Collection(byte[] first, byte[] second)
        {
            var header = 12 + 2 * 4;
            var firstAt = header;
            var secondAt = (firstAt + first.Length + 3) & ~3;
            var result = new byte[secondAt + second.Length];
            result[0] = (byte)'t'; result[1] = (byte)'t'; result[2] = (byte)'c'; result[3] = (byte)'f';
            Put32(result, 4, 0x00010000);
            Put32(result, 8, 2);
            Put32(result, 12, (uint)firstAt);
            Put32(result, 16, (uint)secondAt);
            Place(result, first, firstAt);
            Place(result, second, secondAt);
            return result;
        }

        private static void Place(byte[] target, byte[] font, int at)
        {
            Array.Copy(font, 0, target, at, font.Length);
            var tables = (font[4] << 8) | font[5];
            for (var i = 0; i < tables; i++)
            {
                var record = at + 12 + i * 16;
                var offset = ((uint)target[record + 8] << 24) | ((uint)target[record + 9] << 16) | ((uint)target[record + 10] << 8) | target[record + 11];
                Put32(target, record + 8, offset + (uint)at);
            }
        }

        private static void Put32(byte[] data, int at, uint value)
        {
            data[at] = (byte)(value >> 24);
            data[at + 1] = (byte)(value >> 16);
            data[at + 2] = (byte)(value >> 8);
            data[at + 3] = (byte)value;
        }

        private static string FindAsset(string relative)
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            for (var i = 0; i < 8 && dir != null; i++, dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, relative);
                if (File.Exists(candidate)) return candidate;
            }
            return null;
        }
    }
}
