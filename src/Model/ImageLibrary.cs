using System;
using System.Collections.Generic;

namespace Marabook.Model
{
    /// <summary>Un usage d'une image du projet.</summary>
    public sealed class ImageUse
    {
        public const string InText = "text";       // posée dans le texte d'un écrit
        public const string InSheet = "sheet";     // dans le corps d'une fiche
        public const string Tile = "tile";         // portrait d'une fiche, tuile ou couverture d'un élément
        public const string Encyclopedia = "encyclopedia"; // la couverture de l'Encyclopédie

        public string Role;
        public BinderItem Item; // null pour la couverture de l'Encyclopédie
        public TextRun Run;     // le run de l'image dans un écrit (null ailleurs)
        public bool InTrash;
        /// <summary>Les ppp effectifs de cet usage (écrits seulement) ; 0 = sans objet ou inconnus.</summary>
        public double Ppi;

        public string Describe()
        {
            var where = Item == null ? "" : "« " + (string.IsNullOrEmpty(Item.Title) ? "sans titre" : Item.Title) + " »";
            string text;
            switch (Role)
            {
                case InText: text = where; break;
                case InSheet: text = "fiche " + where; break;
                case Encyclopedia: text = "couverture de l'Encyclopédie"; break;
                default:
                    text = Item != null && Item.Kind == ItemKind.Sheet ? "portrait de " + where
                        : Item != null && Item.Kind == ItemKind.Book ? "couverture de " + where : "tuile de " + where;
                    break;
            }
            return InTrash ? text + " (corbeille)" : text;
        }
    }

    /// <summary>Une image du magasin, vue par la médiathèque.</summary>
    public sealed class LibraryImage
    {
        public string Id;
        public ProjectImage Image;
        /// <summary>Le nom que lui donnent ses usages (celui du fichier importé), ou « image sans nom ».</summary>
        public string Name;
        public readonly List<ImageUse> Uses = new List<ImageUse>();
        public int PixelWidth, PixelHeight;
        public bool IsVector;
        /// <summary>Les plus faibles ppp de ses usages dans les écrits ; 0 = aucun usage mesurable.</summary>
        public double MinPpi;
        /// <summary>Elle sert dans un écrit (les images fidèles : liens et ppp les concernent).</summary>
        public bool InTexts;
        public int LinkState;

        public bool Unused { get { return Uses.Count == 0; } }
        /// <summary>Ce qu'elle pèse dans le projet, son original d'imprimeur compris.</summary>
        public long Weight { get { return Image == null ? 0 : Image.Length + Image.PrintData.Length; } }
        public bool Readable { get { return IsVector || (PixelWidth > 0 && PixelHeight > 0); } }
    }

    /// <summary>LA MÉDIATHÈQUE DU PROJET (lot E des images, E1, 07/12/2026) :
    /// l'inventaire de toutes les images du magasin — où chacune sert, ce
    /// qu'elle pèse, sa résolution à l'impression là où elle est posée, son
    /// lien — et « remplacer partout ». Pure : la fenêtre ne fait que montrer.</summary>
    public static class ImageLibrary
    {
        public static bool IsInTrash(BinderItem item)
        {
            for (var at = item; at != null; at = at.Parent)
                if (at.IsCategory && at.CategoryKey == Project.KeyTrash) return true;
            return false;
        }

        /// <summary>Toutes les images du magasin, les plus lourdes d'abord.
        /// Lit l'en-tête de chacune (ses dimensions) sans la garder en mémoire :
        /// à appeler hors du fil de l'interface sur un gros projet.</summary>
        public static List<LibraryImage> Inventory(Project project)
        {
            var list = new List<LibraryImage>();
            if (project == null) return list;
            var byId = new Dictionary<string, LibraryImage>();
            foreach (var pair in project.Images)
            {
                if (pair.Value == null) continue;
                var entry = new LibraryImage { Id = pair.Key, Image = pair.Value };
                pair.Value.TryGetSize(out entry.PixelWidth, out entry.PixelHeight);
                entry.IsVector = pair.Value.KnownVector;
                byId[pair.Key] = entry;
                list.Add(entry);
            }
            LibraryImage found;
            if (project.Encyclopedia != null && project.Encyclopedia.CoverImageId != null && byId.TryGetValue(project.Encyclopedia.CoverImageId, out found))
                found.Uses.Add(new ImageUse { Role = ImageUse.Encyclopedia });
            foreach (var item in project.AllItems())
            {
                var trashed = IsInTrash(item);
                if (item.ImageId != null && byId.TryGetValue(item.ImageId, out found))
                    found.Uses.Add(new ImageUse { Role = ImageUse.Tile, Item = item, InTrash = trashed });
                if (item.Kind != ItemKind.Text && item.Kind != ItemKind.Sheet) continue;
                PageSetup setup = null;
                foreach (var paragraph in item.Document.Paragraphs)
                    foreach (var run in paragraph.Runs)
                    {
                        if (run.ImageId == null || !byId.TryGetValue(run.ImageId, out found)) continue;
                        var use = new ImageUse { Role = item.Kind == ItemKind.Text ? ImageUse.InText : ImageUse.InSheet, Item = item, Run = run, InTrash = trashed };
                        if (item.Kind == ItemKind.Text)
                        {
                            found.InTexts = true;
                            if (!found.IsVector && found.PixelWidth > 0)
                            {
                                if (setup == null) setup = PageOf(item, project);
                                use.Ppi = PpiOf(run.Image, found.PixelWidth, found.PixelHeight, setup);
                                if (use.Ppi > 0 && !trashed && (found.MinPpi <= 0 || use.Ppi < found.MinPpi)) found.MinPpi = use.Ppi;
                            }
                        }
                        if (string.IsNullOrEmpty(found.Name) && run.Image != null && !string.IsNullOrEmpty(run.Image.Name)) found.Name = run.Image.Name;
                        found.Uses.Add(use);
                    }
                if (item.Kind == ItemKind.Sheet)
                    foreach (var id in MarkdownDialect.StoredImageIds(item.Document.ToPlainText()))
                        if (byId.TryGetValue(id, out found))
                            found.Uses.Add(new ImageUse { Role = ImageUse.InSheet, Item = item, InTrash = trashed });
            }
            foreach (var entry in list)
            {
                if (string.IsNullOrEmpty(entry.Name)) entry.Name = FallbackName(entry);
                entry.LinkState = ImageLinks.StateOf(entry.Image);
            }
            list.Sort(delegate(LibraryImage a, LibraryImage b)
            {
                var byWeight = b.Weight.CompareTo(a.Weight);
                return byWeight != 0 ? byWeight : string.CompareOrdinal(a.Id, b.Id);
            });
            return list;
        }

        private static string FallbackName(LibraryImage entry)
        {
            if (entry.Image != null && entry.Image.IsLinked)
            {
                try { return System.IO.Path.GetFileName(entry.Image.LinkPath); }
                catch (Exception) { }
            }
            foreach (var use in entry.Uses)
                if (use.Item != null && use.Role == ImageUse.Tile)
                    return (use.Item.Kind == ItemKind.Sheet ? "Portrait — " : use.Item.Kind == ItemKind.Book ? "Couverture — " : "Tuile — ") + use.Item.Title;
            foreach (var use in entry.Uses)
                if (use.Role == ImageUse.Encyclopedia) return "Couverture de l'Encyclopédie";
            return "image sans nom";
        }

        /// <summary>La mise en page sur laquelle un écrit se compose dans l'éditeur : la sienne, sinon celle de son livre ou du projet.</summary>
        public static PageSetup PageOf(BinderItem text, Project project)
        {
            return text.Page ?? BookInfo.CountingPageFor(text, project);
        }

        /// <summary>Les ppp effectifs d'une image posée, estimés sans composer la page.</summary>
        public static double PpiOf(ImageLayout layout, int pixelWidth, int pixelHeight, PageSetup setup)
        {
            if (pixelWidth <= 0 || setup == null) return 0;
            var contentHeight = (setup.PageHeightMm - setup.MarginTopMm - setup.MarginBottomMm) * PageSetup.PxPerMm;
            var shown = ImageQuality.EstimatedWidthPx(layout, pixelWidth, pixelHeight, setup.ContentWidthPx, contentHeight,
                setup.PageWidthPx, setup.PageHeightMm * PageSetup.PxPerMm);
            return ImageQuality.EffectivePpi(pixelWidth, shown);
        }

        /// <summary>« 3,4 Mo », « 512 Ko ».</summary>
        public static string WeightLabel(long bytes)
        {
            var fr = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
            if (bytes >= 1024L * 1024 * 1024) return (bytes / (1024.0 * 1024 * 1024)).ToString("0.0", fr) + " Go";
            if (bytes >= 1024 * 1024) return (bytes / (1024.0 * 1024)).ToString("0.0", fr) + " Mo";
            return Math.Max(bytes > 0 ? 1 : 0, bytes / 1024) + " Ko";
        }

        /// <summary>« dans 3 écrits et 1 fiche », « inutilisée ».</summary>
        public static string UsesLabel(LibraryImage entry)
        {
            if (entry == null || entry.Uses.Count == 0) return "Inutilisée";
            if (entry.Uses.Count == 1) return "Dans " + entry.Uses[0].Describe();
            var places = new List<string>();
            foreach (var use in entry.Uses)
            {
                var text = use.Describe();
                if (!places.Contains(text)) places.Add(text);
            }
            var head = entry.Uses.Count + " usages : ";
            if (places.Count <= 3) return head + string.Join(", ", places.ToArray());
            return head + places[0] + ", " + places[1] + " et " + (places.Count - 2) + " autres endroits";
        }
    }

    /// <summary>REMPLACER UNE IMAGE PARTOUT (lot E, 07/12/2026) : chaque
    /// endroit du projet qui cite une image du magasin en cite une autre —
    /// écrits, fiches (texte et Markdown), portraits, tuiles, couvertures.
    /// Les placements sont gardés : cadre, rognage, légende, retouches. Une
    /// image SIMPLE reprend les proportions de la nouvelle, à la même
    /// largeur. Le plan retient tout ce qu'il change : il se défait à
    /// l'identique (c'est une action d'historique, ImageSwapAction).</summary>
    public sealed class ImageSwap
    {
        private sealed class RunChange
        {
            public TextRun Run;
            public double OldHeight, NewHeight;
            public string OldName, NewName;
            public bool HadLayout;
        }

        private sealed class TextChange
        {
            public TextRun Run;
            public string Before, After;
        }

        public string FromId, ToId;
        public readonly List<BinderItem> Items = new List<BinderItem>();
        public int Uses;

        private readonly List<RunChange> _runs = new List<RunChange>();
        private readonly List<TextChange> _texts = new List<TextChange>();
        private readonly List<BinderItem> _tiles = new List<BinderItem>();
        private bool _cover;

        public bool Touches(BinderItem item) { return item != null && Items.Contains(item); }

        /// <summary>Le plan du remplacement de fromId par toId. newName : le
        /// nom à donner aux images des écrits (null = chacune garde le sien).
        /// pixelWidth / pixelHeight : les dimensions de la nouvelle image.</summary>
        public static ImageSwap Plan(Project project, string fromId, string toId, string newName, int pixelWidth, int pixelHeight)
        {
            var swap = new ImageSwap { FromId = fromId, ToId = toId };
            if (project == null || string.IsNullOrEmpty(fromId) || string.IsNullOrEmpty(toId) || fromId == toId) return swap;
            if (project.Encyclopedia != null && project.Encyclopedia.CoverImageId == fromId) { swap._cover = true; swap.Uses++; }
            foreach (var item in project.AllItems())
            {
                var touched = false;
                if (item.ImageId == fromId) { swap._tiles.Add(item); swap.Uses++; touched = true; }
                if (item.Kind == ItemKind.Text || item.Kind == ItemKind.Sheet)
                {
                    var before = MarkdownDialect.ImageAddress(fromId);
                    var after = MarkdownDialect.ImageAddress(toId);
                    foreach (var paragraph in item.Document.Paragraphs)
                        foreach (var run in paragraph.Runs)
                        {
                            if (run.ImageId == fromId)
                            {
                                var change = new RunChange { Run = run, HadLayout = run.Image != null };
                                var layout = run.Image;
                                change.OldHeight = change.NewHeight = layout == null ? 0 : layout.Height;
                                change.OldName = change.NewName = layout == null ? null : layout.Name;
                                if (!string.IsNullOrEmpty(newName)) change.NewName = newName;
                                if (layout != null && !layout.Framed && layout.Width > 0 && layout.Height > 0 && pixelWidth > 0 && pixelHeight > 0)
                                    change.NewHeight = layout.Width * pixelHeight / pixelWidth;
                                swap._runs.Add(change);
                                swap.Uses++;
                                touched = true;
                            }
                            else if (item.Kind == ItemKind.Sheet && run.ImageId == null && run.Text != null && run.Text.IndexOf(before, StringComparison.Ordinal) >= 0)
                            {
                                swap._texts.Add(new TextChange { Run = run, Before = run.Text, After = run.Text.Replace(before, after) });
                                swap.Uses++;
                                touched = true;
                            }
                        }
                }
                if (touched) swap.Items.Add(item);
            }
            return swap;
        }

        /// <summary>Joue le plan (forward) ou le défait.</summary>
        public void Apply(Project project, bool forward)
        {
            if (project == null) return;
            var id = forward ? ToId : FromId;
            if (_cover && project.Encyclopedia != null) project.Encyclopedia.CoverImageId = id;
            foreach (var item in _tiles) item.ImageId = id;
            foreach (var change in _runs)
            {
                change.Run.ImageId = id;
                if (!change.HadLayout && change.NewName == change.OldName) continue; // rien à écrire dans un placement qui n'existe pas
                var layout = change.Run.EnsureImage();
                layout.Height = forward ? change.NewHeight : change.OldHeight;
                layout.Name = forward ? change.NewName : change.OldName;
                if (!forward && !change.HadLayout) change.Run.Image = null;
            }
            foreach (var change in _texts) change.Run.Text = forward ? change.After : change.Before;
        }
    }
}
