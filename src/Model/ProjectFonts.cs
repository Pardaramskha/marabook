using System;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace Marabook.Model
{
    /// <summary>Une face de police INCORPORÉE au projet : la famille sous laquelle le projet la demande,
    /// la graisse et le style que son fichier porte, et le nom de ce fichier dans Project.FontFiles
    /// (l'entrée « fonts/&lt;fichier&gt; » du .plot).</summary>
    public sealed class ProjectFontFace
    {
        public string Family = "";
        public int Weight = 400;
        public bool Italic;
        public bool Variable; // un seul fichier pour toutes les graisses : le gras est épaissi par nous
        public string File = "";
    }

    /// <summary>L'INCORPORATION DES POLICES (2.0.0, 04/12/2026, Rémi) : « dans TEST SGF j'ai tout mon corps en
    /// EB Garamond, sauf que mon mac en porte une version différente, ce qui casse complètement mes mises
    /// en page ». Quand Project.EmbedFonts est posé, le .plot emporte les fichiers des polices que le
    /// projet emploie ; à l'ouverture, Marabook compose avec CES fichiers-là, avant toute police du poste
    /// — sans rien installer dans le système : la police du poste reste celle des autres logiciels.
    /// Une famille déjà incorporée n'est JAMAIS reprise au poste (c'est tout l'objet : la version du
    /// projet fait foi) ; une famille que le projet n'emploie plus quitte le fichier à l'enregistrement.
    /// Ici, le cœur : l'inventaire, le choix d'une face, le rangement. La lecture des fichiers du poste
    /// et le dessin sont à la vue (ProjectFontStore).</summary>
    public static class ProjectFonts
    {
        /// <summary>Les familles que le projet emploie : celles des styles, des passages et des notes
        /// (FontAudit), plus celles des folios, en-têtes et pieds de page. Distinctes, sans casse.</summary>
        public static List<string> Families(Project project)
        {
            var families = FontAudit.UsedFamilies(project);
            if (project == null) return families;
            Add(families, project.Page == null ? null : project.Page.FooterFont);
            foreach (var item in project.AllItems())
            {
                if (item.Page != null) Add(families, item.Page.FooterFont);
                if (item.Book != null && item.Book.Template != null) Add(families, item.Book.Template.FooterFont);
                foreach (var decor in new[] { item.Header, item.Footer, item.HeaderRecto, item.FooterRecto, item.HeaderVerso, item.FooterVerso })
                    if (decor != null) Add(families, decor.FontFamily);
            }
            return families;
        }

        private static void Add(List<string> families, string family)
        {
            if (string.IsNullOrEmpty(family)) return;
            family = family.Trim();
            if (family.Length == 0) return;
            foreach (var known in families)
                if (string.Equals(known, family, StringComparison.OrdinalIgnoreCase)) return;
            families.Add(family);
        }

        /// <summary>Les graisses à chercher pour une famille : le maigre et le gras toujours, plus celles
        /// que les styles du projet lui demandent (« Demi-gras », « Léger »…). Croissantes.</summary>
        public static List<int> Weights(Project project, string family)
        {
            var weights = new List<int> { TextWeights.Normal, TextWeights.Bold };
            if (project != null && project.Styles != null)
                foreach (var style in project.Styles.Styles)
                {
                    if (string.IsNullOrEmpty(style.FontFamily) || !string.Equals(style.FontFamily.Trim(), (family ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                    var weight = style.EffectiveWeight();
                    if (!weights.Contains(weight)) weights.Add(weight);
                }
            weights.Sort();
            return weights;
        }

        public static bool Has(Project project, string family)
        {
            if (project == null || string.IsNullOrEmpty(family)) return false;
            foreach (var face in project.FontFaces) if (Same(face.Family, family)) return true;
            return false;
        }

        public static List<ProjectFontFace> FacesOf(Project project, string family)
        {
            var faces = new List<ProjectFontFace>();
            if (project != null && !string.IsNullOrEmpty(family))
                foreach (var face in project.FontFaces) if (Same(face.Family, family)) faces.Add(face);
            return faces;
        }

        /// <summary>La face incorporée qui sert au mieux cette demande : le bon style d'abord (une
        /// italique pour de l'italique), puis la graisse la plus proche — à égalité, la plus maigre
        /// pour une demande maigre, la plus grasse pour une demande grasse. Null si la famille n'est
        /// pas incorporée.</summary>
        public static ProjectFontFace Best(IEnumerable<ProjectFontFace> faces, string family, int weight, bool italic)
        {
            ProjectFontFace best = null;
            long bestScore = long.MaxValue;
            if (faces == null || string.IsNullOrEmpty(family)) return null;
            foreach (var face in faces)
            {
                if (!Same(face.Family, family)) continue;
                long score = (face.Italic == italic ? 0 : 100000) + Math.Abs(face.Weight - weight) * 10;
                if (weight <= 500 ? face.Weight > weight : face.Weight < weight) score += 1; // à égalité de distance : du bon côté
                if (score < bestScore) { bestScore = score; best = face; }
            }
            return best;
        }

        /// <summary>Le nom de fichier d'une police dans le projet : le début de son empreinte — deux
        /// fois le même fichier ne pèse qu'une fois, et un fichier ne change jamais sous son nom.</summary>
        public static string FileName(byte[] bytes, string extension)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes), 0, 10).Replace("-", "").ToLowerInvariant() + (extension ?? ".ttf");
        }

        /// <summary>Range une face dans le projet. Faux si cette famille a déjà ce fichier (demander le
        /// demi-gras d'une famille qui n'en a pas rend le fichier du maigre : il ne s'ajoute qu'une fois).</summary>
        public static bool Add(Project project, string family, int weight, bool italic, bool variable, byte[] bytes, string extension)
        {
            if (project == null || string.IsNullOrEmpty(family) || bytes == null || bytes.Length == 0) return false;
            var file = FileName(bytes, extension);
            foreach (var face in project.FontFaces)
                if (Same(face.Family, family) && face.File == file) return false;
            project.FontFiles[file] = bytes;
            project.FontFaces.Add(new ProjectFontFace { Family = family.Trim(), Weight = weight, Italic = italic, Variable = variable, File = file });
            return true;
        }

        /// <summary>Retire les familles que le projet n'emploie plus, les faces dont le fichier manque,
        /// et les fichiers qu'aucune face ne demande. Vrai si quelque chose est parti.</summary>
        public static bool Prune(Project project, IList<string> used)
        {
            if (project == null) return false;
            var changed = false;
            for (var i = project.FontFaces.Count - 1; i >= 0; i--)
            {
                var face = project.FontFaces[i];
                var wanted = false;
                if (used != null) foreach (var family in used) if (Same(family, face.Family)) { wanted = true; break; }
                if (wanted && project.FontFiles.ContainsKey(face.File)) continue;
                project.FontFaces.RemoveAt(i);
                changed = true;
            }
            var orphans = new List<string>();
            foreach (var file in project.FontFiles.Keys)
            {
                var referenced = false;
                foreach (var face in project.FontFaces) if (face.File == file) { referenced = true; break; }
                if (!referenced) orphans.Add(file);
            }
            foreach (var file in orphans) { project.FontFiles.Remove(file); changed = true; }
            return changed;
        }

        /// <summary>Plus rien d'incorporé (la bascule coupée).</summary>
        public static bool Clear(Project project)
        {
            if (project == null || (project.FontFaces.Count == 0 && project.FontFiles.Count == 0)) return false;
            project.FontFaces.Clear();
            project.FontFiles.Clear();
            return true;
        }

        /// <summary>Le poids des fichiers d'une famille dans le projet (chaque fichier compté une fois).</summary>
        public static long BytesOf(Project project, string family)
        {
            long total = 0;
            if (project == null) return 0;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var face in project.FontFaces)
            {
                byte[] bytes;
                if (!Same(face.Family, family) || !seen.Add(face.File) || !project.FontFiles.TryGetValue(face.File, out bytes) || bytes == null) continue;
                total += bytes.Length;
            }
            return total;
        }

        public static long TotalBytes(Project project)
        {
            long total = 0;
            if (project != null) foreach (var bytes in project.FontFiles.Values) if (bytes != null) total += bytes.Length;
            return total;
        }

        /// <summary>« Maigre », « Gras italique », « Graisse 500 »… : une face telle qu'on la dit.</summary>
        public static string FaceLabel(int weight, bool italic, bool variable)
        {
            if (variable) return italic ? "Variable italique" : "Variable";
            var name = weight == TextWeights.Normal ? "Maigre" : weight == TextWeights.Bold ? "Gras" : weight == 300 ? "Léger" : weight == 500 ? "Médium" : weight == 600 ? "Demi-gras" : weight == 800 ? "Extra-gras" : weight == 900 ? "Noir" : weight == 200 ? "Extra-léger" : weight == 100 ? "Fin" : "Graisse " + weight;
            return italic ? (weight == TextWeights.Normal ? "Italique" : name + " italique") : name;
        }

        private static bool Same(string a, string b)
        {
            return !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
        }
    }
}
