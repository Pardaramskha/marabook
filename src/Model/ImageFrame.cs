using System;

namespace Marabook.Model
{
    /// <summary>LE CADRE D'UNE IMAGE ET SON CONTENU (lot B des images,
    /// 05/12/2026). Une image SIMPLE est son propre cadre : le contenu remplit
    /// le rectangle posé, rien n'est rogné, tourné ni décoré. Une image EN
    /// CADRE (ImageLayout.Framed) sépare les deux, à la manière d'InDesign :
    /// le cadre est le rectangle posé sur la page ; le contenu — l'image
    /// entière — s'y ajuste (« remplir » ou « adapter »), s'y grossit (Zoom)
    /// et s'y déplace (PanX, PanY). Ce qui dépasse du cadre est rogné à
    /// l'affichage et à l'impression, jamais dans le fichier : le rognage se
    /// reprend à tout moment.
    ///
    /// Cette classe est la SEULE à faire ce calcul : l'écran, le PDF, le
    /// contrôle de résolution et les exports la lisent tous. Géométrie pure,
    /// sans dépendance.</summary>
    public sealed class ImageFrame
    {
        /// <summary>Le cadre, non tourné, dans le repère où il a été donné (la page).</summary>
        public Box Frame;

        /// <summary>L'image ENTIÈRE dans ce repère : elle peut dépasser du cadre (rognée) ou y flotter.</summary>
        public Box Content;

        /// <summary>Ce qu'on voit du contenu : son intersection avec le cadre.</summary>
        public Box Visible;

        /// <summary>La part de l'image que montre le cadre, en fractions (0 à 1) de
        /// l'image d'origine — miroirs compris : c'est le rognage à donner à un export.</summary>
        public double SourceX, SourceY, SourceWidth = 1, SourceHeight = 1;

        /// <summary>Le contenu dépasse du cadre : il faut rogner au dessin.</summary>
        public bool Clips;

        /// <summary>Mode avancé : faux pour une image simple (rien de ce qui suit n'a cours).</summary>
        public bool Framed;

        public double Rotation;   // degrés, sens horaire
        public bool FlipH, FlipV;
        public double Corner;      // rayon, borné à la moitié du plus petit côté
        public double BorderWidth;
        public string BorderColor; // « #RRGGBB »
        public double Shadow;      // 0 à 1
        public double Opacity = 1; // 0 à 1

        /// <summary>Les retouches du contenu (lot E, 07/12) : luminosité, contraste, niveaux de gris — null = aucune.</summary>
        public ImageRetouch Retouch;

        /// <summary>L'emprise du cadre TOURNÉ : le rectangle droit qui le contient.</summary>
        public Box Bounds;

        // L'ombre portée : une géométrie fixe, seule sa force se règle.
        public const double ShadowOffsetY = 2.5;
        public const double ShadowBlur = 7;
        public const double ShadowDarkness = 0.6; // l'opacité de l'ombre à pleine force
        public const string DefaultBorderColor = "#000000";
        public const double MaxZoom = 8;

        /// <summary>Le cadre n'a ni rognage, ni rotation, ni miroir, ni décor : il se dessine comme une image simple.</summary>
        public bool IsPlain
        {
            get
            {
                return !Clips && Math.Abs(Rotation) < 0.01 && !FlipH && !FlipV && Corner < 0.01 && BorderWidth < 0.01
                    && Shadow < 0.001 && Opacity > 0.999 && Retouch == null && Same(Content, Frame);
            }
        }

        private static bool Same(Box a, Box b)
        {
            return Math.Abs(a.X - b.X) < 0.01 && Math.Abs(a.Y - b.Y) < 0.01 && Math.Abs(a.Width - b.Width) < 0.01 && Math.Abs(a.Height - b.Height) < 0.01;
        }

        /// <summary>Le cadre d'un placement posé dans <paramref name="frame"/>,
        /// pour une image de pixelWidth × pixelHeight (0 = illisible : le
        /// contenu remplit le cadre).</summary>
        public static ImageFrame Of(ImageLayout layout, Box frame, int pixelWidth, int pixelHeight)
        {
            var result = new ImageFrame { Frame = frame, Content = frame, Visible = frame, Bounds = frame };
            if (layout == null || !layout.Framed) return result;
            result.Framed = true;
            result.Rotation = Normalize(layout.Rotation);
            result.FlipH = layout.FlipH;
            result.FlipV = layout.FlipV;
            result.Corner = Math.Max(0, Math.Min(layout.Corner, Math.Min(frame.Width, frame.Height) / 2));
            result.BorderWidth = Math.Max(0, Math.Min(layout.BorderWidth, Math.Min(frame.Width, frame.Height) / 2));
            result.BorderColor = string.IsNullOrEmpty(layout.BorderColor) ? DefaultBorderColor : layout.BorderColor;
            result.Shadow = Math.Max(0, Math.Min(1, layout.Shadow));
            result.Opacity = Math.Max(0, Math.Min(1, layout.Opacity));
            result.Retouch = ImageRetouch.Of(layout);
            result.Bounds = RotatedBounds(frame, result.Rotation);
            if (pixelWidth <= 0 || pixelHeight <= 0 || frame.Width <= 0 || frame.Height <= 0) return result;

            var byWidth = frame.Width / pixelWidth;
            var byHeight = frame.Height / pixelHeight;
            var scale = layout.Fit == ImageLayout.FitWhole ? Math.Min(byWidth, byHeight) : Math.Max(byWidth, byHeight);
            scale *= Math.Max(1, Math.Min(MaxZoom, layout.Zoom));
            var width = pixelWidth * scale;
            var height = pixelHeight * scale;
            var panX = Math.Max(0, Math.Min(1, layout.PanX));
            var panY = Math.Max(0, Math.Min(1, layout.PanY));
            result.Content = new Box(frame.X + (frame.Width - width) * panX, frame.Y + (frame.Height - height) * panY, width, height);

            var left = Math.Max(frame.X, result.Content.X);
            var top = Math.Max(frame.Y, result.Content.Y);
            var right = Math.Min(frame.Right, result.Content.Right);
            var bottom = Math.Min(frame.Bottom, result.Content.Bottom);
            result.Visible = new Box(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
            result.Clips = width > frame.Width + 0.01 || height > frame.Height + 0.01;
            result.SourceWidth = Math.Min(1, result.Visible.Width / width);
            result.SourceHeight = Math.Min(1, result.Visible.Height / height);
            result.SourceX = Math.Max(0, (left - result.Content.X) / width);
            result.SourceY = Math.Max(0, (top - result.Content.Y) / height);
            // Miroir : ce qu'on voit à gauche du cadre vient de la droite de l'image.
            if (result.FlipH) result.SourceX = Math.Max(0, 1 - result.SourceX - result.SourceWidth);
            if (result.FlipV) result.SourceY = Math.Max(0, 1 - result.SourceY - result.SourceHeight);
            return result;
        }

        /// <summary>Un angle ramené dans ]−180 ; 180].</summary>
        public static double Normalize(double degrees)
        {
            if (double.IsNaN(degrees) || double.IsInfinity(degrees)) return 0;
            degrees %= 360;
            if (degrees > 180) degrees -= 360;
            if (degrees <= -180) degrees += 360;
            return degrees;
        }

        /// <summary>L'emprise d'un rectangle tourné autour de son centre.</summary>
        public static Box RotatedBounds(Box rect, double degrees)
        {
            if (Math.Abs(degrees) < 0.01) return rect;
            var radians = degrees * Math.PI / 180;
            var cos = Math.Abs(Math.Cos(radians));
            var sin = Math.Abs(Math.Sin(radians));
            var width = rect.Width * cos + rect.Height * sin;
            var height = rect.Width * sin + rect.Height * cos;
            return new Box(rect.X + (rect.Width - width) / 2, rect.Y + (rect.Height - height) / 2, width, height);
        }

        /// <summary>Le facteur (au plus 1) qui fait tenir un cadre w × h, tourné, dans maxWidth × maxHeight (0 = sans borne).</summary>
        public static double FitFactor(double width, double height, double degrees, double maxWidth, double maxHeight)
        {
            if (width <= 0 || height <= 0) return 1;
            var bounds = RotatedBounds(new Box(0, 0, width, height), degrees);
            var factor = 1.0;
            if (maxWidth > 0 && bounds.Width > maxWidth) factor = Math.Min(factor, maxWidth / bounds.Width);
            if (maxHeight > 0 && bounds.Height > maxHeight) factor = Math.Min(factor, maxHeight / bounds.Height);
            return factor;
        }

        /// <summary>Un point de la page ramené dans le repère du cadre non tourné
        /// (la rotation défaite autour du centre) : pour savoir ce qu'on touche.</summary>
        public Pos ToFrameSpace(double x, double y)
        {
            if (Math.Abs(Rotation) < 0.01) return new Pos(x, y);
            var cx = Frame.X + Frame.Width / 2;
            var cy = Frame.Y + Frame.Height / 2;
            var radians = -Rotation * Math.PI / 180;
            var cos = Math.Cos(radians);
            var sin = Math.Sin(radians);
            var dx = x - cx;
            var dy = y - cy;
            return new Pos(cx + dx * cos - dy * sin, cy + dx * sin + dy * cos);
        }

        /// <summary>Un point du repère du cadre, tourné avec lui : où il tombe sur la page.</summary>
        public Pos ToPageSpace(double x, double y)
        {
            if (Math.Abs(Rotation) < 0.01) return new Pos(x, y);
            var cx = Frame.X + Frame.Width / 2;
            var cy = Frame.Y + Frame.Height / 2;
            var radians = Rotation * Math.PI / 180;
            var cos = Math.Cos(radians);
            var sin = Math.Sin(radians);
            var dx = x - cx;
            var dy = y - cy;
            return new Pos(cx + dx * cos - dy * sin, cy + dx * sin + dy * cos);
        }

        /// <summary>Le déplacement du contenu qu'un glisser de (dx, dy) — donné
        /// dans le repère du cadre — demande : les nouveaux PanX / PanY. Sans
        /// jeu sur un axe (le contenu y fait juste la taille du cadre), l'axe
        /// ne bouge pas.</summary>
        public void PanBy(double dx, double dy, double startPanX, double startPanY, out double panX, out double panY)
        {
            var slackX = Frame.Width - Content.Width;
            var slackY = Frame.Height - Content.Height;
            panX = Math.Abs(slackX) < 0.5 ? startPanX : Math.Max(0, Math.Min(1, startPanX + dx / slackX));
            panY = Math.Abs(slackY) < 0.5 ? startPanY : Math.Max(0, Math.Min(1, startPanY + dy / slackY));
        }

        /// <summary>L'ombre portée d'un rectangle arrondi, en raster : l'alpha (0
        /// à 255) d'un rectangle de width × height aux coins de rayon corner,
        /// flouté sur « blur » px. L'image rendue déborde le rectangle de
        /// « pad » px de chaque côté (rendu en sortie). Trois passes de
        /// moyenne glissante : un flou gaussien à l'œil.</summary>
        public static byte[] ShadowAlpha(double width, double height, double corner, double blur, out int rasterWidth, out int rasterHeight, out int pad)
        {
            pad = (int)Math.Ceiling(blur * 1.5) + 1;
            var w = Math.Max(1, (int)Math.Round(width));
            var h = Math.Max(1, (int)Math.Round(height));
            rasterWidth = w + 2 * pad;
            rasterHeight = h + 2 * pad;
            var radius = Math.Max(0, Math.Min(corner, Math.Min(w, h) / 2.0));
            var plane = new float[rasterWidth * rasterHeight];
            for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                {
                    var inside = true;
                    if (radius > 0.5)
                    {
                        // Le centre du coin le plus proche, s'il y en a un pour ce point.
                        var cx = x + 0.5 < radius ? radius : x + 0.5 > w - radius ? w - radius : -1;
                        var cy = y + 0.5 < radius ? radius : y + 0.5 > h - radius ? h - radius : -1;
                        if (cx >= 0 && cy >= 0)
                        {
                            var dx = x + 0.5 - cx;
                            var dy = y + 0.5 - cy;
                            inside = dx * dx + dy * dy <= radius * radius;
                        }
                    }
                    if (inside) plane[(y + pad) * rasterWidth + x + pad] = 1;
                }
            var box = Math.Max(1, (int)Math.Round(blur / 2));
            var scratch = new float[plane.Length];
            for (var pass = 0; pass < 3; pass++)
            {
                BoxBlur(plane, scratch, rasterWidth, rasterHeight, box, true);
                BoxBlur(scratch, plane, rasterWidth, rasterHeight, box, false);
            }
            var alpha = new byte[plane.Length];
            for (var i = 0; i < plane.Length; i++) alpha[i] = (byte)Math.Max(0, Math.Min(255, Math.Round(plane[i] * 255)));
            return alpha;
        }

        private static void BoxBlur(float[] source, float[] target, int width, int height, int radius, bool horizontal)
        {
            var span = 2 * radius + 1;
            var lines = horizontal ? height : width;
            var length = horizontal ? width : height;
            for (var line = 0; line < lines; line++)
            {
                var sum = 0f;
                for (var i = -radius; i <= radius; i++)
                    if (i >= 0 && i < length) sum += source[horizontal ? line * width + i : i * width + line];
                for (var i = 0; i < length; i++)
                {
                    target[horizontal ? line * width + i : i * width + line] = sum / span;
                    var leaving = i - radius;
                    var entering = i + radius + 1;
                    if (leaving >= 0) sum -= source[horizontal ? line * width + leaving : leaving * width + line];
                    if (entering < length) sum += source[horizontal ? line * width + entering : entering * width + line];
                }
            }
        }
    }
}
