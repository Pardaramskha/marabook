using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Xml;
using Marabook.Model;
using SkiaSharp;

namespace Marabook.App
{
    /// <summary>LE DESSIN D'UN SVG (A5 bis, 06/12/2026). Le fichier entre dans
    /// le projet TEL QUEL et se redessine à la taille demandée : net à
    /// l'écran, net à l'impression (le PDF le tire à 600 ppp de sa taille
    /// posée). Un moteur maison, sur Skia, pour le SVG « statique » que
    /// produisent Inkscape, Illustrator, Figma et les banques d'icônes :
    /// groupes et transformations, formes, chemins, remplissage et contour
    /// (tirets, extrémités), opacité, dégradés linéaires et radiaux, « use »
    /// et « symbol », découpe (clip-path), texte simple, images incorporées,
    /// styles en attributs, en « style » et en feuille « style » à sélecteurs
    /// simples (balise, .classe, #id).
    /// PAS LU, et ignoré sans bruit : filtres (flous, ombres), masques,
    /// motifs, marqueurs de flèche, texte sur chemin, animations, scripts,
    /// fichiers liés. Un SVG qui en dépend se dessine sans eux.</summary>
    public static class SvgImage
    {
        /// <summary>Le plus grand côté du dessin tiré pour l'écran.</summary>
        public const int ScreenSide = 2048;
        private const int MaxSide = 8192;
        private const int MaxElements = 200000;

        private static readonly ConditionalWeakTable<byte[], object> Screen = new ConditionalWeakTable<byte[], object>();
        private static readonly object None = new object();

        /// <summary>Le SVG tiré en PNG pour l'écran (une fois par fichier) ; null = illisible.</summary>
        public static byte[] ScreenPng(byte[] bytes)
        {
            if (bytes == null) return null;
            object cached;
            if (Screen.TryGetValue(bytes, out cached)) return cached as byte[];
            byte[] png = null;
            try
            {
                using (var bitmap = Render(bytes, 0))
                    if (bitmap != null)
                        using (var image = SKImage.FromBitmap(bitmap))
                        using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
                            png = data == null ? null : data.ToArray();
            }
            catch (Exception) { png = null; }
            try { Screen.Add(bytes, (object)png ?? None); }
            catch (ArgumentException) { }
            return png;
        }

        /// <summary>Le SVG dessiné à cette largeur en pixels (0 = la taille
        /// d'écran : son plus grand côté à ScreenSide) ; null = illisible.</summary>
        public static SKBitmap Render(byte[] bytes, int width)
        {
            if (!VectorImage.IsSvg(bytes)) return null;
            try
            {
                var document = new XmlDocument { XmlResolver = null };
                using (var reader = VectorImage.Reader(bytes)) document.Load(reader);
                var root = document.DocumentElement;
                if (root == null || root.LocalName != "svg") return null;

                var viewBox = VectorImage.ViewBox(root.GetAttribute("viewBox"));
                double nominalWidth, nominalHeight;
                VectorImage.NominalSize(root.GetAttribute("width"), root.GetAttribute("height"), viewBox, out nominalWidth, out nominalHeight);
                if (viewBox == null) viewBox = new[] { 0, 0, nominalWidth, nominalHeight };

                if (width <= 0) width = (int)Math.Round(nominalWidth * ScreenSide / Math.Max(nominalWidth, nominalHeight));
                width = Math.Max(1, width);
                var height = Math.Max(1, (int)Math.Round(width * nominalHeight / nominalWidth));
                if (width > MaxSide || height > MaxSide)
                {
                    var shrink = (double)MaxSide / Math.Max(width, height);
                    width = Math.Max(1, (int)Math.Round(width * shrink));
                    height = Math.Max(1, (int)Math.Round(height * shrink));
                }

                var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
                using (var canvas = new SKCanvas(bitmap))
                {
                    canvas.Clear(SKColors.Transparent);
                    // Le viewBox dans l'image : « meet » centré (la règle par défaut), ou étiré si le fichier le demande.
                    var aspect = (root.GetAttribute("preserveAspectRatio") ?? "").Trim();
                    float sx = (float)(width / viewBox[2]), sy = (float)(height / viewBox[3]);
                    if (!aspect.StartsWith("none", StringComparison.Ordinal))
                    {
                        var s = Math.Min(sx, sy);
                        canvas.Translate((float)(width - viewBox[2] * s) / 2, (float)(height - viewBox[3] * s) / 2);
                        sx = sy = s;
                    }
                    canvas.Scale(sx, sy);
                    canvas.Translate((float)-viewBox[0], (float)-viewBox[1]);

                    var drawing = new Drawing(document, (float)viewBox[2], (float)viewBox[3]);
                    drawing.Children(root, drawing.Inherit(new State(), root), canvas, 0);
                }
                return bitmap;
            }
            catch (Exception) { return null; }
        }

        // ============================================================ l'état hérité

        private sealed class Paint
        {
            public bool IsNone;
            public bool IsCurrent;
            public SKColor Color;
            public string Url; // l'identifiant d'un dégradé
            public static readonly Paint Black = new Paint { Color = SKColors.Black };
            public static readonly Paint Nothing = new Paint { IsNone = true };
        }

        private sealed class State
        {
            public Paint Fill = Paint.Black, Stroke = Paint.Nothing;
            public SKColor Color = SKColors.Black;
            public float StrokeWidth = 1, MiterLimit = 4, FillOpacity = 1, StrokeOpacity = 1, DashOffset, FontSize = 16;
            public SKStrokeCap Cap = SKStrokeCap.Butt;
            public SKStrokeJoin Join = SKStrokeJoin.Miter;
            public float[] Dash;
            public bool EvenOdd, Bold, Italic, Hidden;
            public string FontFamily;
            public int Anchor; // 0 début, 1 milieu, 2 fin

            public State Clone() { return (State)MemberwiseClone(); }
        }

        // ============================================================ le dessin

        private sealed class Drawing
        {
            private readonly Dictionary<string, XmlElement> _ids = new Dictionary<string, XmlElement>(StringComparer.Ordinal);
            private readonly List<KeyValuePair<string, Dictionary<string, string>>> _rules = new List<KeyValuePair<string, Dictionary<string, string>>>();
            private readonly float _viewWidth, _viewHeight;
            private int _drawn;

            public Drawing(XmlDocument document, float viewWidth, float viewHeight)
            {
                _viewWidth = viewWidth;
                _viewHeight = viewHeight;
                Index(document.DocumentElement, 0);
            }

            private void Index(XmlElement element, int depth)
            {
                if (depth > 256) return;
                var id = element.GetAttribute("id");
                if (id.Length > 0 && !_ids.ContainsKey(id)) _ids[id] = element;
                if (element.LocalName == "style") ReadSheet(element.InnerText);
                foreach (XmlNode child in element.ChildNodes)
                {
                    var childElement = child as XmlElement;
                    if (childElement != null) Index(childElement, depth + 1);
                }
            }

            // ---------------------------------------------------- styles

            private void ReadSheet(string css)
            {
                if (string.IsNullOrEmpty(css)) return;
                for (var at = css.IndexOf("/*", StringComparison.Ordinal); at >= 0; at = css.IndexOf("/*", StringComparison.Ordinal))
                {
                    var end = css.IndexOf("*/", at + 2, StringComparison.Ordinal);
                    css = css.Remove(at, end < 0 ? css.Length - at : end + 2 - at);
                }
                foreach (var block in css.Split('}'))
                {
                    var brace = block.IndexOf('{');
                    if (brace <= 0) continue;
                    var declarations = Declarations(block.Substring(brace + 1));
                    if (declarations.Count == 0) continue;
                    foreach (var selector in block.Substring(0, brace).Split(','))
                    {
                        var name = selector.Trim();
                        if (name.Length == 0 || name.IndexOfAny(new[] { ' ', '>', '[', ':', '+', '~', '@' }) >= 0) continue; // seulement balise, .classe, #id
                        _rules.Add(new KeyValuePair<string, Dictionary<string, string>>(name, declarations));
                    }
                }
            }

            private static Dictionary<string, string> Declarations(string text)
            {
                var result = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var part in (text ?? "").Split(';'))
                {
                    var colon = part.IndexOf(':');
                    if (colon <= 0) continue;
                    var value = part.Substring(colon + 1).Trim();
                    var bang = value.IndexOf('!');
                    if (bang >= 0) value = value.Substring(0, bang).Trim();
                    result[part.Substring(0, colon).Trim().ToLowerInvariant()] = value;
                }
                return result;
            }

            private static bool Matches(string selector, XmlElement element)
            {
                if (selector == "*") return true;
                if (selector[0] == '#') return element.GetAttribute("id") == selector.Substring(1);
                var dot = selector.IndexOf('.');
                if (dot < 0) return element.LocalName == selector;
                if (dot > 0 && element.LocalName != selector.Substring(0, dot)) return false;
                var classes = " " + element.GetAttribute("class").Replace('\t', ' ').Replace('\n', ' ') + " ";
                foreach (var wanted in selector.Substring(dot + 1).Split('.'))
                    if (wanted.Length > 0 && classes.IndexOf(" " + wanted + " ", StringComparison.Ordinal) < 0) return false;
                return true;
            }

            /// <summary>Les propriétés d'un élément : ses attributs de présentation,
            /// puis les règles de la feuille, puis son attribut « style ».</summary>
            private Dictionary<string, string> Properties(XmlElement element)
            {
                var result = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (XmlAttribute attribute in element.Attributes)
                    if (attribute.Prefix.Length == 0 || attribute.Prefix == "xlink") result[attribute.LocalName] = attribute.Value.Trim();
                foreach (var rule in _rules)
                    if (Matches(rule.Key, element))
                        foreach (var declaration in rule.Value) result[declaration.Key] = declaration.Value;
                string inline;
                if (result.TryGetValue("style", out inline))
                    foreach (var declaration in Declarations(inline)) result[declaration.Key] = declaration.Value;
                return result;
            }

            private static string Get(Dictionary<string, string> properties, string name)
            {
                string value;
                return properties.TryGetValue(name, out value) && value.Length > 0 && value != "inherit" ? value : null;
            }

            private float Number(Dictionary<string, string> properties, string name, float fallback, float reference)
            {
                var value = VectorImage.Length(Get(properties, name), reference);
                return double.IsNaN(value) ? fallback : (float)value;
            }

            private float Diagonal { get { return (float)Math.Sqrt((_viewWidth * _viewWidth + _viewHeight * _viewHeight) / 2); } }

            public State Inherit(State parent, XmlElement element) { return Inherit(parent, Properties(element)); }

            private State Inherit(State parent, Dictionary<string, string> p)
            {
                var s = parent.Clone();
                var value = Get(p, "color");
                SKColor color;
                if (value != null && TryColor(value, out color)) s.Color = color;
                if ((value = Get(p, "fill")) != null) s.Fill = ParsePaint(value, s.Fill);
                if ((value = Get(p, "stroke")) != null) s.Stroke = ParsePaint(value, s.Stroke);
                if (Get(p, "stroke-width") != null) s.StrokeWidth = Math.Max(0, Number(p, "stroke-width", s.StrokeWidth, Diagonal));
                if (Get(p, "stroke-miterlimit") != null) s.MiterLimit = Math.Max(1, Number(p, "stroke-miterlimit", s.MiterLimit, 1));
                if ((value = Get(p, "fill-opacity")) != null) s.FillOpacity = Opacity(value, s.FillOpacity);
                if ((value = Get(p, "stroke-opacity")) != null) s.StrokeOpacity = Opacity(value, s.StrokeOpacity);
                if ((value = Get(p, "stroke-linecap")) != null) s.Cap = value == "round" ? SKStrokeCap.Round : value == "square" ? SKStrokeCap.Square : SKStrokeCap.Butt;
                if ((value = Get(p, "stroke-linejoin")) != null) s.Join = value == "round" ? SKStrokeJoin.Round : value == "bevel" ? SKStrokeJoin.Bevel : SKStrokeJoin.Miter;
                if ((value = Get(p, "stroke-dasharray")) != null) s.Dash = Dashes(value);
                if (Get(p, "stroke-dashoffset") != null) s.DashOffset = Number(p, "stroke-dashoffset", 0, Diagonal);
                if ((value = Get(p, "fill-rule")) != null) s.EvenOdd = value == "evenodd";
                if ((value = Get(p, "visibility")) != null) s.Hidden = value == "hidden" || value == "collapse";
                if (Get(p, "font-size") != null) s.FontSize = Math.Max(0, Number(p, "font-size", s.FontSize, s.FontSize));
                if ((value = Get(p, "font-family")) != null) s.FontFamily = value;
                if ((value = Get(p, "font-weight")) != null)
                {
                    int weight;
                    s.Bold = value == "bold" || value == "bolder" || (int.TryParse(value, out weight) && weight >= 600);
                }
                if ((value = Get(p, "font-style")) != null) s.Italic = value == "italic" || value == "oblique";
                if ((value = Get(p, "text-anchor")) != null) s.Anchor = value == "middle" ? 1 : value == "end" ? 2 : 0;
                return s;
            }

            private static float Opacity(string text, float fallback)
            {
                if (string.IsNullOrEmpty(text)) return fallback;
                text = text.Trim();
                var percent = text.EndsWith("%", StringComparison.Ordinal);
                float value;
                if (!float.TryParse(percent ? text.Substring(0, text.Length - 1) : text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return fallback;
                return Math.Max(0, Math.Min(1, percent ? value / 100 : value));
            }

            private float[] Dashes(string text)
            {
                if (text == "none") return null;
                var numbers = new List<float>();
                foreach (var part in text.Split(new[] { ' ', ',', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var value = VectorImage.Length(part, Diagonal);
                    if (double.IsNaN(value) || value < 0) return null;
                    numbers.Add((float)value);
                }
                if (numbers.Count == 0) return null;
                if (numbers.Count % 2 == 1) numbers.AddRange(numbers.ToArray()); // une liste impaire se répète
                var sum = 0f;
                foreach (var number in numbers) sum += number;
                return sum <= 0 ? null : numbers.ToArray();
            }

            private static Paint ParsePaint(string text, Paint fallback)
            {
                text = text.Trim();
                if (text == "none" || text == "transparent") return Paint.Nothing;
                if (text == "currentColor" || text == "currentcolor") return new Paint { IsCurrent = true };
                if (text.StartsWith("url(", StringComparison.Ordinal))
                {
                    var close = text.IndexOf(')');
                    if (close < 0) return fallback;
                    var id = text.Substring(4, close - 4).Trim().Trim('"', '\'').TrimStart('#');
                    var paint = new Paint { Url = id, IsNone = true };
                    // Après l'url, la couleur de repli (« url(#a) red ») ; sans elle, rien.
                    var rest = text.Substring(close + 1).Trim();
                    SKColor color;
                    if (rest.Length > 0 && rest != "none" && TryColor(rest, out color)) { paint.Color = color; paint.IsNone = false; }
                    return paint;
                }
                SKColor parsed;
                return TryColor(text, out parsed) ? new Paint { Color = parsed } : fallback;
            }

            // ---------------------------------------------------- l'arbre

            public void Children(XmlElement parent, State state, SKCanvas canvas, int depth)
            {
                foreach (XmlNode child in parent.ChildNodes)
                {
                    var element = child as XmlElement;
                    if (element != null) Draw(element, state, canvas, depth + 1);
                }
            }

            private void Draw(XmlElement element, State parent, SKCanvas canvas, int depth)
            {
                if (depth > 64 || ++_drawn > MaxElements) return;
                var name = element.LocalName;
                switch (name)
                {
                    case "defs": case "style": case "title": case "desc": case "metadata": case "symbol": case "clipPath": case "mask":
                    case "linearGradient": case "radialGradient": case "pattern": case "marker": case "filter": case "script":
                    case "foreignObject": case "animate": case "animateTransform": case "set":
                        return;
                }
                var p = Properties(element);
                if (Get(p, "display") == "none") return;
                var state = Inherit(parent, p);

                var saved = canvas.Save();
                try
                {
                    var transform = Get(p, "transform");
                    if (transform != null)
                    {
                        var matrix = Transform(transform);
                        canvas.Concat(ref matrix);
                    }
                    Clip(Get(p, "clip-path"), canvas);
                    var opacity = Opacity(Get(p, "opacity"), 1);
                    if (opacity <= 0) return;
                    if (opacity < 1)
                        using (var layer = new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Round(opacity * 255)) })
                            canvas.SaveLayer(layer);

                    switch (name)
                    {
                        case "g": case "a": case "switch":
                            Children(element, state, canvas, depth);
                            break;
                        case "svg": // un SVG dans le SVG : posé à x, y (son propre viewBox n'est pas lu)
                            canvas.Translate(Number(p, "x", 0, _viewWidth), Number(p, "y", 0, _viewHeight));
                            Children(element, state, canvas, depth);
                            break;
                        case "use":
                            Use(element, p, state, canvas, depth);
                            break;
                        case "text":
                            Text(element, p, state, canvas);
                            break;
                        case "image":
                            Image(p, canvas);
                            break;
                        default:
                            using (var path = Shape(name, p))
                                if (path != null && !state.Hidden)
                                {
                                    path.FillType = state.EvenOdd ? SKPathFillType.EvenOdd : SKPathFillType.Winding;
                                    Fill(path, state, canvas);
                                    Stroke(path, state, canvas);
                                }
                            break;
                    }
                }
                finally { canvas.RestoreToCount(saved); }
            }

            private static string Href(Dictionary<string, string> p)
            {
                var href = Get(p, "href");
                return href == null ? null : href.Trim();
            }

            private void Use(XmlElement element, Dictionary<string, string> p, State state, SKCanvas canvas, int depth)
            {
                var href = Href(p);
                XmlElement target;
                if (href == null || !href.StartsWith("#", StringComparison.Ordinal) || !_ids.TryGetValue(href.Substring(1), out target)) return;
                for (XmlNode up = element; up != null; up = up.ParentNode) if (ReferenceEquals(up, target)) return; // il se citerait lui-même
                canvas.Translate(Number(p, "x", 0, _viewWidth), Number(p, "y", 0, _viewHeight));
                if (target.LocalName == "symbol" || target.LocalName == "svg")
                {
                    // Un symbole à viewBox : ramené dans la boîte que « use » lui donne.
                    var box = VectorImage.ViewBox(target.GetAttribute("viewBox"));
                    var width = Number(p, "width", float.NaN, _viewWidth);
                    var height = Number(p, "height", float.NaN, _viewHeight);
                    if (box != null && width > 0 && height > 0)
                    {
                        var s = (float)Math.Min(width / box[2], height / box[3]);
                        canvas.Translate((float)(width - box[2] * s) / 2, (float)(height - box[3] * s) / 2);
                        canvas.Scale(s, s);
                        canvas.Translate((float)-box[0], (float)-box[1]);
                    }
                    Children(target, Inherit(state, target), canvas, depth);
                }
                else Draw(target, state, canvas, depth);
            }

            private void Clip(string value, SKCanvas canvas)
            {
                if (value == null || !value.StartsWith("url(", StringComparison.Ordinal)) return;
                var close = value.IndexOf(')');
                XmlElement clip;
                if (close < 0 || !_ids.TryGetValue(value.Substring(4, close - 4).Trim().Trim('"', '\'').TrimStart('#'), out clip) || clip.LocalName != "clipPath") return;
                if (clip.GetAttribute("clipPathUnits") == "objectBoundingBox") return; // pas lu : mieux vaut tout montrer que tout cacher
                using (var union = new SKPath())
                {
                    var own = clip.GetAttribute("transform");
                    foreach (XmlNode child in clip.ChildNodes)
                    {
                        var element = child as XmlElement;
                        if (element == null) continue;
                        var p = Properties(element);
                        using (var path = Shape(element.LocalName, p))
                        {
                            if (path == null) continue;
                            var transform = Get(p, "transform");
                            if (transform != null) path.Transform(Transform(transform));
                            if (Get(p, "clip-rule") == "evenodd") path.FillType = SKPathFillType.EvenOdd;
                            union.AddPath(path);
                        }
                    }
                    if (own.Length > 0) union.Transform(Transform(own));
                    canvas.ClipPath(union, SKClipOperation.Intersect, true);
                }
            }

            // ---------------------------------------------------- formes

            private SKPath Shape(string name, Dictionary<string, string> p)
            {
                switch (name)
                {
                    case "path":
                    {
                        var d = Get(p, "d");
                        return d == null ? null : SKPath.ParseSvgPathData(d);
                    }
                    case "rect":
                    {
                        float width = Number(p, "width", 0, _viewWidth), height = Number(p, "height", 0, _viewHeight);
                        if (width <= 0 || height <= 0) return null;
                        float x = Number(p, "x", 0, _viewWidth), y = Number(p, "y", 0, _viewHeight);
                        float rx = Number(p, "rx", float.NaN, _viewWidth), ry = Number(p, "ry", float.NaN, _viewHeight);
                        if (float.IsNaN(rx)) rx = ry;
                        if (float.IsNaN(ry)) ry = rx;
                        var path = new SKPath();
                        if (float.IsNaN(rx) || rx <= 0 || ry <= 0) path.AddRect(new SKRect(x, y, x + width, y + height));
                        else path.AddRoundRect(new SKRect(x, y, x + width, y + height), Math.Min(rx, width / 2), Math.Min(ry, height / 2));
                        return path;
                    }
                    case "circle":
                    {
                        var r = Number(p, "r", 0, Diagonal);
                        if (r <= 0) return null;
                        var path = new SKPath();
                        path.AddCircle(Number(p, "cx", 0, _viewWidth), Number(p, "cy", 0, _viewHeight), r);
                        return path;
                    }
                    case "ellipse":
                    {
                        float rx = Number(p, "rx", 0, _viewWidth), ry = Number(p, "ry", 0, _viewHeight);
                        if (rx <= 0 || ry <= 0) return null;
                        float cx = Number(p, "cx", 0, _viewWidth), cy = Number(p, "cy", 0, _viewHeight);
                        var path = new SKPath();
                        path.AddOval(new SKRect(cx - rx, cy - ry, cx + rx, cy + ry));
                        return path;
                    }
                    case "line":
                    {
                        var path = new SKPath();
                        path.MoveTo(Number(p, "x1", 0, _viewWidth), Number(p, "y1", 0, _viewHeight));
                        path.LineTo(Number(p, "x2", 0, _viewWidth), Number(p, "y2", 0, _viewHeight));
                        return path;
                    }
                    case "polyline": case "polygon":
                    {
                        var numbers = Numbers(Get(p, "points"));
                        if (numbers.Count < 4) return null;
                        var path = new SKPath();
                        path.MoveTo(numbers[0], numbers[1]);
                        for (var i = 2; i + 1 < numbers.Count; i += 2) path.LineTo(numbers[i], numbers[i + 1]);
                        if (name == "polygon") path.Close();
                        return path;
                    }
                    default: return null;
                }
            }

            /// <summary>Une suite de nombres à la mode SVG : « 10,20 30-5.5.5 1e2 ».</summary>
            private static List<float> Numbers(string text)
            {
                var result = new List<float>();
                if (text == null) return result;
                var i = 0;
                while (i < text.Length)
                {
                    var c = text[i];
                    if (!(char.IsDigit(c) || c == '-' || c == '+' || c == '.')) { i++; continue; }
                    var start = i;
                    if (c == '-' || c == '+') i++;
                    var dot = false;
                    while (i < text.Length)
                    {
                        c = text[i];
                        if (char.IsDigit(c)) i++;
                        else if (c == '.' && !dot) { dot = true; i++; }
                        else if ((c == 'e' || c == 'E') && i + 1 < text.Length && (char.IsDigit(text[i + 1]) || ((text[i + 1] == '-' || text[i + 1] == '+') && i + 2 < text.Length && char.IsDigit(text[i + 2]))))
                        {
                            i += 2;
                            while (i < text.Length && char.IsDigit(text[i])) i++;
                            break;
                        }
                        else break;
                    }
                    float value;
                    if (float.TryParse(text.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out value)) result.Add(value);
                    else if (i == start) i++;
                }
                return result;
            }

            private static SKMatrix Transform(string text)
            {
                var matrix = SKMatrix.CreateIdentity();
                var at = 0;
                while (at < text.Length)
                {
                    var open = text.IndexOf('(', at);
                    if (open < 0) break;
                    var close = text.IndexOf(')', open);
                    if (close < 0) break;
                    var name = text.Substring(at, open - at).Trim(' ', ',', '\t', '\n', '\r');
                    var n = Numbers(text.Substring(open + 1, close - open - 1));
                    var step = SKMatrix.CreateIdentity();
                    switch (name)
                    {
                        case "matrix":
                            if (n.Count >= 6) step = new SKMatrix { ScaleX = n[0], SkewY = n[1], SkewX = n[2], ScaleY = n[3], TransX = n[4], TransY = n[5], Persp2 = 1 };
                            break;
                        case "translate":
                            if (n.Count >= 1) step = SKMatrix.CreateTranslation(n[0], n.Count > 1 ? n[1] : 0);
                            break;
                        case "scale":
                            if (n.Count >= 1) step = SKMatrix.CreateScale(n[0], n.Count > 1 ? n[1] : n[0]);
                            break;
                        case "rotate":
                            if (n.Count >= 3) step = SKMatrix.CreateRotationDegrees(n[0], n[1], n[2]);
                            else if (n.Count >= 1) step = SKMatrix.CreateRotationDegrees(n[0]);
                            break;
                        case "skewX":
                            if (n.Count >= 1) step = SKMatrix.CreateSkew((float)Math.Tan(n[0] * Math.PI / 180), 0);
                            break;
                        case "skewY":
                            if (n.Count >= 1) step = SKMatrix.CreateSkew(0, (float)Math.Tan(n[0] * Math.PI / 180));
                            break;
                    }
                    matrix = SKMatrix.Concat(matrix, step);
                    at = close + 1;
                }
                return matrix;
            }

            // ---------------------------------------------------- remplissage et contour

            private void Fill(SKPath path, State state, SKCanvas canvas)
            {
                using (var paint = PaintFor(state.Fill, state, state.FillOpacity, path.Bounds))
                {
                    if (paint == null) return;
                    paint.Style = SKPaintStyle.Fill;
                    canvas.DrawPath(path, paint);
                }
            }

            private void Stroke(SKPath path, State state, SKCanvas canvas)
            {
                if (state.StrokeWidth <= 0) return;
                using (var paint = PaintFor(state.Stroke, state, state.StrokeOpacity, path.Bounds))
                {
                    if (paint == null) return;
                    paint.Style = SKPaintStyle.Stroke;
                    paint.StrokeWidth = state.StrokeWidth;
                    paint.StrokeCap = state.Cap;
                    paint.StrokeJoin = state.Join;
                    paint.StrokeMiter = state.MiterLimit;
                    if (state.Dash != null)
                        using (var effect = SKPathEffect.CreateDash(state.Dash, state.DashOffset))
                        {
                            paint.PathEffect = effect;
                            canvas.DrawPath(path, paint);
                            return;
                        }
                    canvas.DrawPath(path, paint);
                }
            }

            private SKPaint PaintFor(Paint source, State state, float opacity, SKRect bounds)
            {
                if (source == null) return null;
                if (source.Url != null)
                {
                    var shader = Gradient(source.Url, bounds, 0);
                    if (shader != null)
                        return new SKPaint { IsAntialias = true, Shader = shader, Color = SKColors.Black.WithAlpha((byte)Math.Round(opacity * 255)) };
                }
                if (source.IsNone) return null;
                var color = source.IsCurrent ? state.Color : source.Color;
                return new SKPaint { IsAntialias = true, Color = color.WithAlpha((byte)Math.Round(color.Alpha * opacity)) };
            }

            // ---------------------------------------------------- dégradés

            /// <summary>Un attribut d'un dégradé, hérité au besoin de celui qu'il cite (href).</summary>
            private string GradientValue(XmlElement gradient, string name, int depth)
            {
                for (var hop = 0; gradient != null && hop < 8; hop++)
                {
                    if (gradient.HasAttribute(name)) return gradient.GetAttribute(name).Trim();
                    var href = gradient.GetAttribute("href");
                    if (href.Length == 0) href = gradient.GetAttribute("href", "http://www.w3.org/1999/xlink");
                    XmlElement next;
                    if (href.Length < 2 || !_ids.TryGetValue(href.Substring(1), out next)) return null;
                    gradient = next;
                }
                return null;
            }

            private XmlElement StopsOwner(XmlElement gradient)
            {
                for (var hop = 0; gradient != null && hop < 8; hop++)
                {
                    foreach (XmlNode child in gradient.ChildNodes)
                    {
                        var element = child as XmlElement;
                        if (element != null && element.LocalName == "stop") return gradient;
                    }
                    var href = gradient.GetAttribute("href");
                    if (href.Length == 0) href = gradient.GetAttribute("href", "http://www.w3.org/1999/xlink");
                    XmlElement next;
                    if (href.Length < 2 || !_ids.TryGetValue(href.Substring(1), out next)) return null;
                    gradient = next;
                }
                return null;
            }

            private static float Coordinate(string text, float fallback, bool unit, float reference)
            {
                if (string.IsNullOrEmpty(text)) return fallback;
                if (unit)
                {
                    // Dans la boîte de la forme : une fraction, ou un pourcentage.
                    var value = VectorImage.Length(text, 1);
                    return double.IsNaN(value) ? fallback : (float)value;
                }
                var length = VectorImage.Length(text, reference);
                return double.IsNaN(length) ? fallback : (float)length;
            }

            private SKShader Gradient(string id, SKRect bounds, int depth)
            {
                XmlElement gradient;
                if (!_ids.TryGetValue(id, out gradient)) return null;
                var radial = gradient.LocalName == "radialGradient";
                if (!radial && gradient.LocalName != "linearGradient") return null;

                var owner = StopsOwner(gradient);
                if (owner == null) return null;
                var colors = new List<SKColor>();
                var positions = new List<float>();
                foreach (XmlNode child in owner.ChildNodes)
                {
                    var stop = child as XmlElement;
                    if (stop == null || stop.LocalName != "stop") continue;
                    var p = Properties(stop);
                    var color = SKColors.Black;
                    var text = Get(p, "stop-color");
                    if (text != null) TryColor(text, out color);
                    var opacity = Opacity(Get(p, "stop-opacity"), 1);
                    var offset = Opacity(Get(p, "offset"), 0);
                    if (positions.Count > 0 && offset < positions[positions.Count - 1]) offset = positions[positions.Count - 1];
                    colors.Add(color.WithAlpha((byte)Math.Round(color.Alpha * opacity)));
                    positions.Add(offset);
                }
                if (colors.Count == 0) return null;
                if (colors.Count == 1) return SKShader.CreateColor(colors[0]);

                var unit = GradientValue(gradient, "gradientUnits", 0) != "userSpaceOnUse";
                if (unit && (bounds.Width <= 0 || bounds.Height <= 0)) return null; // une forme sans surface n'a pas de boîte
                var matrix = unit
                    ? SKMatrix.Concat(SKMatrix.CreateTranslation(bounds.Left, bounds.Top), SKMatrix.CreateScale(bounds.Width, bounds.Height))
                    : SKMatrix.CreateIdentity();
                var own = GradientValue(gradient, "gradientTransform", 0);
                if (!string.IsNullOrEmpty(own)) matrix = SKMatrix.Concat(matrix, Transform(own));
                var spread = GradientValue(gradient, "spreadMethod", 0);
                var mode = spread == "reflect" ? SKShaderTileMode.Mirror : spread == "repeat" ? SKShaderTileMode.Repeat : SKShaderTileMode.Clamp;

                if (!radial)
                {
                    var start = new SKPoint(Coordinate(GradientValue(gradient, "x1", 0), 0, unit, _viewWidth), Coordinate(GradientValue(gradient, "y1", 0), 0, unit, _viewHeight));
                    var end = new SKPoint(Coordinate(GradientValue(gradient, "x2", 0), unit ? 1 : _viewWidth, unit, _viewWidth), Coordinate(GradientValue(gradient, "y2", 0), 0, unit, _viewHeight));
                    if (start == end) return SKShader.CreateColor(colors[colors.Count - 1]);
                    return SKShader.CreateLinearGradient(start, end, colors.ToArray(), positions.ToArray(), mode, matrix);
                }
                var center = new SKPoint(Coordinate(GradientValue(gradient, "cx", 0), unit ? 0.5f : _viewWidth / 2, unit, _viewWidth), Coordinate(GradientValue(gradient, "cy", 0), unit ? 0.5f : _viewHeight / 2, unit, _viewHeight));
                var radius = Coordinate(GradientValue(gradient, "r", 0), unit ? 0.5f : Diagonal / 2, unit, Diagonal);
                if (radius <= 0) return SKShader.CreateColor(colors[colors.Count - 1]);
                var focus = new SKPoint(Coordinate(GradientValue(gradient, "fx", 0), center.X, unit, _viewWidth), Coordinate(GradientValue(gradient, "fy", 0), center.Y, unit, _viewHeight));
                if (focus == center) return SKShader.CreateRadialGradient(center, radius, colors.ToArray(), positions.ToArray(), mode, matrix);
                return SKShader.CreateTwoPointConicalGradient(focus, 0, center, radius, colors.ToArray(), positions.ToArray(), mode, matrix);
            }

            // ---------------------------------------------------- texte, images

            private sealed class Piece { public string Text; public State State; public float X, Width; }

            private void Text(XmlElement element, Dictionary<string, string> p, State state, SKCanvas canvas)
            {
                if (state.Hidden) return;
                var x = First(Get(p, "x"), 0, _viewWidth) + First(Get(p, "dx"), 0, _viewWidth);
                var y = First(Get(p, "y"), 0, _viewHeight) + First(Get(p, "dy"), 0, _viewHeight);
                var line = new List<Piece>();
                var first = true;
                foreach (XmlNode child in element.ChildNodes)
                {
                    var span = child as XmlElement;
                    if (span != null && span.LocalName != "tspan") continue;
                    var pieceState = state;
                    if (span != null)
                    {
                        var sp = Properties(span);
                        if (Get(sp, "display") == "none") continue;
                        pieceState = Inherit(state, sp);
                        if (Get(sp, "x") != null || Get(sp, "y") != null)
                        {
                            // Une position donnée : la ligne en cours se dessine, une autre commence.
                            Flush(line, x, y, canvas);
                            if (Get(sp, "x") != null) x = First(Get(sp, "x"), x, _viewWidth);
                            if (Get(sp, "y") != null) y = First(Get(sp, "y"), y, _viewHeight);
                        }
                        x += First(Get(sp, "dx"), 0, _viewWidth);
                        var dy = First(Get(sp, "dy"), 0, _viewHeight);
                        if (dy != 0) { Flush(line, x, y, canvas); y += dy; }
                    }
                    else if (child.NodeType != XmlNodeType.Text && child.NodeType != XmlNodeType.CDATA && child.NodeType != XmlNodeType.SignificantWhitespace && child.NodeType != XmlNodeType.Whitespace) continue;
                    var text = Collapse(span != null ? span.InnerText : child.Value);
                    if (first) text = text.TrimStart();
                    if (text.Length == 0) continue;
                    first = false;
                    line.Add(new Piece { Text = text, State = pieceState });
                }
                Flush(line, x, y, canvas);
            }

            private float First(string list, float fallback, float reference)
            {
                if (list == null) return fallback;
                var parts = list.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 0) return fallback;
                var value = VectorImage.Length(parts[0], reference);
                return double.IsNaN(value) ? fallback : (float)value;
            }

            private static string Collapse(string text)
            {
                if (text == null) return "";
                // Comme un navigateur : toute suite de blancs (retours à la ligne compris) vaut une espace.
                var builder = new System.Text.StringBuilder(text.Length);
                foreach (var c in text)
                {
                    var blank = c == ' ' || c == '\t' || c == '\n' || c == '\r';
                    if (!blank) builder.Append(c);
                    else if (builder.Length == 0 || builder[builder.Length - 1] != ' ') builder.Append(' ');
                }
                return builder.ToString();
            }

            private void Flush(List<Piece> line, float x, float y, SKCanvas canvas)
            {
                if (line.Count == 0) return;
                var last = line[line.Count - 1];
                last.Text = last.Text.TrimEnd();
                var total = 0f;
                var fonts = new List<SKFont>();
                try
                {
                    foreach (var piece in line)
                    {
                        var family = (piece.State.FontFamily ?? "").Split(',')[0].Trim().Trim('"', '\'');
                        if (family == "sans-serif" || family == "system-ui") family = "Arial";
                        else if (family == "serif") family = "Times New Roman";
                        else if (family == "monospace") family = "Courier New";
                        var typeface = SKTypeface.FromFamilyName(family.Length == 0 ? null : family,
                            piece.State.Bold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal, SKFontStyleWidth.Normal,
                            piece.State.Italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright) ?? SKTypeface.Default;
                        var font = new SKFont(typeface, piece.State.FontSize) { Subpixel = true, Edging = SKFontEdging.Antialias };
                        fonts.Add(font);
                        piece.X = total;
                        using (var measure = new SKPaint(font)) piece.Width = measure.MeasureText(piece.Text);
                        total += piece.Width;
                    }
                    var anchor = line[0].State.Anchor;
                    var origin = x - (anchor == 1 ? total / 2 : anchor == 2 ? total : 0);
                    for (var i = 0; i < line.Count; i++)
                    {
                        var piece = line[i];
                        var bounds = new SKRect(origin + piece.X, y - piece.State.FontSize, origin + piece.X + piece.Width, y + piece.State.FontSize * 0.25f);
                        using (var fill = PaintFor(piece.State.Fill, piece.State, piece.State.FillOpacity, bounds))
                            if (fill != null) canvas.DrawText(piece.Text, origin + piece.X, y, fonts[i], fill);
                        if (piece.State.StrokeWidth > 0)
                            using (var stroke = PaintFor(piece.State.Stroke, piece.State, piece.State.StrokeOpacity, bounds))
                                if (stroke != null)
                                {
                                    stroke.Style = SKPaintStyle.Stroke;
                                    stroke.StrokeWidth = piece.State.StrokeWidth;
                                    stroke.StrokeJoin = piece.State.Join;
                                    canvas.DrawText(piece.Text, origin + piece.X, y, fonts[i], stroke);
                                }
                    }
                }
                finally
                {
                    foreach (var font in fonts) font.Dispose();
                    line.Clear();
                }
            }

            /// <summary>Une image incorporée au SVG (« data: ») ; un fichier lié n'est jamais lu.</summary>
            private void Image(Dictionary<string, string> p, SKCanvas canvas)
            {
                var href = Href(p);
                if (href == null || !href.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase)) return;
                var comma = href.IndexOf(',');
                if (comma < 0 || href.IndexOf(";base64", 0, comma, StringComparison.OrdinalIgnoreCase) < 0) return;
                byte[] bytes;
                try { bytes = Convert.FromBase64String(href.Substring(comma + 1).Replace("\n", "").Replace("\r", "").Replace(" ", "")); }
                catch (FormatException) { return; }
                if (VectorImage.IsSvg(bytes)) return; // pas de SVG dans le SVG : la porte des boucles
                using (var bitmap = SKBitmap.Decode(bytes))
                {
                    if (bitmap == null) return;
                    float width = Number(p, "width", bitmap.Width, _viewWidth), height = Number(p, "height", bitmap.Height, _viewHeight);
                    if (width <= 0 || height <= 0) return;
                    float x = Number(p, "x", 0, _viewWidth), y = Number(p, "y", 0, _viewHeight);
                    var target = new SKRect(x, y, x + width, y + height);
                    if (Get(p, "preserveAspectRatio") != "none")
                    {
                        var s = Math.Min(width / bitmap.Width, height / bitmap.Height);
                        float w = bitmap.Width * s, h = bitmap.Height * s;
                        target = new SKRect(x + (width - w) / 2, y + (height - h) / 2, x + (width + w) / 2, y + (height + h) / 2);
                    }
                    using (var paint = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true })
                        canvas.DrawBitmap(bitmap, target, paint);
                }
            }
        }

        // ============================================================ couleurs

        private static bool TryColor(string text, out SKColor color)
        {
            color = SKColors.Black;
            if (string.IsNullOrEmpty(text)) return false;
            text = text.Trim().ToLowerInvariant();
            if (text[0] == '#')
            {
                var hex = text.Substring(1);
                if (hex.Length == 3 || hex.Length == 4)
                {
                    var wide = "";
                    foreach (var c in hex) wide += "" + c + c;
                    hex = wide;
                }
                uint value;
                if ((hex.Length != 6 && hex.Length != 8) || !uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value)) return false;
                color = hex.Length == 6
                    ? new SKColor((byte)(value >> 16), (byte)(value >> 8), (byte)value)
                    : new SKColor((byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value); // #rrvvbbaa
                return true;
            }
            if (text.StartsWith("rgb", StringComparison.Ordinal))
            {
                int open = text.IndexOf('('), close = text.IndexOf(')');
                if (open < 0 || close < open) return false;
                var parts = text.Substring(open + 1, close - open - 1).Split(new[] { ',', ' ', '/' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 3) return false;
                var channels = new byte[3];
                for (var i = 0; i < 3; i++)
                {
                    var percent = parts[i].EndsWith("%", StringComparison.Ordinal);
                    float value;
                    if (!float.TryParse(percent ? parts[i].Substring(0, parts[i].Length - 1) : parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return false;
                    channels[i] = (byte)Math.Max(0, Math.Min(255, Math.Round(percent ? value * 2.55 : value)));
                }
                byte alpha = 255;
                if (parts.Length > 3)
                {
                    var percent = parts[3].EndsWith("%", StringComparison.Ordinal);
                    float value;
                    if (float.TryParse(percent ? parts[3].Substring(0, parts[3].Length - 1) : parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                        alpha = (byte)Math.Max(0, Math.Min(255, Math.Round((percent ? value / 100 : value) * 255)));
                }
                color = new SKColor(channels[0], channels[1], channels[2], alpha);
                return true;
            }
            uint named;
            if (!Named.TryGetValue(text, out named)) return false;
            color = new SKColor((byte)(named >> 16), (byte)(named >> 8), (byte)named);
            return true;
        }

        private static readonly Dictionary<string, uint> Named = BuildNamed();

        private static Dictionary<string, uint> BuildNamed()
        {
            const string table =
                "aliceblue f0f8ff antiquewhite faebd7 aqua 00ffff aquamarine 7fffd4 azure f0ffff beige f5f5dc bisque ffe4c4 black 000000 blanchedalmond ffebcd blue 0000ff " +
                "blueviolet 8a2be2 brown a52a2a burlywood deb887 cadetblue 5f9ea0 chartreuse 7fff00 chocolate d2691e coral ff7f50 cornflowerblue 6495ed cornsilk fff8dc " +
                "crimson dc143c cyan 00ffff darkblue 00008b darkcyan 008b8b darkgoldenrod b8860b darkgray a9a9a9 darkgreen 006400 darkgrey a9a9a9 darkkhaki bdb76b " +
                "darkmagenta 8b008b darkolivegreen 556b2f darkorange ff8c00 darkorchid 9932cc darkred 8b0000 darksalmon e9967a darkseagreen 8fbc8f darkslateblue 483d8b " +
                "darkslategray 2f4f4f darkslategrey 2f4f4f darkturquoise 00ced1 darkviolet 9400d3 deeppink ff1493 deepskyblue 00bfff dimgray 696969 dimgrey 696969 " +
                "dodgerblue 1e90ff firebrick b22222 floralwhite fffaf0 forestgreen 228b22 fuchsia ff00ff gainsboro dcdcdc ghostwhite f8f8ff gold ffd700 goldenrod daa520 " +
                "gray 808080 green 008000 greenyellow adff2f grey 808080 honeydew f0fff0 hotpink ff69b4 indianred cd5c5c indigo 4b0082 ivory fffff0 khaki f0e68c " +
                "lavender e6e6fa lavenderblush fff0f5 lawngreen 7cfc00 lemonchiffon fffacd lightblue add8e6 lightcoral f08080 lightcyan e0ffff lightgoldenrodyellow fafad2 " +
                "lightgray d3d3d3 lightgreen 90ee90 lightgrey d3d3d3 lightpink ffb6c1 lightsalmon ffa07a lightseagreen 20b2aa lightskyblue 87cefa lightslategray 778899 " +
                "lightslategrey 778899 lightsteelblue b0c4de lightyellow ffffe0 lime 00ff00 limegreen 32cd32 linen faf0e6 magenta ff00ff maroon 800000 " +
                "mediumaquamarine 66cdaa mediumblue 0000cd mediumorchid ba55d3 mediumpurple 9370db mediumseagreen 3cb371 mediumslateblue 7b68ee mediumspringgreen 00fa9a " +
                "mediumturquoise 48d1cc mediumvioletred c71585 midnightblue 191970 mintcream f5fffa mistyrose ffe4e1 moccasin ffe4b5 navajowhite ffdead navy 000080 " +
                "oldlace fdf5e6 olive 808000 olivedrab 6b8e23 orange ffa500 orangered ff4500 orchid da70d6 palegoldenrod eee8aa palegreen 98fb98 paleturquoise afeeee " +
                "palevioletred db7093 papayawhip ffefd5 peachpuff ffdab9 peru cd853f pink ffc0cb plum dda0dd powderblue b0e0e6 purple 800080 rebeccapurple 663399 " +
                "red ff0000 rosybrown bc8f8f royalblue 4169e1 saddlebrown 8b4513 salmon fa8072 sandybrown f4a460 seagreen 2e8b57 seashell fff5ee sienna a0522d " +
                "silver c0c0c0 skyblue 87ceeb slateblue 6a5acd slategray 708090 slategrey 708090 snow fffafa springgreen 00ff7f steelblue 4682b4 tan d2b48c teal 008080 " +
                "thistle d8bfd8 tomato ff6347 turquoise 40e0d0 violet ee82ee wheat f5deb3 white ffffff whitesmoke f5f5f5 yellow ffff00 yellowgreen 9acd32";
            var result = new Dictionary<string, uint>(StringComparer.Ordinal);
            var parts = table.Split(' ');
            for (var i = 0; i + 1 < parts.Length; i += 2) result[parts[i]] = uint.Parse(parts[i + 1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return result;
        }
    }
}
