using System;
using System.Collections.Generic;
using System.Globalization;
using Marabook.Model;

namespace Marabook.Exchange
{
    /// <summary>Une image prête à partir dans un export : ses octets, son
    /// format, et la taille à laquelle elle s'affiche (en px d'écran).</summary>
    public sealed class ExportedImage
    {
        public byte[] Bytes;
        /// <summary>Avec le point, en minuscules : « .png », « .jpg »…</summary>
        public string Extension;
        public double Width, Height;
        /// <summary>Vrai : l'image a été RENDUE (cadre rogné, tourné, retouché) ; faux : le fichier du projet, tel quel.</summary>
        public bool Rendered;
        /// <summary>Ce qui distingue deux images exportées : la même image posée deux fois de la même façon ne part qu'une fois.</summary>
        public string Key;
    }

    /// <summary>LES IMAGES DANS LES EXPORTS (lot F des images, 07/12/2026).
    /// Ce que Word, l'EPUB, OpenDocument et Markdown ont en commun : la
    /// taille d'affichage, le numéro des figures, la légende — et LE RENDU
    /// D'UN CADRE. Un format qui ne sait pas rogner, tourner ni retoucher
    /// (EPUB, OpenDocument, Markdown) reçoit l'image telle que la page la
    /// montre, rendue ici en PNG ; Word, lui, garde l'image d'origine et
    /// reçoit les réglages (on peut les reprendre dans Word).</summary>
    public static class ImageExport
    {
        /// <summary>La résolution d'une image rendue : au plus 300 ppp à sa taille d'affichage…</summary>
        public const double MaxScale = 300.0 / 96.0;
        /// <summary>…et au plus tant de pixels sur son grand côté.</summary>
        public const int MaxSide = 3000;

        /// <summary>Un run qui porte une VRAIE image : ni emplacement vide, ni bloc de texte.</summary>
        public static bool IsPicture(TextRun run)
        {
            return run != null && run.ImageId != null && !run.IsImageSlot && !run.IsTextBlock;
        }

        /// <summary>Le numéro de chaque légende numérotée, dans l'ordre du texte — comme la composition les compte.</summary>
        public static Dictionary<TextRun, int> Figures(TextDocument document)
        {
            var figures = new Dictionary<TextRun, int>();
            if (document == null) return figures;
            var number = 0;
            foreach (var paragraph in document.Paragraphs)
                foreach (var run in paragraph.Runs)
                    if (run.ImageId != null && run.Image != null && run.Image.Numbered) figures[run] = ++number;
            return figures;
        }

        public static int FigureOf(Dictionary<TextRun, int> figures, TextRun run)
        {
            int number;
            return figures != null && run != null && figures.TryGetValue(run, out number) ? number : 0;
        }

        /// <summary>La légende d'un run image telle qu'elle s'écrit (« Figure 2 — … »), ou une chaîne vide.</summary>
        public static string CaptionOf(TextRun run, Dictionary<TextRun, int> figures)
        {
            if (!IsPicture(run) || run.Image == null) return "";
            return run.Image.CaptionText(FigureOf(figures, run));
        }

        public static string CreditOf(TextRun run)
        {
            if (!IsPicture(run) || run.Image == null || string.IsNullOrWhiteSpace(run.Image.Credit)) return "";
            return run.Image.Credit.Replace("\r", " ").Replace("\n", " ").Trim();
        }

        /// <summary>Reprend une légende lue dans un fichier : « Figure 3 — Le
        /// phare » redevient une légende NUMÉROTÉE « Le phare » (le numéro se
        /// recompte tout seul).</summary>
        public static void SetCaption(ImageLayout layout, string text)
        {
            if (layout == null) return;
            text = (text ?? "").Replace(' ', ' ').Trim();
            var word = ImageLayout.FigureWord + " ";
            if (text.StartsWith(word, StringComparison.CurrentCultureIgnoreCase))
            {
                var at = word.Length;
                var digits = 0;
                while (at < text.Length && char.IsDigit(text[at])) { at++; digits++; }
                if (digits > 0)
                {
                    var rest = text.Substring(at).TrimStart();
                    if (rest.Length == 0 || rest[0] == '—' || rest[0] == '–' || rest[0] == '-' || rest[0] == ':' || rest[0] == '.')
                    {
                        layout.Numbered = true;
                        text = rest.Length == 0 ? "" : rest.Substring(1).Trim();
                    }
                }
            }
            layout.Caption = text.Length == 0 ? null : text;
        }

        /// <summary>La taille d'affichage d'une image : celle de son placement,
        /// sinon ses pixels (à 96 ppp) réduits à la largeur de la colonne.</summary>
        public static void DisplaySize(TextRun run, Project project, double columnWidth, out double width, out double height)
        {
            var layout = run.Image ?? new ImageLayout();
            width = layout.Width;
            height = layout.Height;
            if (width > 0 && height > 0) return;
            var stored = project == null ? null : project.FindImage(run.ImageId);
            var ratio = 2.0 / 3.0;
            var pixels = 0;
            var pixelHeight = 0;
            var readable = stored != null && stored.Bytes != null
                && Platform.Images.TryGetSize(stored.Bytes, out pixels, out pixelHeight);
            if (!readable) { pixels = 0; pixelHeight = 0; }
            if (readable && pixels > 0) ratio = (double)pixelHeight / pixels;
            if (width <= 0) width = pixels > 0 ? pixels : 120;
            if (height <= 0) height = width * ratio;
            ImageLayout.FitInside(ref width, ref height, columnWidth, 0);
        }

        /// <summary>Le cadre d'un run à sa taille d'affichage, posé à l'origine.</summary>
        public static ImageFrame FrameOf(TextRun run, Project project, double width, double height)
        {
            var stored = project == null ? null : project.FindImage(run.ImageId);
            int pixelWidth = 0, pixelHeight = 0;
            if (stored == null || stored.Bytes == null || !Platform.Images.TryGetSize(stored.Bytes, out pixelWidth, out pixelHeight))
            { pixelWidth = 0; pixelHeight = 0; }
            return ImageFrame.Of(run.Image, new Box(0, 0, width, height), pixelWidth, pixelHeight);
        }

        /// <summary>Ce cadre change-t-il ce qu'on voit de l'image ? (L'ombre
        /// ne compte pas : elle déborde du cadre, les exports rendus ne la portent pas.)</summary>
        public static bool NeedsRender(ImageFrame frame)
        {
            if (frame == null || !frame.Framed) return false;
            return frame.Clips || Math.Abs(frame.Rotation) >= 0.01 || frame.FlipH || frame.FlipV || frame.Corner >= 0.01
                || frame.BorderWidth >= 0.01 || frame.Opacity <= 0.999 || frame.Retouch != null
                || Math.Abs(frame.Content.Width - frame.Frame.Width) >= 0.01 || Math.Abs(frame.Content.Height - frame.Frame.Height) >= 0.01;
        }

        /// <summary>L'image d'un run prête pour un export SANS réglages de
        /// cadre : rendue en PNG si son cadre la change, sinon le fichier du
        /// projet (converti en PNG quand le format n'est pas de ceux que
        /// <paramref name="keep"/> garde). null = pas d'image, ou illisible.</summary>
        public static ExportedImage For(TextRun run, Project project, double columnWidth, string[] keep)
        {
            if (!IsPicture(run) || project == null) return null;
            var stored = project.FindImage(run.ImageId);
            if (stored == null || stored.Bytes == null || stored.Bytes.Length == 0) return null;
            double width, height;
            DisplaySize(run, project, columnWidth, out width, out height);
            var frame = FrameOf(run, project, width, height);
            if (NeedsRender(frame))
            {
                var key = run.ImageId + "|" + RenderKey(run.Image, width, height);
                int pixelWidth, pixelHeight;
                var png = Render(stored.Bytes, run.Image, width, height, out pixelWidth, out pixelHeight);
                if (png != null)
                    return new ExportedImage { Bytes = png, Extension = ".png", Width = frame.Bounds.Width, Height = frame.Bounds.Height, Rendered = true, Key = key };
            }
            var extension = (stored.Extension ?? ".png").ToLowerInvariant();
            if (!extension.StartsWith(".")) extension = "." + extension;
            var bytes = stored.Bytes;
            if (keep != null && Array.IndexOf(keep, extension) < 0)
            {
                byte[] converted = null;
                try { converted = Platform.Images.ToPng(bytes); } catch (Exception) { converted = null; }
                if (converted == null) return null;
                bytes = converted;
                extension = ".png";
            }
            return new ExportedImage { Bytes = bytes, Extension = extension, Width = width, Height = height, Key = run.ImageId };
        }

        private static string RenderKey(ImageLayout layout, double width, double height)
        {
            var inv = CultureInfo.InvariantCulture;
            var retouch = ImageRetouch.Of(layout);
            return string.Join("|", new[]
            {
                width.ToString("0.#", inv), height.ToString("0.#", inv), layout.Fit ?? "", layout.Zoom.ToString("0.###", inv),
                layout.PanX.ToString("0.###", inv), layout.PanY.ToString("0.###", inv), layout.Rotation.ToString("0.##", inv),
                layout.FlipH ? "h" : "", layout.FlipV ? "v" : "", layout.Corner.ToString("0.#", inv),
                layout.BorderWidth.ToString("0.##", inv), layout.BorderColor ?? "", layout.Opacity.ToString("0.###", inv),
                retouch == null ? "" : retouch.Key
            });
        }

        /// <summary>LE RENDU D'UN CADRE : l'image telle que la page la montre —
        /// rognée, grossie, déplacée, en miroir, tournée, aux coins arrondis,
        /// bordée, estompée, retouchée — dans un PNG à fond transparent de la
        /// taille de l'emprise du cadre tourné. null = pas de décodeur, image
        /// illisible. L'ombre portée n'est pas rendue.</summary>
        public static byte[] Render(byte[] source, ImageLayout layout, double width, double height, out int rasterWidth, out int rasterHeight)
        {
            rasterWidth = 0;
            rasterHeight = 0;
            if (source == null || layout == null || width <= 0 || height <= 0) return null;
            int fullWidth, fullHeight;
            if (!Platform.Images.TryGetSize(source, out fullWidth, out fullHeight) || fullWidth <= 0 || fullHeight <= 0) return null;
            var frame = ImageFrame.Of(layout, new Box(0, 0, width, height), fullWidth, fullHeight);

            // L'échelle : les pixels de l'image, sans dépasser 300 ppp ni MaxSide.
            var scale = Math.Max(1, Math.Min(MaxScale, fullWidth / Math.Max(1, frame.Content.Width)));
            var bounds = frame.Bounds;
            var longest = Math.Max(bounds.Width, bounds.Height) * scale;
            if (longest > MaxSide) scale *= MaxSide / longest;
            rasterWidth = Math.Max(1, (int)Math.Ceiling(bounds.Width * scale - 0.001));
            rasterHeight = Math.Max(1, (int)Math.Ceiling(bounds.Height * scale - 0.001));

            int pixelWidth, pixelHeight;
            byte[] alpha;
            byte[] rgb;
            try { rgb = Platform.Images.ToRgb24Alpha(source, Math.Ceiling(frame.Content.Width * scale), out pixelWidth, out pixelHeight, out alpha); }
            catch (Exception) { return null; }
            if (rgb == null || pixelWidth <= 0 || pixelHeight <= 0 || rgb.Length < pixelWidth * pixelHeight * 3) return null;
            if (frame.Retouch != null) frame.Retouch.Apply(rgb, pixelWidth * pixelHeight);

            int borderR = 0, borderG = 0, borderB = 0;
            var border = frame.BorderWidth;
            if (border >= 0.01) ParseColor(frame.BorderColor, out borderR, out borderG, out borderB);

            var radians = -frame.Rotation * Math.PI / 180;
            var cos = Math.Cos(radians);
            var sin = Math.Sin(radians);
            var centerX = width / 2;
            var centerY = height / 2;
            var halfW = width / 2;
            var halfH = height / 2;
            var corner = frame.Corner;
            var content = frame.Content;
            var result = new byte[rasterWidth * rasterHeight * 4];
            for (var oy = 0; oy < rasterHeight; oy++)
                for (var ox = 0; ox < rasterWidth; ox++)
                {
                    // Le point de la page, ramené dans le repère du cadre non tourné.
                    var px = bounds.X + (ox + 0.5) / scale - centerX;
                    var py = bounds.Y + (oy + 0.5) / scale - centerY;
                    var fx = px * cos - py * sin;
                    var fy = px * sin + py * cos;

                    // La distance au bord du cadre arrondi (négative à l'intérieur).
                    var qx = Math.Abs(fx) - (halfW - corner);
                    var qy = Math.Abs(fy) - (halfH - corner);
                    var outside = Math.Sqrt(Math.Max(qx, 0) * Math.Max(qx, 0) + Math.Max(qy, 0) * Math.Max(qy, 0));
                    var distance = outside + Math.Min(Math.Max(qx, qy), 0) - corner;
                    var coverage = 0.5 - distance * scale;
                    if (coverage <= 0) continue;
                    if (coverage > 1) coverage = 1;

                    double r = 0, g = 0, b = 0, a = 0;
                    var u = (fx + centerX - content.X) / content.Width;
                    var v = (fy + centerY - content.Y) / content.Height;
                    if (u >= 0 && u < 1 && v >= 0 && v < 1)
                    {
                        if (frame.FlipH) u = 1 - u;
                        if (frame.FlipV) v = 1 - v;
                        Sample(rgb, alpha, pixelWidth, pixelHeight, u * pixelWidth - 0.5, v * pixelHeight - 0.5, out r, out g, out b, out a);
                    }
                    if (border >= 0.01)
                    {
                        // La bordure, à l'intérieur du cadre : elle recouvre le contenu.
                        var mix = (distance + border) * scale + 0.5;
                        if (mix >= 1) { r = borderR; g = borderG; b = borderB; a = 1; }
                        else if (mix > 0)
                        {
                            var under = a * (1 - mix);
                            var total = mix + under;
                            r = (borderR * mix + r * under) / total;
                            g = (borderG * mix + g * under) / total;
                            b = (borderB * mix + b * under) / total;
                            a = total;
                        }
                    }
                    a *= coverage * frame.Opacity;
                    if (a <= 0) continue;
                    var o = (oy * rasterWidth + ox) * 4;
                    result[o] = ToByte(r);
                    result[o + 1] = ToByte(g);
                    result[o + 2] = ToByte(b);
                    result[o + 3] = ToByte(a * 255);
                }
            return PngEncoder.Rgba(result, rasterWidth, rasterHeight);
        }

        private static byte ToByte(double value)
        {
            return (byte)Math.Max(0, Math.Min(255, Math.Round(value)));
        }

        /// <summary>Un pixel pris entre quatre voisins (bilinéaire), l'alpha pesant sur la couleur.</summary>
        private static void Sample(byte[] rgb, byte[] alpha, int width, int height, double x, double y, out double r, out double g, out double b, out double a)
        {
            var x0 = (int)Math.Floor(x);
            var y0 = (int)Math.Floor(y);
            var tx = x - x0;
            var ty = y - y0;
            r = g = b = a = 0;
            for (var j = 0; j < 2; j++)
                for (var i = 0; i < 2; i++)
                {
                    var weight = (i == 0 ? 1 - tx : tx) * (j == 0 ? 1 - ty : ty);
                    if (weight <= 0) continue;
                    var sx = Math.Max(0, Math.Min(width - 1, x0 + i));
                    var sy = Math.Max(0, Math.Min(height - 1, y0 + j));
                    var index = sy * width + sx;
                    var opacity = alpha == null ? 1.0 : alpha[index] / 255.0;
                    var w = weight * opacity;
                    r += rgb[index * 3] * w;
                    g += rgb[index * 3 + 1] * w;
                    b += rgb[index * 3 + 2] * w;
                    a += w;
                }
            if (a > 0) { r /= a; g /= a; b /= a; }
        }

        public static void ParseColor(string color, out int r, out int g, out int b)
        {
            r = g = b = 0;
            var hex = (color ?? "").Trim().TrimStart('#');
            if (hex.Length == 8) hex = hex.Substring(2); // « #AARRGGBB »
            if (hex.Length != 6) return;
            int value;
            if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value)) return;
            r = (value >> 16) & 0xFF;
            g = (value >> 8) & 0xFF;
            b = value & 0xFF;
        }

        /// <summary>« RRGGBB » d'une couleur de bordure, noir par défaut.</summary>
        public static string Hex(string color)
        {
            int r, g, b;
            ParseColor(string.IsNullOrEmpty(color) ? ImageFrame.DefaultBorderColor : color, out r, out g, out b);
            return r.ToString("X2", CultureInfo.InvariantCulture) + g.ToString("X2", CultureInfo.InvariantCulture) + b.ToString("X2", CultureInfo.InvariantCulture);
        }

        /// <summary>LES LÉGENDES AU RETOUR (Word, OpenDocument) : un
        /// paragraphe au style « Légende » qui suit un paragraphe portant une
        /// image redevient la légende de cette image — et le suivant, aligné à
        /// droite, son crédit. Le paragraphe absorbé quitte le texte.</summary>
        public static void AbsorbCaptions(TextDocument document, Func<TextParagraph, bool> isCaption)
        {
            if (document == null || isCaption == null) return;
            for (var i = 0; i + 1 < document.Paragraphs.Count; i++)
            {
                TextRun image = null;
                foreach (var run in document.Paragraphs[i].Runs)
                    if (IsPicture(run) && run.Image != null) image = run; // la dernière image du paragraphe
                if (image == null || image.Image.HasCaption) continue;
                var next = document.Paragraphs[i + 1];
                if (!isCaption(next) || HasElement(next)) continue;
                var text = PlainOf(next);
                if (text.Length == 0) continue;
                if (next.AlignOverride == "right") image.Image.Credit = text; // un crédit seul
                else SetCaption(image.Image, text);
                document.Paragraphs.RemoveAt(i + 1);
                if (i + 1 < document.Paragraphs.Count && string.IsNullOrWhiteSpace(image.Image.Credit))
                {
                    var credit = document.Paragraphs[i + 1];
                    if (isCaption(credit) && credit.AlignOverride == "right" && !HasElement(credit) && PlainOf(credit).Length > 0)
                    {
                        image.Image.Credit = PlainOf(credit);
                        document.Paragraphs.RemoveAt(i + 1);
                    }
                }
            }
        }

        private static bool HasElement(TextParagraph paragraph)
        {
            foreach (var run in paragraph.Runs)
                if (run.ImageId != null || run.FootnoteId != null || run.IsRule) return true;
            return false;
        }

        private static string PlainOf(TextParagraph paragraph)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var run in paragraph.Runs)
            {
                if (run.IsLineBreak) sb.Append(' ');
                else if (run.Text != null) sb.Append(run.Text);
            }
            return sb.ToString().Trim();
        }
    }
}
