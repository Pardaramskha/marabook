using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

using Marabook.Model;
using Marabook.Print;

namespace Marabook.App
{
    /// <summary>Draws one composed page — lines placed by the engine, pieces
    /// drawn through translations (no copies). Shared by the editable
    /// Composition mode, the page preview and printing: screen and paper come
    /// from the same strokes.</summary>
    public static class ComposedRenderer
    {
        /// <summary>Margin guides, InDesign-style: solid, light cyan, slightly
        /// transparent — shared with the classic mirror so both surfaces match.</summary>
        public static readonly Pen MarginPen = BuildMarginPen();

        /// <summary>Caractères d'impression (batch 35) : la fonction n'avait
        /// jamais été portée sur la surface composée — le bouton ¶ repeignait
        /// un calque du classique replié. Écran seulement, jamais au papier.</summary>
        public static bool ShowMarks;
        // Lignes lâches (09/10) : une bande jaune pâle derrière la ligne dont
        // la justification a dû forcer les espaces (ComposedLine.Loose) —
        // écran seulement, Affichage › Lignes lâches.
        public static bool ShowLooseLines; // cachées par défaut (13/10), EditorView.Ribbon recopie le réglage
        private static readonly IBrush LooseBrush = new SolidColorBrush(Color.FromArgb(0x3C, 0xFF, 0xC4, 0x00));
        private static readonly Typeface MarksTypeface = new Typeface(FontFamily.Default);
        private static readonly IBrush MarksBrush = FrozenBrush(Color.FromRgb(0x5B, 0x67, 0xD8));

        private static IBrush FrozenBrush(Color color)
        {
            var brush = new SolidColorBrush(color);
            return brush;
        }

        private static void DrawMark(DrawingContext dc, string glyph, double x, double baseline, double size)
        {
            var text = new FormattedText(glyph, System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, MarksTypeface, Math.Max(7, size), MarksBrush);
            dc.DrawText(text, new Point(x, baseline - text.Baseline));
        }

        /// <summary>Le trait de la grille de lignes de base (lot D, 05/12) : celui des marges, plus discret.</summary>
        public static readonly Pen GridPen = BuildGridPen();

        private static Pen BuildGridPen()
        {
            var margin = ((SolidColorBrush)MarginPen.Brush).Color;
            return new Pen(new SolidColorBrush(Color.FromArgb(70, margin.R, margin.G, margin.B)), 1);
        }

        private static Pen BuildMarginPen()
        {
            var brush = new SolidColorBrush(Color.FromArgb(110, 60, 195, 230));
            var pen = new Pen(brush, 1);
            return pen;
        }

        /// <summary>L'encre par défaut du tracé en cours : sur l'écran, l'encre
        /// du papier (elle suit le thème et « papier blanc en mode sombre »,
        /// batch 40) ; au papier, le noir — l'impression ne change pas.</summary>
        private static IBrush DefaultInk = Brushes.Black;

        /// <summary>Les marqueurs veuves/orphelines à l'écran — éteints par le
        /// mode calme (13/09), comme les guides de marges.</summary>
        public static bool ShowWidowMarks = true;
        /// <summary>Les repères d'impression se dessinent (26/12) : le fond perdu et la grille de lignes, à l'écran.
        /// Faux pour un profil sans ces outils (Écrivain·e) — la composition, elle, ne bouge pas.</summary>
        public static bool ShowPrintMarks = true;
        /// <summary>Le fond perdu montré autour de la page en cours de dessin (écran), en px ; 0 = la page finie, coupée.</summary>
        public static double ScreenBleedPx;

        /// <summary>FOND PERDU (lot C, 05/12) : une image qui dépasse la page
        /// (cadre mené au bord, pleine page, double page) s'arrête à elle —
        /// l'écran montre la page finie, coupée.</summary>
        private static void DrawImageInPage(DrawingContext dc, PlacedImage image, Composition composition,
            bool screenExtras, double width, double height)
        {
            var hold = image.Hold;
            var spills = hold.X < -0.01 || hold.Y < -0.01 || hold.Right > width + 0.01 || hold.Bottom > height + 0.01;
            if (!spills) { DrawImage(dc, image, composition, screenExtras); return; }
            // Le fond perdu affiché (06/12) : l'image s'y prolonge, jusqu'au cadre rouge.
            var bleed = screenExtras ? ScreenBleedPx : 0;
            using (dc.PushClip(new Rect(-bleed, -bleed, width + 2 * bleed, height + 2 * bleed)))
                DrawImage(dc, image, composition, screenExtras);
        }

        /// <summary>hiddenNote : l'index (ordre des appels) de la note en cours
        /// d'édition, qui n'est pas dessinée ; -1 = toutes (impression, PDF).</summary>
        public static void DrawPage(DrawingContext dc, Composition composition, int index,
            bool screenExtras, int hiddenNote = -1)
        {
            DefaultInk = screenExtras ? (IBrush)Chrome.PaperInk : Brushes.Black;
            var setup = composition.Setup;
            var page = composition.Pages[index];
            var width = composition.PageWidthPx;
            var height = composition.PageHeightPx;
            // Mirrored margins: the binding-side margin alternates with the
            // page's folio parity (recto = petit fond à gauche).
            var left = composition.LeftPxFor(index);
            var contentWidth = setup.ContentWidthPx;
            var top = composition.TopPx;
            var bottom = composition.BottomPx;

            if (screenExtras && setup.ShowMarginGuides)
            {
                dc.DrawRectangle(null, MarginPen,
                    new Rect(left, top, Math.Max(4, contentWidth),
                        Math.Max(4, height - top - bottom)));
                // Les COLONNES (lot D, 05/12) : les deux bords de chaque gouttière.
                for (var c = 1; c < setup.ColumnCount && !page.IsPlate; c++)
                {
                    var x1 = left + setup.ColumnXPx(c);
                    var x0 = x1 - setup.ColumnGapPx;
                    dc.DrawLine(MarginPen, new Point(x0, top), new Point(x0, height - bottom));
                    if (x1 - x0 > 0.5) dc.DrawLine(MarginPen, new Point(x1, top), new Point(x1, height - bottom));
                }
            }

            // LA GRILLE DE LIGNES DE BASE (lot D, 05/12), à l'écran seulement :
            // un trait par cran, là où repose le texte du corps.
            if (screenExtras && ShowPrintMarks && setup.ShowBaselineGrid && composition.GridStepPx > 0 && !page.IsPlate)
                for (var gy = top + composition.GridBaselinePx; gy <= height - bottom + 0.5; gy += composition.GridStepPx)
                {
                    var snapped = Math.Round(gy) + 0.5;
                    dc.DrawLine(GridPen, new Point(left, snapped), new Point(left + contentWidth, snapped));
                }

            // Les images de la page (0.50.0), sous le texte : le texte coule
            // autour, jamais dessus — sauf placement libre voulu tel.
            foreach (var image in page.Images)
                if (!image.Front) DrawImageInPage(dc, image, composition, screenExtras, width, height);

            foreach (var placed in page.Lines)
                DrawLine(dc, placed.Line, left, placed.Y, screenExtras, StyleSizeOf(composition, placed.ParagraphIndex));
            // Un cadre « devant le texte » (lot B, 05/12) se dessine après lui.
            foreach (var image in page.Images)
                if (image.Front) DrawImageInPage(dc, image, composition, screenExtras, width, height);

            // Bottom-of-page footnotes: separator rule, then the note lines.
            if (page.NoteLines.Count > 0)
            {
                if (page.NotesRuleY >= 0)
                    dc.DrawRectangle(DefaultInk, null, new Rect(
                        left, page.NotesRuleY,
                        Math.Min(160, Math.Max(40, contentWidth / 3)), 0.8));
                foreach (var placed in page.NoteLines)
                {
                    // La note en cours d'édition (0.50.0) n'est pas dessinée :
                    // le champ posé dessus EST la note, pas un calque par-dessus.
                    if (placed.ParagraphIndex == hiddenNote) continue;
                    DrawLine(dc, placed.Line, left, placed.Y, screenExtras);
                }
            }

            if (setup.LineNumbers)
            {
                var number = 0;
                foreach (var placed in page.Lines)
                {
                    number++;
                    var line = placed.Line;
                    var label = new FormattedText(number.ToString(),
                        System.Globalization.CultureInfo.CurrentCulture,
                        FlowDirection.LeftToRight, new Typeface(FontFamily.Default), 9,
                        screenExtras ? (IBrush)Chrome.SoftText : Brushes.Gray);
                    // Right-aligned, vertically centered on the line box.
                    dc.DrawText(label, new Point(
                        Math.Max(2, left - 8 - label.Width),
                        placed.Y + Math.Max(0, (line.Height - label.Height) / 2)));
                }
            }

            // En-tête / pied de page : le décor du document (ou du gabarit de
            // pages appliqué — recto/verso asymétriques). Un pied personnalisé
            // REMPLACE le folio par défaut ({page} y règle le look du numéro).
            // Les pages blanches (versos d'imposition) restent nues.
            var blank = page.Lines.Count == 0 && page.NoteLines.Count == 0;
            if (!blank)
            {
                var decor = composition.DecorOf(index);
                var recto = composition.FolioOf(index) % 2 == 1;
                // Première page de SON document (livre compilé : le décor
                // change de référence à la frontière de chapitre).
                var firstOfDoc = index == 0
                    || !ReferenceEquals(decor, composition.DecorOf(index - 1));
                var header = decor == null ? null : (recto ? decor.HeaderRecto : decor.HeaderVerso);
                var footer = decor == null ? null : (recto ? decor.FooterRecto : decor.FooterVerso);
                if (decor != null && decor.HeaderHideFirst && firstOfDoc) header = null;
                var footerHidden = decor != null && decor.FooterHideFirst && firstOfDoc;
                // Les pages VIDES (2.1.0, 29/12) : sans texte, l'en-tête et / ou le pied (folio compris) se taisent, si le gabarit le veut.
                if (decor != null && (decor.HeaderHideEmpty || decor.FooterHideEmpty) && composition.IsEmptyPage(index))
                {
                    if (decor.HeaderHideEmpty) header = null;
                    if (decor.FooterHideEmpty) footerHidden = true;
                }
                var title = decor == null ? "" : decor.Title;
                var book = decor == null ? "" : decor.BookTitle;
                if (header != null && !header.IsEmpty)
                    DrawDecor(dc, header, composition, index, title, book, left, contentWidth,
                        true, top, height, bottom, setup,
                        decor == null ? 0 : decor.HeaderGapMm);
                if (footer != null && !footer.IsEmpty)
                {
                    if (!footerHidden)
                        DrawDecor(dc, footer, composition, index, title, book, left, contentWidth,
                            false, top, height, bottom, setup,
                            decor == null ? 0 : decor.FooterGapMm);
                }
                else if (setup.FooterPageNumbers && !footerHidden
                    && (decor == null || !decor.SuppressFolio))
                {
                    var folio = new FormattedText(composition.PrintedFolioOf(index).ToString(),
                        System.Globalization.CultureInfo.CurrentCulture,
                        FlowDirection.LeftToRight,
                        new Typeface(setup.FooterFont ?? "Times New Roman"),
                        Math.Max(6, setup.FooterSizePt * 4.0 / 3.0), DefaultInk);
                    dc.DrawText(folio, new Point((width - folio.Width) / 2,
                        height - bottom / 2 - folio.Height / 2));
                }
            }

            // Annotations (écran seulement) : en plus de la teinte du passage,
            // une pastille or dans la marge de droite signale chaque ligne
            // annotée — visible d'un coup d'œil en Composition.
            if (screenExtras)
            {
                var markerBrush = AnnotationMarkerBrush;
                // Une image annotée (0.50.0) : sa pastille à la hauteur de son bord haut.
                foreach (var image in page.Images)
                    if (IsAnnotated(image.Run, composition))
                        dc.DrawRectangle(markerBrush, null, new Rect(
                            Math.Min(width - 8, left + contentWidth + 10), image.Rect.Y + 2, 5, 8), 2.5, 2.5);
                foreach (var placed in page.Lines)
                {
                    var line = placed.Line;
                    var annotated = false;
                    foreach (var piece in line.Pieces)
                        if (piece.HighlightRole == HighlightRole.Annotation)
                        { annotated = true; break; }
                    if (!annotated) continue;
                    dc.DrawRectangle(markerBrush, null, new Rect(
                        Math.Min(width - 8, left + contentWidth + 10),
                        placed.Y + Math.Max(0, line.Height / 2 - 4), 5, 8), 2.5, 2.5);
                }
            }

            // Signalements de correction (écran seulement) : ondulé sous la
            // plage, couleur par catégorie — jamais dans l'aperçu,
            // l'impression, le PDF ni les exports (même discipline que la
            // teinte d'annotation, filtrée sur screenExtras).
            if (screenExtras && composition.ScreenFindings != null)
                foreach (var placed in page.Lines)
                {
                    List<Correction.Finding> findings;
                    if (!composition.ScreenFindings.TryGetValue(
                        placed.ParagraphIndex, out findings)) continue;
                    var line = placed.Line;
                    foreach (var finding in findings)
                    {
                        if (finding.End <= line.Start || finding.Start >= line.End)
                            continue;
                        var x1 = OffsetX(line, Math.Max(finding.Start, line.Start), left);
                        var x2 = OffsetX(line, Math.Min(finding.End, line.End), left);
                        if (x2 - x1 < 1.5) continue;
                        DrawMark(dc, x1, x2, placed.Y + line.Ascent + 2.2, finding.Level);
                    }
                }

            // Marqueurs veuves/orphelines (écran seulement) : orange = une
            // correction retient des lignes ici, gris = correction débrayée.
            // Cliquables dans la vue Composition. Jamais en mode calme (13/09).
            if (screenExtras && ShowWidowMarks)
                foreach (var mark in page.WidowMarks)
                {
                    var brush = mark.Disabled
                        ? (IBrush)Brushes.Gray
                        : Chrome.Warn; // la couleur d'avertissement du thème (26/12)
                    dc.DrawRectangle(brush, null,
                        new Rect(Math.Max(2, left - 22), mark.Y, 14, 14), 3, 3);
                    var glyph = new FormattedText("¶",
                        System.Globalization.CultureInfo.CurrentCulture,
                        FlowDirection.LeftToRight, new Typeface(FontFamily.Default), 10,
                        Brushes.White);
                    dc.DrawText(glyph, new Point(Math.Max(2, left - 22) + 4, mark.Y + 1));
                }
        }

        private static readonly IBrush AnnotationMarkerBrush = FrozenBrush(Color.FromRgb(0xC9, 0xA2, 0x27));
        private static readonly Pen OversetPen = FrozenPen(Color.FromRgb(0xE0, 0x2B, 0x2B));
        private static readonly Pen PlaceholderPen = FrozenPen(Color.FromRgb(0xA0, 0xA6, 0xB4));

        /// <summary>Le run porte une annotation vivante (non résolue), et les
        /// annotations sont affichées.</summary>
        private static bool IsAnnotated(Marabook.Model.TextRun run, Composition composition)
        {
            if (run == null || run.AnnotationId == null || !Settings.AppSettings.ShowAnnotations
                || composition.Source == null) return false;
            var annotation = composition.Source.FindAnnotation(run.AnnotationId);
            return annotation != null && !annotation.Resolved;
        }

        private static readonly IBrush BlockBoxBrush = FrozenBrush(Color.Parse(CompositionEngine.BlockBoxFill)); // le fond d'un encadré (lot D)

        // L'emplacement d'image vide (lot D, 05/12).
        private static readonly IBrush SlotBrush = FrozenBrush(Color.FromArgb(0x14, 0x80, 0x86, 0x94));
        private static readonly Pen SlotPen = new Pen(FrozenBrush(Color.FromRgb(0x8A, 0x90, 0xA0)), 1, new DashStyle(new double[] { 4, 3 }, 0));
        private static readonly Pen SlotCrossPen = FrozenPen(Color.FromArgb(0x50, 0x8A, 0x90, 0xA0));

        private static Matrix RotationAbout(double degrees, Point center)
        {
            return Matrix.CreateTranslation(-center.X, -center.Y) * Matrix.CreateRotation(degrees * Math.PI / 180) * Matrix.CreateTranslation(center.X, center.Y);
        }

        private static readonly IBrush PendingBrush = FrozenBrush(Color.FromArgb(0x26, 0x80, 0x86, 0x94));

        /// <summary>Une image posée (0.50.0) : la bitmap dans son rectangle ;
        /// illisible, un cadre gris et sa légende ; annotée (écran), un liseré
        /// or — la teinte des passages annotés, en cadre pour ne pas voiler
        /// l'image.
        ///
        /// 05/12 — à l'écran, l'image ne retient plus la page : tant qu'elle
        /// se décode en arrière-plan, son APERÇU basse qualité tient sa place
        /// (ImageCache.Screen), ou un fond neutre s'il n'existe pas encore.
        /// Lot B — une image EN CADRE se dessine par son ImageFrame : ombre,
        /// rotation, rognage au cadre (coins arrondis), miroirs, opacité,
        /// bordure ; puis la légende et le crédit, sous l'image.</summary>
        private static void DrawImage(DrawingContext dc, PlacedImage image, Composition composition, bool screenExtras)
        {
            // La bitmap décodée une fois (ImageCache) ; le compositeur n'en a
            // que les dimensions (P0).
            var pending = false;
            var source = !image.Readable ? null
                : screenExtras ? ImageCache.Screen(image.Stored, out pending) : ImageCache.For(image.Stored);
            var frame = image.Frame ?? ImageFrame.Of(null, image.Rect, 0, 0);
            // Les retouches (lot E, 07/12) : la vraie image seulement — l'aperçu d'attente reste tel quel.
            if (source != null && !pending && frame.Retouch != null) source = ImageCache.Retouched(image.Stored, source, frame.Retouch);
            if (source != null || pending)
            {
                if (frame.IsPlain) DrawBitmap(dc, source, pending, image.Rect.ToRect());
                else DrawFramed(dc, source, pending, frame, image.Stored);
            }
            else if (image.Block != null)
            {
                // UN BLOC DE TEXTE (lot D, 05/12) : son décor ; ses lignes suivent (CaptionLines).
                if (image.Block == ImageLayout.BlockBox)
                    dc.DrawRectangle(BlockBoxBrush, null, image.Rect.ToRect());
                else if (image.Block == ImageLayout.BlockPull)
                {
                    var rule = CompositionEngine.BlockRulePx;
                    dc.DrawRectangle(Brushes.Black, null, new Rect(image.Rect.X, image.Rect.Y, image.Rect.Width, rule));
                    dc.DrawRectangle(Brushes.Black, null, new Rect(image.Rect.X, image.Rect.Bottom - rule, image.Rect.Width, rule));
                }
                // Vide : à l'écran, de quoi le voir et le saisir.
                if (screenExtras && (image.CaptionLines == null || image.CaptionLines.Count == 0))
                {
                    dc.DrawRectangle(null, SlotPen, new Rect(image.Rect.X + 0.5, image.Rect.Y + 0.5, Math.Max(1, image.Rect.Width - 1), Math.Max(1, image.Rect.Height - 1)));
                    var empty = new FormattedText("Bloc de texte vide", System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, MarksTypeface, 10, Chrome.SoftText);
                    if (empty.Width < image.Rect.Width - 4)
                        dc.DrawText(empty, new Point(image.Rect.X + (image.Rect.Width - empty.Width) / 2, image.Rect.Y + (image.Rect.Height - empty.Height) / 2));
                }
            }
            else if (image.Slot)
            {
                // UN EMPLACEMENT VIDE (lot D, 05/12) : à l'écran seulement — un cadre en
                // tirets, ses diagonales, et son nom. Rien sur le papier.
                if (screenExtras)
                {
                    var slot = new Rect(image.Rect.X + 0.5, image.Rect.Y + 0.5, Math.Max(1, image.Rect.Width - 1), Math.Max(1, image.Rect.Height - 1));
                    var turned = Math.Abs(frame.Rotation) > 0.01 ? dc.PushTransform(RotationAbout(frame.Rotation, slot.Center)) : (DrawingContext.PushedState?)null;
                    try
                    {
                        dc.DrawRectangle(SlotBrush, SlotPen, slot);
                        dc.DrawLine(SlotCrossPen, slot.TopLeft, slot.BottomRight);
                        dc.DrawLine(SlotCrossPen, slot.TopRight, slot.BottomLeft);
                        var name = new FormattedText("Emplacement d'image",
                            System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, MarksTypeface, 10, Chrome.SoftText);
                        if (name.Width < slot.Width - 8 && name.Height < slot.Height - 6)
                        {
                            var plate = new Rect(slot.Center.X - name.Width / 2 - 5, slot.Center.Y - name.Height / 2 - 2, name.Width + 10, name.Height + 4);
                            dc.DrawRectangle(Brushes.White, null, plate, 3, 3);
                            dc.DrawText(name, new Point(plate.X + 5, plate.Y + 2));
                        }
                    }
                    finally { if (turned.HasValue) turned.Value.Dispose(); }
                }
            }
            else
            {
                dc.DrawRectangle(null, PlaceholderPen, new Rect(
                    image.Rect.X + 0.5, image.Rect.Y + 0.5, Math.Max(1, image.Rect.Width - 1), Math.Max(1, image.Rect.Height - 1)));
                var label = new FormattedText("[image introuvable]",
                    System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    MarksTypeface, 10, screenExtras ? (IBrush)Chrome.SoftText : Brushes.Gray);
                if (label.Width < image.Rect.Width - 4 && label.Height < image.Rect.Height - 4)
                    dc.DrawText(label, new Point(image.Rect.X + (image.Rect.Width - label.Width) / 2,
                        image.Rect.Y + (image.Rect.Height - label.Height) / 2));
            }
            if (image.CaptionLines != null)
                foreach (var placed in image.CaptionLines)
                    DrawLine(dc, placed.Line, image.CaptionLeft, placed.Y, false);
            // Un bloc trop bas pour son texte (06/12) : un carré rouge à son coin, à l'écran seulement.
            if (screenExtras && image.BlockOverset)
            {
                var mark = new Rect(image.Rect.Right - 11, image.Rect.Bottom - 11, 10, 10);
                dc.DrawRectangle(Brushes.White, OversetPen, mark);
                dc.DrawLine(OversetPen, new Point(mark.X + 2.5, mark.Center.Y), new Point(mark.Right - 2.5, mark.Center.Y));
                dc.DrawLine(OversetPen, new Point(mark.Center.X, mark.Y + 2.5), new Point(mark.Center.X, mark.Bottom - 2.5));
            }
            if (screenExtras && IsAnnotated(image.Run, composition))
            {
                var pen = new Pen(AnnotationMarkerBrush, 2.5);
                var hold = frame.Bounds;
                dc.DrawRectangle(null, pen, new Rect(hold.X - 1.25, hold.Y - 1.25, hold.Width + 2.5, hold.Height + 2.5));
            }
        }

        /// <summary>La bitmap dans son rectangle ; en attente, son aperçu (adouci) ou un fond neutre.</summary>
        private static void DrawBitmap(DrawingContext dc, Avalonia.Media.Imaging.Bitmap source, bool pending, Rect rect)
        {
            if (source == null) { dc.DrawRectangle(PendingBrush, null, rect); return; }
            if (!pending) { dc.DrawImage(source, rect); return; }
            using (dc.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality }))
                dc.DrawImage(source, rect);
        }

        private static Matrix About(double cx, double cy, Matrix matrix)
        {
            return Matrix.CreateTranslation(-cx, -cy) * matrix * Matrix.CreateTranslation(cx, cy);
        }

        internal static Color ParseColor(string hex, Color fallback)
        {
            Color color;
            return !string.IsNullOrEmpty(hex) && Color.TryParse(hex, out color) ? color : fallback;
        }

        private static void DrawFramed(DrawingContext dc, Avalonia.Media.Imaging.Bitmap source, bool pending, ImageFrame frame, ProjectImage stored)
        {
            var box = frame.Frame.ToRect();
            var rotation = Math.Abs(frame.Rotation) < 0.01 ? Matrix.Identity
                : About(box.X + box.Width / 2, box.Y + box.Height / 2, Matrix.CreateRotation(frame.Rotation * Math.PI / 180));
            // Une image DÉTOURÉE (05/12, Rémi) : l'ombre et la bordure suivent son tracé, pas le cadre.
            // En attente de décodage, on ne décode pas son alpha pour si peu : le décor vient avec l'image.
            var decor = pending || source == null ? null : ImageDecor.For(stored, frame);
            if (decor != null && decor.Shadow != null)
            {
                // L'ombre tombe vers le bas de la PAGE, quelle que soit la rotation du cadre (comme dans le PDF).
                using (dc.PushTransform(Matrix.CreateTranslation(0, ImageFrame.ShadowOffsetY)))
                using (dc.PushTransform(rotation))
                    dc.DrawImage(decor.Shadow, decor.AreaFor(frame));
            }
            using (dc.PushTransform(rotation))
            {
                var rounded = new RoundedRect(box, frame.Corner);
                if (decor == null && frame.Shadow > 0.001)
                {
                    var alpha = (byte)Math.Round(255 * ImageFrame.ShadowDarkness * frame.Shadow);
                    dc.DrawRectangle(null, null, rounded, new BoxShadows(new BoxShadow
                    {
                        OffsetX = 0, OffsetY = ImageFrame.ShadowOffsetY, Blur = ImageFrame.ShadowBlur * 2, Color = Color.FromArgb(alpha, 0, 0, 0)
                    }));
                }
                using (dc.PushOpacity(frame.Opacity))
                using (dc.PushClip(rounded))
                {
                    var content = frame.Content.ToRect();
                    var flip = frame.FlipH || frame.FlipV
                        ? About(content.X + content.Width / 2, content.Y + content.Height / 2, Matrix.CreateScale(frame.FlipH ? -1 : 1, frame.FlipV ? -1 : 1))
                        : Matrix.Identity;
                    using (dc.PushTransform(flip))
                        DrawBitmap(dc, source, pending, content);
                }
                if (decor != null)
                {
                    if (decor.Ring != null) dc.DrawImage(decor.Ring, decor.AreaFor(frame));
                }
                else if (frame.BorderWidth > 0.01)
                {
                    var half = frame.BorderWidth / 2;
                    var pen = new Pen(new SolidColorBrush(ParseColor(frame.BorderColor, Colors.Black)), frame.BorderWidth);
                    dc.DrawRectangle(null, pen, new RoundedRect(box.Deflate(half), Math.Max(0, frame.Corner - half)));
                }
            }
        }

        /// <summary>One header/footer line: tokens expanded, aligned on the
        /// text column. Rich zones (gabarits marqués au texte) rendent leurs
        /// runs stylés ; gapMm écarte du bloc de texte (0 = centré marge).</summary>
        private static void DrawDecor(DrawingContext dc, Marabook.Model.HeaderFooter decor,
            Composition composition, int index, string title, string book, double left,
            double contentWidth, bool isHeader, double top, double height, double bottom,
            PageSetup setup, double gapMm)
        {
            var folio = composition.PrintedFolioOf(index); // 0 hors pagination (chapitrage du 02/12)
            var pages = composition.PrintedPages;
            var pieces = new List<FormattedText>();
            var align = decor.Align;
            if (decor.Rich != null)
            {
                if (decor.Rich.AlignOverride != null) align = decor.Rich.AlignOverride;
                foreach (var run in decor.Rich.Runs)
                {
                    var text = new Marabook.Model.HeaderFooter { Text = run.Text }
                        .Expand(folio, pages, title, book);
                    if (text.Length == 0) continue;
                    var typeface = new Typeface(
                        new FontFamily(run.FontFamily ?? setup.FooterFont ?? "Times New Roman"),
                        run.Italic == true ? FontStyle.Italic : FontStyle.Normal,
                        run.Weight != null ? (FontWeight)TextWeights.Parse(run.Weight)
                            : run.Bold == true ? FontWeight.Bold : FontWeight.Normal,
                        FontStretch.Normal);
                    var brush = run.Color != null
                        ? (IBrush)new SolidColorBrush(Ink.Parse(run.Color).ToColor())
                        : DefaultInk;
                    pieces.Add(new FormattedText(text,
                        System.Globalization.CultureInfo.CurrentCulture,
                        FlowDirection.LeftToRight, typeface,
                        run.FontSize ?? Math.Max(6, decor.SizePt * 4.0 / 3.0), brush));
                }
            }
            else
            {
                var text = decor.Expand(folio, pages, title, book);
                if (text.Trim().Length == 0) return;
                var typeface = new Typeface(
                    new FontFamily(decor.FontFamily ?? setup.FooterFont ?? "Times New Roman"),
                    decor.Italic ? FontStyle.Italic : FontStyle.Normal,
                    decor.Bold ? FontWeight.Bold : FontWeight.Normal,
                    FontStretch.Normal);
                pieces.Add(new FormattedText(text,
                    System.Globalization.CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight, typeface,
                    Math.Max(6, decor.SizePt * 4.0 / 3.0), DefaultInk));
            }
            if (pieces.Count == 0) return;

            double totalWidth = 0, maxHeight = 0, maxBaseline = 0;
            foreach (var piece in pieces)
            {
                totalWidth += piece.WidthIncludingTrailingWhitespace;
                if (piece.Height > maxHeight) maxHeight = piece.Height;
                if (piece.Baseline > maxBaseline) maxBaseline = piece.Baseline;
            }
            var x = align == "left" ? left
                  : align == "right" ? left + contentWidth - totalWidth
                  : left + (contentWidth - totalWidth) / 2;
            // Écart signé et CONTINU : un décalage depuis la position centrée
            // dans la marge (0 = centré, positif = vers le bord de page,
            // négatif = vers le corps, jusqu'à mordre dedans) — plus de saut
            // entre 0 et ±1.
            var gap = gapMm * PageSetup.PxPerMm;
            var y = isHeader
                ? Math.Max(2, top / 2 - maxHeight / 2 - gap)
                : Math.Min(height - maxHeight - 2,
                    height - bottom / 2 - maxHeight / 2 + gap);
            foreach (var piece in pieces)
            {
                // Alignés sur une même ligne de base.
                dc.DrawText(piece, new Point(x, y + maxBaseline - piece.Baseline));
                x += piece.WidthIncludingTrailingWhitespace;
            }
        }

        /// <summary>Le surlignage d'une pièce ne va pas au papier quand il est
        /// semi-transparent (teinte d'annotation) : même règle que le PDF.</summary>
        private static bool IsTranslucent(ComposedPiece piece)
        {
            return piece.HighlightRole == HighlightRole.Annotation
                || (piece.Highlight.HasValue && piece.Highlight.Value.IsTranslucent);
        }

        // ------------------------------------------- signalements de correction

        // Les couleurs des relevés (13/09, demande de Rémi) : orthographe
        // rouge, grammaire bleu, typographie jaune, style vert (répétitions),
        // violet (adverbes en -ment), gris (verbes ternes). Le style se
        // distingue PAR RÈGLE : FindingPen(finding) tranche, la version par
        // catégorie sert aux en-têtes et aux filtres.
        private static readonly Pen SpellingPen = FrozenPen(Color.FromRgb(0xD6, 0x45, 0x41));
        private static readonly Pen GrammarPen = FrozenPen(Color.FromRgb(0x3B, 0x7D, 0xD8));
        private static readonly Pen TypographyPen = FrozenPen(Color.FromRgb(0xD9, 0xA4, 0x06));
        private static readonly Pen StylePen = FrozenPen(Color.FromRgb(0x2E, 0x9E, 0x6B));
        private static readonly Pen AdverbPen = FrozenPen(Color.FromRgb(0x8E, 0x44, 0xAD));
        private static readonly Pen FamiliarPen = FrozenPen(Color.FromRgb(0xC2, 0x7B, 0x2E));   // familier (1.0.5) : ocre
        private static readonly Pen NeologismPen = FrozenPen(Color.FromRgb(0x2A, 0x9D, 0x9F));  // néologismes (1.0.5) : sarcelle
        private static readonly Pen DullVerbPen = FrozenPen(Color.FromRgb(0x85, 0x85, 0x85));

        private static Pen FrozenPen(Color color)
        {
            return new Pen(new SolidColorBrush(color), 1.1, null, PenLineCap.Round, PenLineJoin.Round);
        }

        /// <summary>La couleur d'UN signalement — l'ondulé, la pastille de sa
        /// fiche, le menu contextuel : la catégorie, affinée par la règle
        /// pour le style.</summary>
        public static Pen FindingPen(Correction.Finding finding)
        {
            return LevelPen(finding.Level);
        }

        // LES TROIS NIVEAUX (2.2.0, lot 2) : la couleur ET le trait. Faute : un ondulé. À vérifier : des
        // tirets. Style : des points. Qui ne distingue pas les couleurs distingue encore les traits. Les
        // encres viennent de Chrome (ProofLevels) : elles suivent le thème et les skins.
        private static readonly Pen[] LevelPens = new Pen[4];

        public static Pen LevelPen(Correction.ProofLevel level)
        {
            var index = (int)level;
            if (LevelPens[index] == null)
            {
                var brush = ProofLevels.Brush(level);
                LevelPens[index] = level == Correction.ProofLevel.Verify
                    ? new Pen(brush, 1.3, new DashStyle(new double[] { 3, 2 }, 0), PenLineCap.Flat, PenLineJoin.Round)
                    : level == Correction.ProofLevel.Style
                        ? new Pen(brush, 1.5, new DashStyle(new double[] { 0.1, 2.2 }, 0), PenLineCap.Round, PenLineJoin.Round)
                        : new Pen(brush, 1.1, null, PenLineCap.Round, PenLineJoin.Round);
            }
            return LevelPens[index];
        }

        /// <summary>Le trait d'un niveau, pour la sonde : « ondulé », « tirets » ou « points ».</summary>
        internal static string LevelStroke(Correction.ProofLevel level)
        {
            return level == Correction.ProofLevel.Fault ? "ondulé" : level == Correction.ProofLevel.Verify ? "tirets" : "points";
        }

        private static void DrawMark(DrawingContext dc, double x1, double x2, double y, Correction.ProofLevel level)
        {
            var pen = LevelPen(level);
            if (level == Correction.ProofLevel.Fault) DrawSquiggle(dc, x1, x2, y, pen);
            else dc.DrawLine(pen, new Point(x1, y + 0.4), new Point(x2, y + 0.4));
        }

        public static Pen FindingPen(Correction.FindingCategory category, string ruleId)
        {
            if (category == Correction.FindingCategory.Style)
            {
                if (ruleId == Correction.Grammalecte.StyleChecker.AdverbRule) return AdverbPen;
                if (ruleId == Correction.Grammalecte.StyleChecker.DullVerbRule) return DullVerbPen;
            }
            return FindingPen(category);
        }

        /// <summary>Le libellé français d'une catégorie — filtres, en-têtes
        /// de groupe, dialogue des options : UNE source.</summary>
        public static string CategoryLabel(Correction.FindingCategory category)
        {
            switch (category)
            {
                case Correction.FindingCategory.Spelling: return "Orthographe";
                case Correction.FindingCategory.Grammar: return "Grammaire";
                case Correction.FindingCategory.Typography: return "Typographie";
                case Correction.FindingCategory.Familiar: return "Familier";
                case Correction.FindingCategory.Neologism: return "Néologismes";
                default: return "Style";
            }
        }

        /// <summary>La pastille d'un relevé (panneau, dialogue des options) :
        /// un rond de la couleur de l'ondulé.</summary>
        public static Border FindingDot(Pen pen, double size)
        {
            return new Border
            {
                Width = size,
                Height = size,
                CornerRadius = new CornerRadius(size / 2),
                Background = pen.Brush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 1, 6, 0)
            };
        }

        /// <summary>La couleur d'une catégorie — en-têtes de groupe et
        /// filtres du panneau Correction (le style y est vert).</summary>
        public static Pen FindingPen(Correction.FindingCategory category)
        {
            switch (category)
            {
                case Correction.FindingCategory.Spelling: return SpellingPen;
                case Correction.FindingCategory.Grammar: return GrammarPen;
                case Correction.FindingCategory.Typography: return TypographyPen;
                case Correction.FindingCategory.Familiar: return FamiliarPen;
                case Correction.FindingCategory.Neologism: return NeologismPen;
                default: return StylePen;
            }
        }

        /// <summary>Le zigzag d'un signalement, période 3 px, amplitude 1,3 px.</summary>
        private static void DrawSquiggle(DrawingContext dc, double x1, double x2,
            double y, Pen pen)
        {
            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open())
            {
                ctx.BeginFigure(new Point(x1, y), false);
                var up = true;
                for (var x = x1 + 1.5; x < x2; x += 1.5)
                {
                    ctx.LineTo(new Point(x, y + (up ? -1.3 : 1.3)));
                    up = !up;
                }
                ctx.LineTo(new Point(x2, y));
                ctx.EndFigure(false);
            }
            dc.DrawGeometry(null, pen, geometry);
        }

        /// <summary>Abscisse d'un offset plat sur une ligne composée — la
        /// géométrie du caret de ComposedView, factorisée pour que l'ondulé
        /// des signalements et le caret parlent du même pixel.</summary>
        public static double OffsetX(ComposedLine line, int offset, double left)
        {
            // Une ligne vide commence où sa composition l'a posée (15/10,
            // 1.0.6) : alinéa ou centrage compris — avant, le caret d'un
            // paragraphe vide tombait contre la marge.
            var x = left + line.X;
            double best = -1;
            var seenSource = false;
            foreach (var piece in line.Pieces)
            {
                if (piece.SourceStart < 0 || piece.SourceLength <= 0)
                {
                    // La marque d'une liste (puce, numéro) devant le texte : le
                    // caret d'un article vide se pose après elle.
                    // (Les espaces de la marque en bout de ligne sont rognés à
                    // zéro : leur largeur naturelle, pour un article vide.)
                    if (!seenSource && piece.SourceStart < 0 && (piece.HasText || piece.IsSpace))
                        x = left + piece.Origin.X + (piece.IsSpace ? piece.SpaceNatural : piece.VisualWidth());
                    continue;
                }
                seenSource = true;
                if (offset <= piece.SourceStart)
                {
                    if (best < 0) best = left + piece.Origin.X;
                    continue;
                }
                if (offset <= piece.SourceStart + piece.SourceLength)
                {
                    var into = offset - piece.SourceStart;
                    var dx = into == 0 ? 0
                        : piece.CharRights[Math.Min(into, piece.CharRights.Length) - 1];
                    return left + piece.Origin.X + dx;
                }
                x = left + piece.Origin.X
                    + (piece.CharRights != null && piece.CharRights.Length > 0
                        ? piece.CharRights[piece.CharRights.Length - 1]
                        : 0);
            }
            return best >= 0 && offset <= line.Start ? best : x;
        }

        /// <summary>One composed line (body or footnote), pieces drawn through
        /// translations at page position <paramref name="top"/>.</summary>
        /// <summary>Le corps du style d'un paragraphe (30/11) : ce qu'il faut
        /// pour poser la marque « ¶ » d'une ligne VIDE, qui n'a aucune pièce
        /// pour dire sa taille ni sa ligne de base. 0 : inconnu.</summary>
        private static double StyleSizeOf(Composition composition, int paragraphIndex)
        {
            if (composition == null || paragraphIndex < 0 || paragraphIndex >= composition.Paragraphs.Count) return 0;
            var layout = composition.Paragraphs[paragraphIndex];
            return layout == null || layout.Style == null ? 0 : layout.Style.FontSize;
        }

        /// <summary>styleSize : le corps du style du paragraphe, pour la marque
        /// d'une ligne vide (0 : inconnu).</summary>
        private static void DrawLine(DrawingContext dc, ComposedLine line, double left, double top,
            bool screenExtras = true, double styleSize = 0)
        {
            var baseline = top + line.Ascent;

            if (screenExtras && ShowLooseLines && line.Loose)
            {
                var extent = 0.0;
                foreach (var piece in line.Pieces) extent = Math.Max(extent, piece.Origin.X + piece.VisualWidth());
                if (extent > 1) dc.DrawRectangle(LooseBrush, null, new Rect(left, top, extent, Math.Max(1, line.Height)));
            }

            // Pass 1 — highlights, behind everything (spaces included). Les
            // teintes d'annotation (semi-transparentes) sont écran seulement.
            foreach (var piece in line.Pieces)
            {
                var highlight = Geo.HighlightBrush(piece);
                if (highlight == null) continue;
                if (!screenExtras && IsTranslucent(piece)) continue;
                var w = piece.VisualWidth();
                if (w < 0.1) continue;
                var size = piece.FontSizePx > 0 ? piece.FontSizePx : 16;
                dc.DrawRectangle(highlight, null, new Rect(
                    left + piece.Origin.X, baseline + piece.Origin.Y - size * 0.8,
                    w, size * 1.05));
            }

            var lastSize = styleSize > 0 ? styleSize : 14.0;
            var lineEnd = 0.0;
            var inked = false; // la ligne porte au moins une pièce de texte
            foreach (var piece in line.Pieces)
            {
                DrawDecorations(dc, piece, left, baseline);
                if (piece.FontSizePx > 0) { lastSize = piece.FontSizePx; inked = true; }
                lineEnd = Math.Max(lineEnd, piece.Origin.X + piece.VisualWidth());
                if (piece.IsSpace)
                {
                    // « · » au milieu de l'espace (marques d'impression, écran).
                    if (screenExtras && ShowMarks && piece.SpaceWidth > 1)
                        DrawMark(dc, "·", left + piece.Origin.X + piece.SpaceWidth / 2 - 1.5,
                            baseline + piece.Origin.Y, lastSize * 0.9);
                    continue;
                }
                if (piece.IsRule)
                {
                    dc.DrawRectangle(DefaultInk, null, new Rect(
                        left + piece.Rect.X, top + line.Height / 2,
                        piece.Rect.Width, piece.Rect.Height));
                    continue;
                }
                if (piece.IsAnchor)
                {
                    // L'ancre d'une image (0.50.0) : rien, sauf avec les
                    // caractères d'impression — une petite ancre, à l'écran.
                    if (screenExtras && ShowMarks)
                        DrawMark(dc, "⚓", left + piece.Origin.X - 1, baseline + piece.Origin.Y, lastSize * 0.8);
                    continue;
                }
                var x = left + piece.Origin.X;
                var y = baseline + piece.Origin.Y;
                var scaled = Math.Abs(piece.ScaleX - 1.0) > 0.001;
                var transform = scaled
                    ? Matrix.CreateScale(piece.ScaleX, 1.0) * Matrix.CreateTranslation(x, y)
                    : Matrix.CreateTranslation(x, y);
                using (dc.PushTransform(transform))
                {
                    if (piece.IsGlyphs)
                    {
                        var run = GlyphRunOf(piece);
                        if (run != null)
                        {
                            var ink = Geo.InkBrush(piece);
                            dc.DrawGlyphRun(ink, run);
                            // Le gras ÉMULÉ (29/09) : la face n'a pas de graisse
                            // propre (police variable) — le contour des glyphes,
                            // tracé au 1/28e du corps, épaissit le trait ; on ne
                            // laisse jamais Avalonia le simuler (voir Resolve).
                            if (piece.Face != null && piece.Face.SimulatedBold)
                                dc.DrawGeometry(null, new Pen(ink, Math.Max(0.6, piece.EmSize * 0.036)), run.BuildGeometry());
                        }
                    }
                    else if (piece.IsFallback)
                    {
                        var text = FallbackOf(piece);
                        if (text != null) dc.DrawText(text, new Point(0, -piece.FallbackBaseline));
                    }
                }
            }
            // Fin de paragraphe « ¶ », saut de ligne forcé « ↵ ».
            // UNE LIGNE VIDE (30/11, Rémi : « un léger décalage vertical des caractères d'impression sur les
            // premières pages ou les sauts de lignes répétés ») n'a ni pièce ni ascendante : sa marque
            // tombait contre la marge, une ligne trop haut, et plus petite que les autres. Elle prend
            // l'abscisse de la ligne (alinéa, centrage) et la ligne de base qu'aurait son texte.
            if (screenExtras && ShowMarks && (line.EndsParagraph || line.ForcedBreak))
                DrawMark(dc, line.ForcedBreak && !line.EndsParagraph ? "↵" : "¶",
                    left + (inked || lineEnd > 0 ? lineEnd : line.X) + 2,
                    inked || line.Ascent >= 1 ? baseline : top + Math.Min(lastSize * 0.9, Math.Max(1, line.Height - 2)),
                    lastSize * 0.85);
        }

        /// <summary>Underline and strikethrough, spaces included so the line
        /// runs unbroken under a whole passage. Font metrics when the glyph
        /// run carries them, sane ratios otherwise.</summary>
        private static void DrawDecorations(DrawingContext dc, ComposedPiece piece,
            double left, double baseline)
        {
            // Accessibilité (22/11) : les liens du texte (fiches, dates) soulignés À L'ÉCRAN, en plus de leur couleur.
            var underline = piece.Underline || (Settings.AppSettings.UnderlineLinks && (piece.InkRole == Print.InkRole.Accent || piece.InkRole == Print.InkRole.Time));
            if (!underline && !piece.Strike) return;
            var w = piece.VisualWidth();
            if (w < 0.1) return;
            var size = piece.FontSizePx > 0 ? piece.FontSizePx : 16;
            var face = piece.IsGlyphs ? piece.Face : null;
            var ink = Geo.InkBrush(piece);
            var x = left + piece.Origin.X;
            var y = baseline + piece.Origin.Y;
            if (underline)
            {
                var offset = face != null ? -face.UnderlinePosition * size : size * 0.09;
                var thickness = face != null
                    ? Math.Max(0.8, face.UnderlineThickness * size) : Math.Max(0.8, size * 0.05);
                dc.DrawRectangle(ink, null, new Rect(x, y + offset - thickness / 2, w, thickness)); // le trait centré sur la position (30/09)
            }
            if (piece.Strike)
            {
                var offset = face != null ? -face.StrikethroughPosition * size : -size * 0.3;
                var thickness = face != null
                    ? Math.Max(0.8, face.StrikethroughThickness * size) : Math.Max(0.8, size * 0.05);
                dc.DrawRectangle(ink, null, new Rect(x, y + offset - thickness / 2, w, thickness));
            }
        }

        // ------------------------------------------- objets natifs des pièces

        /// <summary>Le GlyphRun d'une pièce (P0) : bâti une fois depuis la
        /// face et les avances, gardé dans la pièce ; le compositeur l'efface
        /// quand la justification bouge les avances.</summary>
        private static GlyphRun GlyphRunOf(ComposedPiece piece)
        {
            var cached = piece.NativeCache as GlyphRun;
            if (cached != null) return cached;
            var glyphs = AvaloniaFontEngine.GlyphsOf(piece.Face);
            if (glyphs == null || piece.GlyphIndices.Length == 0) return null;
            // Avalonia porte les avances dans des GlyphInfo (indice, grappe, avance).
            var infos = new Avalonia.Media.TextFormatting.GlyphInfo[piece.GlyphIndices.Length];
            for (var i = 0; i < infos.Length; i++)
                infos[i] = new Avalonia.Media.TextFormatting.GlyphInfo(piece.GlyphIndices[i], i, piece.Advances[i]);
            var run = new GlyphRun(glyphs, piece.EmSize, (piece.Text ?? "").AsMemory(), infos);
            // DrawGlyphRun dessine à BaselineOrigin, qui vaut (0, ascendante)
            // par défaut : la ligne de base tombait une ascendante SOUS le
            // point où DrawLine l'avait déjà posée — le texte flottait sous
            // le caret et la sélection (27/09). La translation poussée par
            // DrawLine est la ligne de base : l'origine du run est (0, 0).
            run.BaselineOrigin = new Point(0, 0);
            piece.NativeCache = run;
            return run;
        }

        /// <summary>Le FormattedText d'un repli, dans l'encre de la pièce (les
        /// rôles du thème ne concernent que les glyphes ; un repli est rare).</summary>
        private static FormattedText FallbackOf(ComposedPiece piece)
        {
            var cached = piece.NativeCache as FormattedText;
            if (cached != null) return cached;
            var text = AvaloniaFontEngine.Format(piece.Face, piece.Text, piece.EmSize, Geo.InkBrush(piece));
            piece.NativeCache = text;
            return text;
        }
    }
}
