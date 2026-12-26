using System;
using System.Collections.Generic;
using Avalonia;

using Marabook.Model;
using Marabook.Print;

namespace Marabook.App
{
    /// <summary>ComposedView, partie « mosaïque » (lot D des images,
    /// 05/12/2026) : plusieurs images rangées d'un seul geste — des fichiers
    /// insérés ensemble au caret, ou les images déjà sélectionnées sur la page
    /// (Ctrl + clic). Les dispositions sont calculées par ImageMosaic ; ici,
    /// elles deviennent des positions d'images ordinaires, que l'on reprend
    /// ensuite une à une comme n'importe quelle image.</summary>
    public partial class ComposedView
    {
        /// <summary>INSÈRE DES FICHIERS EN MOSAÏQUE au caret : rangés en
        /// rangées qui remplissent la largeur de la zone de texte (de la
        /// colonne du caret dans un texte en colonnes), chacun à ses
        /// proportions, sous la ligne du caret — plus haut s'il n'y a pas la
        /// place dessous, réduits si la page entière n'y suffit pas. Les
        /// images restent des images simples ; toutes sont sélectionnées, la
        /// dernière en tête. Un cran d'annulation. Rend le nombre d'images posées.</summary>
        internal int InsertMosaic(string[] files)
        {
            if (_item == null || _engine == null || _project == null || ReadOnly || files == null) return 0;
            var composition = _engine.Current;
            if (composition.Pages.Count == 0) return 0;

            // Les images lisibles, entrées fidèles dans le magasin.
            var ids = new List<string>();
            var names = new List<string>();
            var ratios = new List<double>();
            foreach (var file in files)
            {
                byte[] bytes;
                try
                {
                    var info = new System.IO.FileInfo(file);
                    if (!info.Exists || info.Length == 0 || info.Length > Exchange.ImportedImages.MaxBytes) continue;
                    bytes = System.IO.File.ReadAllBytes(file);
                }
                catch (Exception) { continue; }
                var kept = ImageImport.Keep(bytes, System.IO.Path.GetExtension(file));
                int width, height;
                if (kept == null || kept.Bytes == null || !Platform.Images.TryGetSize(kept.Bytes, out width, out height) || width <= 0 || height <= 0) continue;
                ids.Add(_project.AddImage(kept.Bytes, kept.Extension, kept.Original, kept.OriginalExtension));
                MainWindow.NoteImageSource(_project, ids[ids.Count - 1], file); // le lien à son fichier, si l'auteur le veut (lot E, 07/12)
                names.Add(System.IO.Path.GetFileName(file));
                ratios.Add((double)width / height);
            }
            if (ids.Count == 0) return 0;

            var runs = new List<TextRun>();
            for (var i = 0; i < ids.Count; i++)
                runs.Add(new TextRun { ImageId = ids[i], Image = new ImageLayout { Name = names[i] } });
            return PlaceAtCaret(runs, delegate(double width)
            {
                return ImageMosaic.Justified(ratios, width, ImageMosaic.DefaultGapPx, ImageMosaic.TargetRowHeight(ratios.Count, width, ImageMosaic.DefaultGapPx));
            });
        }

        /// <summary>POSE DES EMPLACEMENTS D'IMAGE VIDES au caret, rangés selon
        /// un gabarit (lot D, D4) : des cadres à remplir ensuite — un fichier
        /// déposé dessus, un double-clic, ou « Remplacer l'image… ». Le
        /// contenu remplira le cadre (surplus rogné), sans le déformer. Un
        /// cran d'annulation. Rend le nombre d'emplacements posés.</summary>
        internal int InsertSlots(string presetId)
        {
            var preset = ImageMosaic.FindPreset(presetId);
            if (_item == null || _engine == null || _project == null || ReadOnly || preset == null) return 0;
            if (_engine.Current.Pages.Count == 0) return 0;
            var runs = new List<TextRun>();
            for (var i = 0; i < preset.Cells.Length; i++)
                runs.Add(new TextRun { ImageId = ImageLayout.SlotId, Image = new ImageLayout { Framed = true, Fit = ImageLayout.FitFill } });
            return PlaceAtCaret(runs, delegate(double width) { return ImageMosaic.BoxesOf(preset, width, ImageMosaic.DefaultGapPx); });
        }

        /// <summary>Pose des images (ou des emplacements) au caret, selon une
        /// disposition calculée pour la largeur disponible : celle de la zone
        /// de texte — de la colonne du caret dans un texte en colonnes —, sous
        /// la ligne du caret, plus haut s'il n'y a pas la place dessous,
        /// réduite si la page entière n'y suffit pas. Toutes sont
        /// sélectionnées, la dernière en tête. Un cran d'annulation.</summary>
        private int PlaceAtCaret(List<TextRun> runs, Func<double, List<Box>> layoutFor)
        {
            var composition = _engine.Current;
            int pageIndex;
            double lineY;
            var line = LineOf(_caretParagraph, _caretOffset, out pageIndex, out lineY);
            var setup = composition.Setup;
            var column = 0;
            if (line != null && setup.ColumnCount > 1)
                foreach (var placed in composition.Pages[pageIndex].Lines)
                    if (ReferenceEquals(placed.Line, line)) { column = placed.Column; break; }
            var areaX = setup.ColumnXPx(column);
            var areaWidth = setup.ColumnWidthPx;
            var contentHeight = composition.PageHeightPx - composition.TopPx - composition.BottomPx;
            var boxes = ImageMosaic.FitHeight(layoutFor(areaWidth), areaWidth, contentHeight);
            if (boxes.Count < runs.Count) return 0;
            var mosaicHeight = ImageMosaic.HeightOf(boxes);
            var startY = line == null ? 0 : lineY + line.Height + CompositionEngine.ImageGapPx - composition.TopPx;
            if (startY + mosaicHeight > contentHeight) startY = Math.Max(0, contentHeight - mosaicHeight);

            PushUndo(false);
            var paragraph = _caretParagraph;
            var offset = _caretOffset;
            for (var i = 0; i < runs.Count; i++)
            {
                var layout = runs[i].EnsureImage();
                layout.X = areaX + boxes[i].X;
                layout.Y = startY + boxes[i].Y;
                layout.Width = boxes[i].Width;
                layout.Height = boxes[i].Height;
                PivotEdit.InsertElement(_item.Document.Paragraphs[paragraph], offset, runs[i]);
                offset++;
            }
            ClearSelection();
            _engine.RecomposeParagraph(paragraph);
            ApplyImageEdit(pageIndex);
            var edited = Edited;
            if (edited != null) edited();
            SelectMosaic(runs);
            return runs.Count;
        }

        /// <summary>REMPLIT DES EMPLACEMENTS avec des fichiers (lot D, D4) : le
        /// premier va dans l'emplacement visé, les suivants dans les
        /// emplacements encore vides de la page, dans l'ordre où on les lit ;
        /// les fichiers en trop sont laissés. Chaque cadre garde sa place et sa
        /// taille. Un cran d'annulation. Rend le nombre d'emplacements remplis.</summary>
        internal int FillSlots(int pageIndex, PlacedImage first, string[] files)
        {
            if (_item == null || _engine == null || _project == null || ReadOnly || files == null || first == null || !first.Slot) return 0;
            var page = _engine.Current.Pages[pageIndex];
            var slots = new List<PlacedImage>();
            foreach (var image in page.Images)
                if (image.Slot && !ReferenceEquals(image, first) && (image.Run.Image == null || !image.Run.Image.IsLocked)) slots.Add(image);
            var band = Math.Max(8, first.Rect.Height / 2);
            slots.Sort(delegate(PlacedImage a, PlacedImage b)
            {
                var rowA = Math.Floor(a.Rect.Y / band);
                var rowB = Math.Floor(b.Rect.Y / band);
                return rowA != rowB ? rowA.CompareTo(rowB) : a.Rect.X.CompareTo(b.Rect.X);
            });
            slots.Insert(0, first);
            var filled = new List<TextRun>();
            foreach (var file in files)
            {
                if (filled.Count >= slots.Count) break;
                byte[] bytes;
                try
                {
                    var info = new System.IO.FileInfo(file);
                    if (!info.Exists || info.Length == 0 || info.Length > Exchange.ImportedImages.MaxBytes) continue;
                    bytes = System.IO.File.ReadAllBytes(file);
                }
                catch (Exception) { continue; }
                var kept = ImageImport.Keep(bytes, System.IO.Path.GetExtension(file));
                int width, height;
                if (kept == null || kept.Bytes == null || !Platform.Images.TryGetSize(kept.Bytes, out width, out height) || width <= 0 || height <= 0) continue;
                if (filled.Count == 0) PushUndo(false);
                var run = slots[filled.Count].Run;
                run.ImageId = _project.AddImage(kept.Bytes, kept.Extension, kept.Original, kept.OriginalExtension);
                MainWindow.NoteImageSource(_project, run.ImageId, file);
                var layout = run.EnsureImage();
                layout.Name = System.IO.Path.GetFileName(file);
                // Le cadre garde sa forme : l'image le remplit, centrée.
                layout.Framed = true;
                filled.Add(run);
            }
            if (filled.Count == 0) return 0;
            ApplyImageEdit(pageIndex);
            var edited = Edited;
            if (edited != null) edited();
            SelectMosaic(filled);
            return filled.Count;
        }

        /// <summary>Sélectionne les images d'une mosaïque : la dernière en tête, les autres avec elle.</summary>
        private void SelectMosaic(List<TextRun> runs)
        {
            if (runs.Count == 0 || !SelectImageRun(runs[runs.Count - 1])) return;
            int pageIndex;
            SelectedPlacedImage(out pageIndex);
            var page = _engine.Current.Pages[pageIndex];
            _imageExtras.Clear();
            for (var i = 0; i < runs.Count - 1; i++)
                if (FindRunOnPage(page, runs[i]) != null) _imageExtras.Add(runs[i]);
            _keepScroll = true;
            try { UpdateCaretVisual(); }
            finally { _keepScroll = false; }
            RaiseImageSelection();
        }

        /// <summary>RANGE LES IMAGES SÉLECTIONNÉES EN MOSAÏQUE (deux au moins,
        /// sur la même page), dans la largeur qu'elles occupent ensemble et
        /// depuis leur bord haut, dans l'ordre où on les lit (de haut en bas,
        /// de gauche à droite). « rows » : en rangées, chacune aux
        /// proportions de son image (un cadre rogné la retrouve entière) ; « grid » : en cases égales, que les images
        /// REMPLISSENT — elles deviennent des cadres, leur surplus rogné. Les
        /// images verrouillées, ancrées ou tenues par la composition n'en
        /// sont pas. Un cran d'annulation.</summary>
        public bool ArrangeMosaic(string mode)
        {
            int pageIndex;
            var selected = SelectedPlacedImages(out pageIndex);
            if (ReadOnly) return false;
            var images = new List<PlacedImage>();
            foreach (var image in selected)
            {
                var layout = image.Run.EnsureImage();
                if (layout.IsLocked || image.Fixed || layout.ActivePinH != null || layout.ActivePinV != null) continue;
                images.Add(image);
            }
            if (images.Count < 2) return false;

            double x0 = double.MaxValue, x1 = double.MinValue, y0 = double.MaxValue;
            foreach (var image in images)
            {
                x0 = Math.Min(x0, image.Rect.X);
                x1 = Math.Max(x1, image.Rect.Right);
                y0 = Math.Min(y0, image.Rect.Y);
            }
            // L'ordre de lecture : par rangées d'une demi-hauteur d'image, puis de gauche à droite.
            double band = 0;
            foreach (var image in images) band += image.Rect.Height;
            band = Math.Max(8, band / images.Count / 2);
            images.Sort(delegate(PlacedImage a, PlacedImage b)
            {
                var rowA = Math.Floor((a.Rect.Y - y0) / band);
                var rowB = Math.Floor((b.Rect.Y - y0) / band);
                return rowA != rowB ? rowA.CompareTo(rowB) : a.Rect.X.CompareTo(b.Rect.X);
            });

            var composition = _engine.Current;
            var width = x1 - x0;
            // Des images empilées (une seule colonne étroite) : la mosaïque prend la largeur de leur zone.
            var area = AlignAreaOf(pageIndex, images[0]);
            var free = images[0].Run.Image != null && images[0].Run.Image.Free;
            if (!free && width < area.Width * 0.5) { x0 = area.X; width = area.Width; }
            var gap = ImageMosaic.DefaultGapPx;
            var ratios = new List<double>();
            // Les proportions de L'IMAGE (ses pixels), pas celles de son cadre du moment : en rangées,
            // un cadre rogné par une grille retrouve l'image entière.
            foreach (var image in images)
                ratios.Add(image.PixelWidth > 0 && image.PixelHeight > 0 ? (double)image.PixelWidth / image.PixelHeight : image.Rect.Width / Math.Max(1, image.Rect.Height));
            var grid = mode == ImageMosaic.Grid;
            var boxes = grid
                ? ImageMosaic.Uniform(images.Count, width, gap, ImageMosaic.ColumnsFor(images.Count), ImageMosaic.CellRatioFor(ratios))
                : ImageMosaic.Justified(ratios, width, gap, ImageMosaic.TargetRowHeight(images.Count, width, gap));
            var zone = free ? AreaOf(pageIndex, true) : AreaOf(pageIndex, false);
            boxes = ImageMosaic.FitHeight(boxes, width, zone.Height);
            if (y0 + ImageMosaic.HeightOf(boxes) > zone.Bottom) y0 = Math.Max(zone.Y, zone.Bottom - ImageMosaic.HeightOf(boxes));

            var left = composition.LeftPxFor(pageIndex);
            var top = composition.TopPx;
            PushUndo(false);
            for (var i = 0; i < images.Count; i++)
            {
                var layout = images[i].Run.EnsureImage();
                if (grid && !layout.Framed)
                {
                    layout.SetFramed(true, images[i].PixelWidth, images[i].PixelHeight);
                    layout.Fit = ImageLayout.FitFill;
                }
                layout.Rotation = 0;
                layout.Width = boxes[i].Width;
                layout.Height = boxes[i].Height;
                layout.X = x0 + boxes[i].X - left;
                layout.Y = y0 + boxes[i].Y - top;
            }
            ApplyImageEdit(pageIndex);
            var handler = Edited;
            if (handler != null) handler();
            RaiseSelectionState();
            RaiseImageSelection();
            return true;
        }
    }
}
