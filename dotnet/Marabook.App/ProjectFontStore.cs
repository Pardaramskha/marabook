using System;
using System.Collections.Generic;
using System.IO;
using Avalonia.Media;
using Marabook.Model;
using Marabook.Print;

namespace Marabook.App
{
    /// <summary>LES POLICES INCORPORÉES, côté vue (2.0.0, 04/12/2026) : ce que le cœur (ProjectFonts) ne
    /// peut pas faire seul — LIRE sur le poste les fichiers des polices que le projet emploie
    /// (Sync, à la bascule et à chaque enregistrement), et les SERVIR au moteur de polices à la place de
    /// celles du poste (Serve, appelé par AvaloniaFontEngine.Resolve avant toute recherche par nom).
    ///
    /// Rien n'est installé dans le système : chaque fichier devient une face en mémoire, pour Marabook
    /// seul. C'est ce qui règle le cas d'une même famille en deux versions sur deux postes — et ce qui
    /// laisse les autres logiciels du poste avec leur police à eux.</summary>
    public static class ProjectFontStore
    {
        private static Project _project; // le projet ouvert, s'il emporte des polices
        private static readonly Dictionary<string, IGlyphTypeface> _glyphs = new Dictionary<string, IGlyphTypeface>(StringComparer.Ordinal);
        private static readonly List<Stream> _streams = new List<Stream>(); // gardés ouverts : le moteur peut y relire

        /// <summary>Ce que le moteur reçoit pour une demande : la face du projet, son fichier, ses glyphes.</summary>
        public sealed class Served
        {
            public ProjectFontFace Face;
            public byte[] Bytes;
            public IGlyphTypeface Glyphs;
            public bool EmulateBold; // fichier variable : le gras est la face maigre épaissie par nous (comme pour une police du poste)
        }

        /// <summary>Le projet dont les polices servent désormais (null : aucun). À l'ouverture d'un
        /// projet, à la bascule, après une synchronisation. Les faces déjà résolues sont oubliées.</summary>
        public static void Use(Project project)
        {
            lock (_glyphs)
            {
                _project = project != null && project.EmbedFonts && project.FontFaces.Count > 0 ? project : null;
                _glyphs.Clear();
                _streams.Clear();
            }
            AvaloniaFontEngine.InvalidateFaces();
        }

        /// <summary>Vrai quand le projet ouvert compose avec ses propres polices.</summary>
        public static bool Active { get { return _project != null; } }

        /// <summary>La face incorporée pour cette demande, ou null (famille non incorporée, fichier
        /// illisible) — le moteur cherche alors sur le poste, comme avant.</summary>
        public static Served Serve(string family, int weight, bool italic)
        {
            var project = _project;
            if (project == null || string.IsNullOrEmpty(family)) return null;
            ProjectFontFace face;
            byte[] bytes;
            try
            {
                face = ProjectFonts.Best(project.FontFaces, family, weight, italic);
                if (face == null || !project.FontFiles.TryGetValue(face.File, out bytes) || bytes == null) return null;
            }
            catch (InvalidOperationException) { return null; } // la liste change sous nous (synchronisation) : au prochain tour
            // Les mêmes simulations que pour une police du poste : l'italique penchée quand la famille
            // n'en a pas, le gras épaissi — par le moteur pour un fichier ordinaire, par nous pour un
            // fichier variable (demander le gras au moteur y règle l'axe de TOUT le fichier, 29/09).
            var simulations = FontSimulations.None;
            var emulateBold = false;
            if (italic && !face.Italic) simulations |= FontSimulations.Oblique;
            if (weight >= 600 && face.Weight < 600)
            {
                if (face.Variable) emulateBold = true;
                else simulations |= FontSimulations.Bold;
            }
            var key = face.File + "|" + (int)simulations;
            IGlyphTypeface glyphs;
            lock (_glyphs)
            {
                if (!_glyphs.TryGetValue(key, out glyphs))
                {
                    glyphs = null;
                    try
                    {
                        var stream = new MemoryStream(bytes, false);
                        if (TryCreate(stream, simulations, out glyphs) && glyphs != null) _streams.Add(stream);
                        else glyphs = null;
                    }
                    catch (Exception) { glyphs = null; }
                    _glyphs[key] = glyphs; // null retenu : un fichier illisible n'est pas réessayé à chaque mot
                }
            }
            return glyphs == null ? null : new Served { Face = face, Bytes = bytes, Glyphs = glyphs, EmulateBold = emulateBold };
        }

        private static object _platform;
        private static System.Reflection.MethodInfo _create;
        private static bool _createSought;

        /// <summary>Une face à partir d'un fichier en mémoire. Le gestionnaire de polices de la plate-forme
        /// sait le faire (TryCreateGlyphTypeface(Stream, FontSimulations, out IGlyphTypeface)), mais
        /// Avalonia 11 garde ce chemin hors de son API publique : par réflexion, comme le flux d'une
        /// face (AvaloniaFontEngine.FontStreamOf). Introuvable un jour : faux, et la police du poste sert.</summary>
        private static bool TryCreate(Stream stream, FontSimulations simulations, out IGlyphTypeface glyphs)
        {
            glyphs = null;
            if (!_createSought)
            {
                _createSought = true;
                const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                var property = typeof(FontManager).GetProperty("PlatformImpl", any);
                _platform = property == null ? null : property.GetValue(FontManager.Current, null);
                if (_platform != null)
                {
                    var candidates = new List<System.Reflection.MethodInfo>(_platform.GetType().GetMethods(any));
                    foreach (var contract in _platform.GetType().GetInterfaces()) candidates.AddRange(contract.GetMethods());
                    foreach (var method in candidates)
                    {
                        if (!method.Name.EndsWith("TryCreateGlyphTypeface", StringComparison.Ordinal)) continue;
                        var parameters = method.GetParameters();
                        if (parameters.Length == 3 && parameters[0].ParameterType == typeof(Stream) && parameters[1].ParameterType == typeof(FontSimulations)) { _create = method; break; }
                    }
                }
            }
            if (_create == null) return false;
            var arguments = new object[] { stream, simulations, null };
            var made = _create.Invoke(_platform, arguments) as bool?;
            glyphs = arguments[2] as IGlyphTypeface;
            return made == true && glyphs != null;
        }

        /// <summary>Sonde : le chargement d'une police depuis la mémoire est disponible sur cette plate-forme.</summary>
        internal static bool CanLoadFromMemory
        {
            get { IGlyphTypeface none; try { TryCreate(new MemoryStream(new byte[0]), FontSimulations.None, out none); } catch (Exception) { } return _create != null; }
        }

        /// <summary>Une face lue sur le poste, prête à ranger dans le projet.</summary>
        public sealed class Captured
        {
            public int Weight;
            public bool Italic, Variable;
            public byte[] Bytes;
            public string Extension;
        }

        /// <summary>Les fichiers que le poste a pour cette famille : le maigre, le gras, leurs italiques
        /// et les graisses que les styles du projet demandent — chaque fichier une fois. Vide si la
        /// famille n'est pas installée ici.</summary>
        public static List<Captured> Capture(Project project, string family)
        {
            var captured = new List<Captured>();
            if (string.IsNullOrEmpty(family) || FontCatalog.Find(family.Trim()) == null) return captured;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var italic in new[] { false, true })
            {
                var style = italic ? FontStyle.Italic : FontStyle.Normal;
                bool variable;
                try { variable = AvaloniaFontEngine.IsVariableFamily(family, italic, new Typeface(new FontFamily(family), style, FontWeight.Normal)); }
                catch (Exception) { variable = false; }
                // Un fichier variable ne se demande JAMAIS en gras (29/09) : une seule face, la maigre.
                var weights = variable ? new List<int> { TextWeights.Normal } : ProjectFonts.Weights(project, family);
                foreach (var weight in weights)
                {
                    try
                    {
                        IGlyphTypeface glyphs;
                        if (!FontManager.Current.TryGetGlyphTypeface(new Typeface(new FontFamily(family), style, (FontWeight)weight), out glyphs) || glyphs == null) continue;
                        // Une face SIMULÉE (gras épaissi, italique penchée) n'a pas de fichier à elle : c'est celui d'une autre face.
                        if ((glyphs.FontSimulations & (FontSimulations.Bold | FontSimulations.Oblique)) != 0) continue;
                        byte[] bytes;
                        using (var stream = AvaloniaFontEngine.FontStreamOf(glyphs))
                        {
                            if (stream == null) continue;
                            using (var buffer = new MemoryStream())
                            {
                                stream.CopyTo(buffer);
                                bytes = buffer.ToArray();
                            }
                        }
                        if (!SfntTools.LooksLikeFont(bytes)) continue;
                        if (SfntTools.IsCollection(bytes))
                        {
                            // Une collection (.ttc) : la face qui porte ce nom en sort, en fichier autonome.
                            var index = SfntTools.FindFace(bytes, new[] { family, glyphs.FamilyName }, (int)glyphs.Weight, glyphs.Style != FontStyle.Normal);
                            bytes = index < 0 ? null : SfntTools.Extract(bytes, index);
                            if (bytes == null) continue;
                        }
                        var file = ProjectFonts.FileName(bytes, "");
                        if (!seen.Add(file)) continue;
                        captured.Add(new Captured
                        {
                            Weight = SfntTools.WeightOf(bytes, 0),
                            Italic = SfntTools.ItalicOf(bytes, 0),
                            Variable = SfntTools.IsVariable(bytes, 0),
                            Bytes = bytes,
                            Extension = SfntTools.ExtensionOf(bytes)
                        });
                    }
                    catch (Exception) { } // une face qui ne se lit pas : les autres suivent
                }
            }
            return captured;
        }

        /// <summary>Ce qu'une synchronisation a fait.</summary>
        public sealed class SyncReport
        {
            public List<string> Added = new List<string>();    // familles lues sur ce poste et rangées dans le projet
            public List<string> Absent = new List<string>();   // familles employées, ni incorporées ni installées ici
            public bool Changed;
        }

        /// <summary>Met les polices du projet d'accord avec ce qu'il emploie. Bascule coupée : plus rien
        /// d'incorporé. Bascule posée : les familles employées qui ne sont pas encore incorporées sont
        /// lues sur ce poste (une famille DÉJÀ incorporée n'est jamais relue : la version du projet
        /// fait foi), celles qui ne servent plus s'en vont. Puis le moteur est remis d'accord.</summary>
        public static SyncReport Sync(Project project)
        {
            var report = new SyncReport();
            if (project == null) return report;
            if (!project.EmbedFonts)
            {
                report.Changed = ProjectFonts.Clear(project);
            }
            else
            {
                var used = ProjectFonts.Families(project);
                report.Changed = ProjectFonts.Prune(project, used);
                foreach (var family in used)
                {
                    if (ProjectFonts.Has(project, family)) continue;
                    var added = false;
                    foreach (var face in Capture(project, family))
                        if (ProjectFonts.Add(project, family, face.Weight, face.Italic, face.Variable, face.Bytes, face.Extension)) added = true;
                    if (added) { report.Added.Add(family); report.Changed = true; }
                    else report.Absent.Add(family);
                }
            }
            if (report.Changed || Active != (project.EmbedFonts && project.FontFaces.Count > 0)) Use(project);
            return report;
        }

        /// <summary>Une ligne de la fenêtre « Polices du projet ».</summary>
        public sealed class Row
        {
            public string Family;
            public bool Embedded;   // déjà dans le projet
            public bool Installed;  // présente sur ce poste
            public List<string> Faces = new List<string>(); // « Maigre », « Italique », « Gras »…
            public int Files;
            public long Bytes;      // le poids de ses fichiers (ce qu'elle pèse, ou pèserait, dans le projet)
        }

        /// <summary>L'inventaire des polices que le projet emploie : pour chacune, ce qu'elle pèse dans
        /// le projet si elle y est, ce qu'elle y pèserait sinon (lu sur ce poste, rien n'est rangé).</summary>
        public static List<Row> Inventory(Project project)
        {
            var rows = new List<Row>();
            if (project == null) return rows;
            foreach (var family in ProjectFonts.Families(project))
            {
                var row = new Row { Family = family, Installed = FontCatalog.Find(family) != null };
                var faces = ProjectFonts.FacesOf(project, family);
                if (project.EmbedFonts && faces.Count > 0)
                {
                    row.Embedded = true;
                    faces.Sort(delegate(ProjectFontFace a, ProjectFontFace b) { return a.Italic != b.Italic ? (a.Italic ? 1 : -1) : a.Weight.CompareTo(b.Weight); });
                    foreach (var face in faces) row.Faces.Add(ProjectFonts.FaceLabel(face.Weight, face.Italic, face.Variable));
                    row.Files = faces.Count;
                    row.Bytes = ProjectFonts.BytesOf(project, family);
                }
                else
                {
                    var captured = Capture(project, family);
                    captured.Sort(delegate(Captured a, Captured b) { return a.Italic != b.Italic ? (a.Italic ? 1 : -1) : a.Weight.CompareTo(b.Weight); });
                    foreach (var face in captured)
                    {
                        row.Faces.Add(ProjectFonts.FaceLabel(face.Weight, face.Italic, face.Variable));
                        row.Bytes += face.Bytes.Length;
                    }
                    row.Files = captured.Count;
                }
                rows.Add(row);
            }
            return rows;
        }
    }
}
