using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Marabook.Model;

namespace Marabook.Print
{
    /// <summary>LA FICHE DE RELECTURE EN PDF (2.0.0, 02/12/2026, Rémi) — un PDF écrit pour elle, pas
    /// par le compositeur des livres : une page A4 aux marges égales, un bloc encadré par question,
    /// jamais coupé à son titre (un bloc qui ne tient pas dans le reste de la page part sur la
    /// suivante), et — pour la fiche VIERGE — de vrais champs de formulaire : zones de texte à
    /// remplir, cases à cocher, choix unique, notes à cliquer. La fiche REMPLIE (answers non nul)
    /// est la même mise en page, les réponses imprimées à leur place, sans champ.
    ///
    /// Autonome : polices Helvetica du lecteur PDF (rien n'est incorporé), texte en WinAnsi — les
    /// étoiles « ★ » des avis sont dessinées. Largeurs des glyphes : la métrique Adobe d'Helvetica.</summary>
    public static class SheetPdf
    {
        private const double PageW = 595.28, PageH = 841.89;
        private const double Margin = 51;            // 18 mm, les quatre côtés
        private const double Pad = 10;               // l'intérieur d'un bloc
        private const double Gap = 9;                // entre deux blocs
        private const double Bottom = PageH - Margin - 14; // au-dessus du pied de page

        // ------------------------------------------------------------ métriques d'Helvetica (32…126)

        private static readonly int[] Regular =
        {
            278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278,
            556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584, 556,
            1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778,
            667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556,
            333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556,
            556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584
        };

        private static readonly int[] Bold =
        {
            278, 333, 474, 556, 556, 889, 722, 238, 333, 333, 389, 584, 278, 333, 278, 278,
            556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 333, 333, 584, 584, 584, 611,
            975, 722, 722, 722, 722, 667, 611, 778, 722, 278, 556, 722, 611, 833, 722, 778,
            667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 333, 278, 333, 584, 556,
            333, 556, 611, 556, 611, 556, 333, 611, 611, 278, 278, 556, 278, 889, 611, 611,
            611, 611, 389, 556, 333, 611, 556, 778, 556, 556, 500, 389, 280, 389, 584
        };

        private const char Star = '★';

        private static int GlyphWidth(char c, bool bold)
        {
            var table = bold ? Bold : Regular;
            if (c >= 32 && c <= 126) return table[c - 32];
            switch (c)
            {
                case Star: return 620;
                case ' ': case ' ': case ' ': return 278;
                case '«': case '»': return 556;
                case '—': case '…': case 'Œ': return 1000;
                case '–': case '€': return 556;
                case 'œ': return 944;
                case '’': case '‘': return bold ? 278 : 222;
                case '“': case '”': return bold ? 500 : 333;
                case '·': return 278;
                case '°': return 400;
            }
            // Une lettre accentuée a la chasse de sa lettre nue.
            var bare = c.ToString().Normalize(NormalizationForm.FormD);
            if (bare.Length > 0 && bare[0] >= 32 && bare[0] <= 126) return table[bare[0] - 32];
            return 556;
        }

        internal static double TextWidth(string text, bool bold, double size)
        {
            var total = 0;
            foreach (var c in text ?? "") total += GlyphWidth(c, bold);
            return total * size / 1000.0;
        }

        /// <summary>Le code WinAnsi d'un caractère (ce que le PDF écrit), « ? » s'il n'y est pas.</summary>
        private static char WinAnsi(char c)
        {
            if (c < 0x80 || (c >= 0xA0 && c <= 0xFF)) return c;
            switch (c)
            {
                case '€': return (char)0x80; case '‚': return (char)0x82; case '„': return (char)0x84; case '…': return (char)0x85;
                case 'Š': return (char)0x8A; case '‹': return (char)0x8B; case 'Œ': return (char)0x8C; case 'Ž': return (char)0x8E;
                case '‘': return (char)0x91; case '’': return (char)0x92; case '“': return (char)0x93; case '”': return (char)0x94;
                case '•': return (char)0x95; case '–': return (char)0x96; case '—': return (char)0x97; case '™': return (char)0x99;
                case 'š': return (char)0x9A; case '›': return (char)0x9B; case 'œ': return (char)0x9C; case 'ž': return (char)0x9E;
                case 'Ÿ': return (char)0x9F;
                case ' ': case ' ': return (char)0xA0;
                default: return '?';
            }
        }

        /// <summary>Une chaîne PDF « (…) » en WinAnsi, échappée.</summary>
        private static string Lit(string text)
        {
            var sb = new StringBuilder("(");
            foreach (var raw in text ?? "")
            {
                var c = WinAnsi(raw);
                if (c == '(' || c == ')' || c == '\\') sb.Append('\\');
                if (c == '\r' || c == '\n') { sb.Append(' '); continue; }
                sb.Append(c);
            }
            return sb.Append(')').ToString();
        }

        private static string N(double value)
        {
            return value.ToString("0.##", CultureInfo.InvariantCulture);
        }

        /// <summary>Coupe un texte en lignes qui tiennent dans « width » (les sauts de ligne du texte sont gardés).</summary>
        internal static List<string> Wrap(string text, bool bold, double size, double width)
        {
            var lines = new List<string>();
            foreach (var paragraph in (text ?? "").Replace("\r\n", "\n").Split('\n'))
            {
                var line = "";
                foreach (var word in paragraph.Split(' '))
                {
                    var candidate = line.Length == 0 ? word : line + " " + word;
                    if (line.Length > 0 && TextWidth(candidate, bold, size) > width)
                    {
                        lines.Add(line);
                        line = word;
                    }
                    else line = candidate;
                    // Un mot plus long que la ligne : coupé net, plutôt que de déborder.
                    while (TextWidth(line, bold, size) > width && line.Length > 1)
                    {
                        var cut = line.Length - 1;
                        while (cut > 1 && TextWidth(line.Substring(0, cut), bold, size) > width) cut--;
                        lines.Add(line.Substring(0, cut));
                        line = line.Substring(cut);
                    }
                }
                lines.Add(line);
            }
            return lines;
        }

        // ------------------------------------------------------------ le document en construction

        private sealed class Page
        {
            public readonly StringBuilder Content = new StringBuilder();
            public readonly List<int> Annots = new List<int>();
            public int Number; // son objet
        }

        private sealed class Row
        {
            public double Height;
            public bool KeepWithNext;
            public Action<double, double, double> Draw; // x, haut de la ligne (du haut de la page), largeur
        }

        private sealed class Builder
        {
            public readonly List<string> Objects = new List<string>(); // le corps de l'objet i + 1
            public readonly List<Page> Pages = new List<Page>();
            public readonly List<int> Fields = new List<int>();
            public Page Current;
            public bool Interactive;
            public int Names;
            public int CheckOn, CheckOff, DotOn, DotOff;
            public readonly Dictionary<string, int> ScoreOn = new Dictionary<string, int>();

            public int Reserve() { Objects.Add(null); return Objects.Count; }
            public int Add(string body) { Objects.Add(body); return Objects.Count; }
            public void Set(int number, string body) { Objects[number - 1] = body; }

            public Page NewPage()
            {
                Current = new Page { Number = Reserve() };
                Pages.Add(Current);
                return Current;
            }

            public int Stream(string dictionary, string content)
            {
                return Add("<< " + dictionary + " /Length " + content.Length + " >>\nstream\n" + content + "\nendstream");
            }

            // ---- dessin (y compté depuis le HAUT de la page)

            public void Text(double x, double top, string text, int font, double size, double gray)
            {
                var baseline = PageH - top - size * 0.80;
                var content = Current.Content;
                var cursor = x;
                var segment = new StringBuilder();
                Action flush = delegate
                {
                    if (segment.Length == 0) return;
                    var piece = segment.ToString();
                    content.Append(N(gray)).Append(" g BT /F").Append(font).Append(' ').Append(N(size)).Append(" Tf ").Append(N(cursor)).Append(' ').Append(N(baseline)).Append(" Td ").Append(Lit(piece)).Append(" Tj ET\n");
                    cursor += TextWidth(piece, font == 2, size);
                    segment.Length = 0;
                };
                foreach (var c in text ?? "")
                {
                    if (c != Star) { segment.Append(c); continue; }
                    flush();
                    DrawStar(cursor + size * 0.31, baseline + size * 0.34, size * 0.30, gray);
                    cursor += size * 0.62;
                }
                flush();
            }

            private void DrawStar(double cx, double cy, double radius, double gray)
            {
                var content = Current.Content;
                content.Append(N(gray)).Append(" g ");
                for (var i = 0; i < 10; i++)
                {
                    var angle = Math.PI / 2 + i * Math.PI / 5;
                    var r = i % 2 == 0 ? radius : radius * 0.42;
                    content.Append(N(cx + r * Math.Cos(angle))).Append(' ').Append(N(cy + r * Math.Sin(angle))).Append(i == 0 ? " m " : " l ");
                }
                content.Append("h f\n");
            }

            public void Box(double x, double top, double width, double height, double strokeGray, double lineWidth)
            {
                Current.Content.Append(N(lineWidth)).Append(" w ").Append(N(strokeGray)).Append(" G ")
                    .Append(N(x)).Append(' ').Append(N(PageH - top - height)).Append(' ').Append(N(width)).Append(' ').Append(N(height)).Append(" re S\n");
            }

            public void Fill(double x, double top, double width, double height, double gray)
            {
                Current.Content.Append(N(gray)).Append(" g ")
                    .Append(N(x)).Append(' ').Append(N(PageH - top - height)).Append(' ').Append(N(width)).Append(' ').Append(N(height)).Append(" re f\n");
            }

            public void Circle(double cx, double centerTop, double radius, bool fill, double gray)
            {
                var cy = PageH - centerTop;
                var k = radius * 0.5523;
                var content = Current.Content;
                content.Append(fill ? N(gray) + " g " : "0.8 w " + N(gray) + " G ");
                content.Append(N(cx + radius)).Append(' ').Append(N(cy)).Append(" m ");
                content.Append(N(cx + radius)).Append(' ').Append(N(cy + k)).Append(' ').Append(N(cx + k)).Append(' ').Append(N(cy + radius)).Append(' ').Append(N(cx)).Append(' ').Append(N(cy + radius)).Append(" c ");
                content.Append(N(cx - k)).Append(' ').Append(N(cy + radius)).Append(' ').Append(N(cx - radius)).Append(' ').Append(N(cy + k)).Append(' ').Append(N(cx - radius)).Append(' ').Append(N(cy)).Append(" c ");
                content.Append(N(cx - radius)).Append(' ').Append(N(cy - k)).Append(' ').Append(N(cx - k)).Append(' ').Append(N(cy - radius)).Append(' ').Append(N(cx)).Append(' ').Append(N(cy - radius)).Append(" c ");
                content.Append(N(cx + k)).Append(' ').Append(N(cy - radius)).Append(' ').Append(N(cx + radius)).Append(' ').Append(N(cy - k)).Append(' ').Append(N(cx + radius)).Append(' ').Append(N(cy)).Append(" c ");
                content.Append(fill ? "f\n" : "S\n");
            }

            public void Check(double x, double top, double size)
            {
                var y = PageH - top - size;
                Current.Content.Append("1.4 w 0.15 G ").Append(N(x + size * 0.22)).Append(' ').Append(N(y + size * 0.50)).Append(" m ")
                    .Append(N(x + size * 0.42)).Append(' ').Append(N(y + size * 0.26)).Append(" l ")
                    .Append(N(x + size * 0.80)).Append(' ').Append(N(y + size * 0.78)).Append(" l S\n");
            }

            public string Rect(double x, double top, double width, double height)
            {
                return "[" + N(x) + " " + N(PageH - top - height) + " " + N(x + width) + " " + N(PageH - top) + "]";
            }

            // ---- champs de formulaire

            public string Name(string prefix) { return prefix + (++Names); }

            public void TextField(double x, double top, double width, double height, bool multiline, string tip)
            {
                var field = Add("<< /Type /Annot /Subtype /Widget /FT /Tx /T " + Lit(Name("texte")) + " /TU " + Lit(tip) + " /Rect " + Rect(x + 1, top + 1, width - 2, height - 2)
                    + " /F 4 /P " + Current.Number + " 0 R /DA (/Helv 10 Tf 0 g) /Ff " + (multiline ? 4096 : 0) + " /MK << >> >>");
                Current.Annots.Add(field);
                Fields.Add(field);
            }

            public void CheckBox(double x, double top, double size, string tip)
            {
                if (CheckOn == 0)
                {
                    var s = N(size);
                    CheckOn = Stream("/Type /XObject /Subtype /Form /BBox [0 0 " + s + " " + s + "]",
                        "1.4 w 0.15 G " + N(size * 0.22) + " " + N(size * 0.50) + " m " + N(size * 0.42) + " " + N(size * 0.26) + " l " + N(size * 0.80) + " " + N(size * 0.78) + " l S");
                    CheckOff = Stream("/Type /XObject /Subtype /Form /BBox [0 0 " + s + " " + s + "]", "");
                }
                var field = Add("<< /Type /Annot /Subtype /Widget /FT /Btn /T " + Lit(Name("case")) + " /TU " + Lit(tip) + " /Rect " + Rect(x, top, size, size)
                    + " /F 4 /P " + Current.Number + " 0 R /V /Off /AS /Off /AP << /N << /Oui " + CheckOn + " 0 R /Off " + CheckOff + " 0 R >> >> >>");
                Current.Annots.Add(field);
                Fields.Add(field);
            }

            /// <summary>Un groupe à choix unique : le parent, que ses boutons rejoindront.</summary>
            public int RadioGroup(string tip, List<int> kids)
            {
                var parent = Reserve();
                Fields.Add(parent);
                PendingGroups.Add(new KeyValuePair<int, KeyValuePair<string, List<int>>>(parent, new KeyValuePair<string, List<int>>(tip, kids)));
                return parent;
            }

            public readonly List<KeyValuePair<int, KeyValuePair<string, List<int>>>> PendingGroups = new List<KeyValuePair<int, KeyValuePair<string, List<int>>>>();

            public void CloseGroups()
            {
                foreach (var group in PendingGroups)
                {
                    var kids = new StringBuilder();
                    foreach (var kid in group.Value.Value) kids.Append(kid).Append(" 0 R ");
                    Set(group.Key, "<< /FT /Btn /Ff 32768 /T " + Lit(Name("choix")) + " /TU " + Lit(group.Value.Key) + " /V /Off /Kids [ " + kids + "] >>");
                }
            }

            public void RadioDot(int parent, List<int> kids, double cx, double centerTop, double radius, int index)
            {
                if (DotOn == 0)
                {
                    var d = radius * 2;
                    var k = radius * 0.55 * 0.5523;
                    var r = radius * 0.55;
                    var c = N(radius);
                    DotOn = Stream("/Type /XObject /Subtype /Form /BBox [0 0 " + N(d) + " " + N(d) + "]",
                        "0.15 g " + N(radius + r) + " " + c + " m "
                        + N(radius + r) + " " + N(radius + k) + " " + N(radius + k) + " " + N(radius + r) + " " + c + " " + N(radius + r) + " c "
                        + N(radius - k) + " " + N(radius + r) + " " + N(radius - r) + " " + N(radius + k) + " " + N(radius - r) + " " + c + " c "
                        + N(radius - r) + " " + N(radius - k) + " " + N(radius - k) + " " + N(radius - r) + " " + c + " " + N(radius - r) + " c "
                        + N(radius + k) + " " + N(radius - r) + " " + N(radius + r) + " " + N(radius - k) + " " + N(radius + r) + " " + c + " c f");
                    DotOff = Stream("/Type /XObject /Subtype /Form /BBox [0 0 " + N(d) + " " + N(d) + "]", "");
                }
                var kid = Add("<< /Type /Annot /Subtype /Widget /Parent " + parent + " 0 R /Rect " + Rect(cx - radius, centerTop - radius, radius * 2, radius * 2)
                    + " /F 4 /P " + Current.Number + " 0 R /AS /Off /AP << /N << /o" + index + " " + DotOn + " 0 R /Off " + DotOff + " 0 R >> >> >>");
                Current.Annots.Add(kid);
                kids.Add(kid);
            }

            public void ScoreCell(int parent, List<int> kids, double x, double top, double size, int value)
            {
                var label = value.ToString();
                int on;
                if (!ScoreOn.TryGetValue(label, out on))
                {
                    var tx = (size - TextWidth(label, true, 9)) / 2;
                    on = Stream("/Type /XObject /Subtype /Form /BBox [0 0 " + N(size) + " " + N(size) + "] /Resources << /Font << /F2 4 0 R >> >>",
                        "0.2 g 0 0 " + N(size) + " " + N(size) + " re f BT /F2 9 Tf 1 g " + N(tx) + " " + N(size / 2 - 3.2) + " Td (" + label + ") Tj ET");
                    ScoreOn[label] = on;
                    if (!ScoreOn.ContainsKey("")) ScoreOn[""] = Stream("/Type /XObject /Subtype /Form /BBox [0 0 " + N(size) + " " + N(size) + "]", "");
                }
                var kid = Add("<< /Type /Annot /Subtype /Widget /Parent " + parent + " 0 R /Rect " + Rect(x, top, size, size)
                    + " /F 4 /P " + Current.Number + " 0 R /AS /Off /AP << /N << /n" + value + " " + on + " 0 R /Off " + ScoreOn[""] + " 0 R >> >> >>");
                Current.Annots.Add(kid);
                kids.Add(kid);
            }
        }

        // ------------------------------------------------------------ les lignes d'un bloc

        private const double Body = 9.5, Line = 13;

        private static Row TextRows(Builder b, string text, int font, double size, double gray, double lineHeight, bool keep, out List<Row> rows, double width)
        {
            rows = new List<Row>();
            foreach (var line in Wrap(text, font == 2, size, width))
            {
                var captured = line;
                rows.Add(new Row { Height = lineHeight, KeepWithNext = keep, Draw = delegate(double x, double top, double w) { b.Text(x, top, captured, font, size, gray); } });
            }
            return rows.Count > 0 ? rows[0] : null;
        }

        private static void AddText(Builder b, List<Row> block, string text, int font, double size, double gray, double lineHeight, bool keep, double width)
        {
            if (string.IsNullOrEmpty(text)) return;
            List<Row> rows;
            TextRows(b, text, font, size, gray, lineHeight, keep, out rows, width);
            block.AddRange(rows);
        }

        private static Row Space(double height)
        {
            return new Row { Height = height, Draw = delegate { } };
        }

        private static List<Row> BuildBlock(Builder b, ReviewSheet sheet, ReviewBlock block, ReviewAnswers answers, double width)
        {
            var blank = answers == null;
            var answer = blank ? null : answers.Of(block.Id);
            var rows = new List<Row>();
            var title = block.Title ?? "";

            switch (block.Kind)
            {
                case ReviewBlockKind.Header:
                {
                    AddText(b, rows, title, 2, 10.5, 0, 14, true, width);
                    AddText(b, rows, block.Hint, 3, 8.5, 0.42, 11, true, width);
                    rows.Add(Space(3));
                    const double labelWidth = 128;
                    foreach (var field in block.Fields)
                    {
                        var label = field.Label ?? "";
                        var value = blank ? "" : answers.Field(field.Id);
                        rows.Add(new Row
                        {
                            Height = 21,
                            Draw = delegate(double x, double top, double w)
                            {
                                b.Text(x, top + 5, label, 1, Body, 0.25);
                                if (b.Interactive)
                                {
                                    b.Box(x + labelWidth, top + 1, w - labelWidth, 17, 0.62, 0.6);
                                    b.TextField(x + labelWidth, top + 1, w - labelWidth, 17, false, label);
                                }
                                else b.Text(x + labelWidth, top + 5, string.IsNullOrWhiteSpace(value) ? "—" : value, 2, Body, 0);
                            }
                        });
                    }
                    break;
                }

                case ReviewBlockKind.Score:
                {
                    var scale = ReviewBlock.ClampScale(block.Scale);
                    var cells = scale <= 10;
                    const double cell = 16, cellGap = 4;
                    var suffix = "/ " + scale;
                    var pickerWidth = (cells ? scale * (cell + cellGap) : 46) + TextWidth(suffix, false, Body) + 4;
                    var titleLines = Wrap(title, true, 10.5, width - pickerWidth - 12);
                    var score = answer == null ? 0 : answer.Score;
                    rows.Add(new Row
                    {
                        Height = Math.Max(titleLines.Count * 14, 20),
                        KeepWithNext = true,
                        Draw = delegate(double x, double top, double w)
                        {
                            for (var i = 0; i < titleLines.Count; i++) b.Text(x, top + 2 + i * 14, titleLines[i], 2, 10.5, 0);
                            var px = x + w - pickerWidth;
                            if (cells)
                            {
                                var kids = new List<int>();
                                var parent = b.Interactive ? b.RadioGroup(title, kids) : 0;
                                for (var n = 1; n <= scale; n++)
                                {
                                    var cx = px + (n - 1) * (cell + cellGap);
                                    var label = n.ToString();
                                    if (!b.Interactive && score == n)
                                    {
                                        b.Fill(cx, top + 1, cell, cell, 0.2);
                                        b.Text(cx + (cell - TextWidth(label, true, 9)) / 2, top + 4.6, label, 2, 9, 1);
                                    }
                                    else
                                    {
                                        b.Box(cx, top + 1, cell, cell, 0.62, 0.6);
                                        b.Text(cx + (cell - TextWidth(label, false, 9)) / 2, top + 4.6, label, 1, 9, 0.5);
                                    }
                                    if (b.Interactive) b.ScoreCell(parent, kids, cx, top + 1, cell, n);
                                }
                                b.Text(px + scale * (cell + cellGap) + 2, top + 4.5, suffix, 1, Body, 0.3);
                            }
                            else
                            {
                                if (b.Interactive)
                                {
                                    b.Box(px, top + 1, 42, 17, 0.62, 0.6);
                                    b.TextField(px, top + 1, 42, 17, false, title);
                                }
                                else b.Text(px + 10, top + 4.5, score > 0 ? score.ToString() : "—", 2, Body, 0);
                                b.Text(px + 48, top + 4.5, suffix, 1, Body, 0.3);
                            }
                        }
                    });
                    if (block.Disqualifying) AddText(b, rows, "Critère disqualifiant", 2, 8, 0.35, 11, true, width);
                    AddText(b, rows, block.Hint, 3, 8.5, 0.42, 11, true, width);
                    if (block.WithComment)
                    {
                        rows.Add(Space(3));
                        if (b.Interactive)
                            rows.Add(new Row
                            {
                                Height = 38,
                                Draw = delegate(double x, double top, double w)
                                {
                                    b.Box(x, top, w, 36, 0.62, 0.6);
                                    b.TextField(x, top, w, 36, true, "Commentaire — " + title);
                                }
                            });
                        else if (answer != null && !string.IsNullOrWhiteSpace(answer.Text)) AddText(b, rows, answer.Text.Trim(), 1, Body, 0.1, Line, false, width);
                    }
                    break;
                }

                case ReviewBlockKind.Average:
                {
                    var scale = ReviewBlock.ClampScale(block.Scale);
                    var label = (title.Length == 0 ? "Moyenne" : title) + " :";
                    var value = blank ? "" : ReviewMath.AverageText(sheet, answers, scale);
                    rows.Add(new Row
                    {
                        Height = 21,
                        Draw = delegate(double x, double top, double w)
                        {
                            b.Text(x, top + 4, label, 2, 10.5, 0);
                            var after = x + TextWidth(label, true, 10.5) + 8;
                            if (b.Interactive)
                            {
                                b.Box(after, top + 1, 46, 17, 0.62, 0.6);
                                b.TextField(after, top + 1, 46, 17, false, label);
                                b.Text(after + 52, top + 4.5, "/ " + scale, 1, Body, 0.3);
                            }
                            else b.Text(after, top + 4, value, 2, 10.5, 0);
                        }
                    });
                    if (!blank)
                        foreach (var failed in ReviewMath.Disqualified(sheet, answers))
                            AddText(b, rows, "Critère disqualifiant à la note la plus basse : " + failed.Title + ".", 3, 8.5, 0.2, 11, false, width);
                    break;
                }

                case ReviewBlockKind.Choice:
                case ReviewBlockKind.Flags:
                {
                    var single = block.Kind == ReviewBlockKind.Choice;
                    AddText(b, rows, title, 2, 10.5, 0, 14, true, width);
                    AddText(b, rows, block.Hint, 3, 8.5, 0.42, 11, true, width);
                    rows.Add(Space(2));
                    var kids = new List<int>();
                    var parent = 0;
                    for (var i = 0; i < block.Options.Count; i++)
                    {
                        var index = i;
                        var lines = Wrap(block.Options[i], false, Body, width - 20);
                        var on = answer != null && (single ? answer.Choice == i : answer.Flags.Contains(i));
                        rows.Add(new Row
                        {
                            Height = Math.Max(1, lines.Count) * Line + 3,
                            Draw = delegate(double x, double top, double w)
                            {
                                if (single)
                                {
                                    b.Circle(x + 6, top + 7, 5, false, 0.5);
                                    if (b.Interactive)
                                    {
                                        if (parent == 0) parent = b.RadioGroup(title, kids);
                                        b.RadioDot(parent, kids, x + 6, top + 7, 5, index + 1);
                                    }
                                    else if (on) b.Circle(x + 6, top + 7, 2.8, true, 0.15);
                                }
                                else
                                {
                                    b.Box(x + 1, top + 2, 10, 10, 0.5, 0.8);
                                    if (b.Interactive) b.CheckBox(x + 1, top + 2, 10, block.Options[index]);
                                    else if (on) b.Check(x + 1, top + 2, 10);
                                }
                                for (var l = 0; l < lines.Count; l++) b.Text(x + 20, top + 1.5 + l * Line, lines[l], on && !b.Interactive ? 2 : 1, Body, 0.1);
                            }
                        });
                    }
                    if (!single)
                    {
                        if (b.Interactive)
                        {
                            rows.Add(Space(3));
                            rows.Add(new Row
                            {
                                Height = 40,
                                Draw = delegate(double x, double top, double w)
                                {
                                    b.Box(x, top, w, 38, 0.62, 0.6);
                                    b.TextField(x, top, w, 38, true, "Précisions — " + title);
                                }
                            });
                        }
                        else if (answer != null && !string.IsNullOrWhiteSpace(answer.Text))
                        {
                            rows.Add(Space(3));
                            AddText(b, rows, answer.Text.Trim(), 1, Body, 0.1, Line, false, width);
                        }
                    }
                    break;
                }

                default:
                {
                    AddText(b, rows, title, 2, 10.5, 0, 14, true, width);
                    AddText(b, rows, block.Hint, 3, 8.5, 0.42, 11, true, width);
                    rows.Add(Space(3));
                    if (b.Interactive)
                    {
                        var height = Math.Max(1, Math.Min(block.Lines, 16)) * Line + 10;
                        rows.Add(new Row
                        {
                            Height = height + 2,
                            Draw = delegate(double x, double top, double w)
                            {
                                b.Box(x, top, w, height, 0.62, 0.6);
                                b.TextField(x, top, w, height, block.Lines > 1, title);
                            }
                        });
                    }
                    else AddText(b, rows, answer == null || string.IsNullOrWhiteSpace(answer.Text) ? "—" : answer.Text.Trim(), 1, Body, 0.1, Line, false, width);
                    break;
                }
            }
            return rows;
        }

        // ------------------------------------------------------------ la mise en page

        /// <summary>Le PDF de la fiche. answers null = la fiche VIERGE, à remplir à l'écran ou à la
        /// main ; sinon la fiche remplie par « reader ». « about » nomme le manuscrit.</summary>
        public static byte[] Build(ReviewSheet sheet, ReviewAnswers answers, string reader, string about)
        {
            var b = new Builder { Interactive = answers == null };
            var catalog = b.Reserve();   // 1
            var pages = b.Reserve();     // 2
            var helvetica = b.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");          // 3
            var bold = b.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>");           // 4
            var oblique = b.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Oblique /Encoding /WinAnsiEncoding >>");     // 5

            var name = string.IsNullOrWhiteSpace(sheet.Name) ? "Fiche de relecture" : sheet.Name.Trim();
            b.NewPage();
            var y = Margin;
            var width = PageW - 2 * Margin;
            foreach (var line in Wrap(name, true, 16, width))
            {
                b.Text(Margin, y, line, 2, 16, 0);
                y += 20;
            }
            var under = new List<string>();
            if (!string.IsNullOrWhiteSpace(about)) under.Add(about.Trim());
            if (answers != null) under.Add("relecture de " + (string.IsNullOrWhiteSpace(reader) ? "un relecteur sans nom" : reader.Trim()));
            else if (!string.IsNullOrWhiteSpace(sheet.Description)) under.Add(sheet.Description.Trim());
            if (under.Count > 0)
                foreach (var line in Wrap(string.Join(" — ", under.ToArray()), false, 9.5, width))
                {
                    b.Text(Margin, y, line, 3, 9.5, 0.4);
                    y += 12.5;
                }
            y += 4;
            b.Fill(Margin, y, width, 0.8, 0.75);
            y += 12;

            var inner = width - 2 * Pad;
            foreach (var block in sheet.Blocks)
            {
                var rows = BuildBlock(b, sheet, block, answers, inner);
                if (rows.Count == 0) continue;
                var total = 2 * Pad;
                foreach (var row in rows) total += row.Height;
                var fresh = Bottom - Margin;
                // Le bloc entier d'abord ; s'il ne tient pas dans ce qui reste de la page, la suivante.
                if (y + total > Bottom && y > Margin + 1)
                {
                    if (total <= fresh || y + 2 * Pad + HeadHeight(rows) > Bottom)
                    {
                        b.NewPage();
                        y = Margin;
                    }
                }
                // Posé ligne à ligne : un bloc plus haut qu'une page (une longue réponse) continue sur
                // la suivante, son titre toujours avec ce qui le suit.
                var segmentTop = y;
                y += Pad;
                for (var i = 0; i < rows.Count; i++)
                {
                    var need = rows[i].Height;
                    for (var k = i; k < rows.Count - 1 && rows[k].KeepWithNext; k++) need += rows[k + 1].Height;
                    if (y + need + Pad > Bottom && y > segmentTop + Pad + 0.5)
                    {
                        b.Box(Margin, segmentTop, width, y + Pad - segmentTop, 0.78, 0.6);
                        b.NewPage();
                        y = Margin;
                        segmentTop = y;
                        y += Pad;
                    }
                    rows[i].Draw(Margin + Pad, y, inner);
                    y += rows[i].Height;
                }
                y += Pad;
                b.Box(Margin, segmentTop, width, y - segmentTop, 0.78, 0.6);
                y += Gap;
            }
            b.CloseGroups();

            // Le pied : le nom de la fiche, la page.
            for (var i = 0; i < b.Pages.Count; i++)
            {
                b.Current = b.Pages[i];
                var foot = name + "  ·  page " + (i + 1) + " sur " + b.Pages.Count;
                b.Text((PageW - TextWidth(foot, false, 8)) / 2, PageH - Margin + 2, foot, 1, 8, 0.5);
            }

            // Les pages, le formulaire, le catalogue.
            var kidsList = new StringBuilder();
            foreach (var page in b.Pages)
            {
                var content = b.Stream("", page.Content.ToString());
                var annots = new StringBuilder();
                foreach (var annot in page.Annots) annots.Append(annot).Append(" 0 R ");
                b.Set(page.Number, "<< /Type /Page /Parent " + pages + " 0 R /MediaBox [0 0 " + N(PageW) + " " + N(PageH) + "] /Resources << /Font << /F1 " + helvetica + " 0 R /F2 " + bold + " 0 R /F3 " + oblique + " 0 R >> >> /Contents " + content + " 0 R"
                    + (page.Annots.Count > 0 ? " /Annots [ " + annots + "]" : "") + " >>");
                kidsList.Append(page.Number).Append(" 0 R ");
            }
            b.Set(pages, "<< /Type /Pages /Kids [ " + kidsList + "] /Count " + b.Pages.Count + " >>");
            var form = "";
            if (b.Fields.Count > 0)
            {
                var fields = new StringBuilder();
                foreach (var field in b.Fields) fields.Append(field).Append(" 0 R ");
                form = " /AcroForm << /Fields [ " + fields + "] /NeedAppearances true /DA (/Helv 10 Tf 0 g) /DR << /Font << /Helv " + helvetica + " 0 R >> >> >>";
            }
            b.Set(catalog, "<< /Type /Catalog /Pages " + pages + " 0 R /Lang (fr-FR)" + form + " >>");
            var info = b.Add("<< /Title " + Lit(name) + " /Creator (Marabook) /Producer (Marabook " + AppInfo.Version + ") >>");

            // L'écriture : chaque caractère est déjà un octet (WinAnsi).
            using (var stream = new MemoryStream())
            {
                Action<string> write = delegate(string text)
                {
                    var bytes = new byte[text.Length];
                    for (var i = 0; i < text.Length; i++) bytes[i] = text[i] <= 0xFF ? (byte)text[i] : (byte)'?';
                    stream.Write(bytes, 0, bytes.Length);
                };
                write("%PDF-1.6\n%âãÏÓ\n");
                var offsets = new long[b.Objects.Count];
                for (var i = 0; i < b.Objects.Count; i++)
                {
                    offsets[i] = stream.Position;
                    write((i + 1) + " 0 obj\n" + (b.Objects[i] ?? "null") + "\nendobj\n");
                }
                var xref = stream.Position;
                write("xref\n0 " + (b.Objects.Count + 1) + "\n0000000000 65535 f \n");
                foreach (var offset in offsets) write(offset.ToString("0000000000", CultureInfo.InvariantCulture) + " 00000 n \n");
                write("trailer\n<< /Size " + (b.Objects.Count + 1) + " /Root " + catalog + " 0 R /Info " + info + " 0 R >>\nstartxref\n" + xref + "\n%%EOF\n");
                return stream.ToArray();
            }
        }

        /// <summary>La hauteur du titre d'un bloc et de ce qu'il ne quitte pas.</summary>
        private static double HeadHeight(List<Row> rows)
        {
            var height = 0.0;
            for (var i = 0; i < rows.Count; i++)
            {
                height += rows[i].Height;
                if (!rows[i].KeepWithNext) break;
            }
            return height;
        }

        public static void Write(string path, ReviewSheet sheet, ReviewAnswers answers, string reader, string about)
        {
            File.WriteAllBytes(path, Build(sheet, answers, reader, about));
        }
    }
}
