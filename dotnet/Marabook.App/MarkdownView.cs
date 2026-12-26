using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Marabook.Model;

namespace Marabook.App
{
    // ================================================================ dialecte
    // Le dialecte Markdown de la maison (batch 31) — le MÊME que l'app
    // Markdown We Go de Stargazer, porté du HTML vers un modèle de blocs pur
    // (testable console), plus les [[liens wiki]] propres à Marabook :
    //   blocs : titres # à ######, filets --- *** ___, citations >, listes
    //   imbriquées - * + / 1. 2., cases à cocher - [ ] / - [x], blocs de
    //   code ```, tableaux | a | b | avec alignements :---:, paragraphes ;
    //   en ligne : `code`, ~~barré~~, **gras**, __gras__, *italique*,
    //   _italique_, <u>souligné</u>, ![alt](url), [texte](url), [[fiche]].

    /// <summary>Le rendu Avalonia du dialecte : une pile de blocs (TextBlock à
    /// inlines, cadres, grilles) aux couleurs papier du thème. Liens [[wiki]]
    /// et cases à cocher sont interactifs (navigation de fiche, bascule dans
    /// la source).</summary>
    public static class MarkdownRender
    {
        private static readonly FontFamily Body = new FontFamily("Georgia");
        private static readonly FontFamily Mono = new FontFamily("Consolas, DejaVu Sans Mono, Menlo, monospace");

        /// <summary>wikiClicked : clic sur un [[lien]] (cible). taskToggled :
        /// clic sur une case (index de tâche) — au consommateur de basculer
        /// le caractère dans la source et de re-rendre.</summary>
        public static Control Build(string source,
            Action<string> wikiClicked, Action<int> taskToggled)
        {
            return Build(source, wikiClicked, taskToggled, null);
        }

        /// <summary>images : l'image du magasin pour un ID (1.0.5-b) — les
        /// « ![nom](image:ID) » du corps d'une fiche se rendent en vraies
        /// images ; null (ou image inconnue) = la référence « 🖼 nom ».</summary>
        public static Control Build(string source,
            Action<string> wikiClicked, Action<int> taskToggled, Func<string, Avalonia.Media.Imaging.Bitmap> images)
        {
            return Build(source, wikiClicked, taskToggled, images, null);
        }

        /// <summary>sections : le bloc d'une section personnalisée d'une fiche
        /// (agrégat, 23/12) ; null = les marques de section ne rendent rien
        /// (les rendus qui n'en portent pas : notes de version, carnet).</summary>
        public static Control Build(string source,
            Action<string> wikiClicked, Action<int> taskToggled, Func<string, Avalonia.Media.Imaging.Bitmap> images, Func<SheetSection, Control> sections)
        {
            var stack = new StackPanel();
            foreach (var block in MarkdownDialect.Parse(source))
            {
                if (block.Kind == MdBlockKind.Section)
                {
                    var section = sections == null ? null : sections(block.Section);
                    if (section != null) stack.Children.Add(section);
                    continue;
                }
                stack.Children.Add(BuildBlock(block, wikiClicked, taskToggled, images));
            }
            return stack;
        }

        private static TextBlock Paragraph()
        {
            return new TextBlock
            {
                FontFamily = Body,
                FontSize = 14.5,
                Foreground = Chrome.Ink,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Left
            };
        }

        private static Control BuildBlock(MdBlock block,
            Action<string> wikiClicked, Action<int> taskToggled, Func<string, Avalonia.Media.Imaging.Bitmap> images)
        {
            switch (block.Kind)
            {
                case MdBlockKind.Heading:
                {
                    var sizes = new[] { 24.0, 20, 17.5, 15.5, 14, 13 };
                    var paragraph = Paragraph();
                    paragraph.FontFamily = FontFamily.Default;
                    paragraph.FontSize = sizes[block.HeadingLevel - 1];
                    paragraph.FontWeight = FontWeight.Bold;
                    paragraph.Margin = new Thickness(0, block.HeadingLevel == 1 ? 6 : 10, 0, 4);
                    FillInlines(paragraph, block.Inlines, wikiClicked, images);
                    if (block.HeadingLevel == 1)
                        return new Border
                        {
                            BorderBrush = Chrome.Border,
                            BorderThickness = new Thickness(0, 0, 0, 1),
                            Padding = new Thickness(0, 0, 0, 4),
                            Child = paragraph
                        };
                    return paragraph;
                }
                case MdBlockKind.Rule:
                    return new Border
                    {
                        Height = 1,
                        Background = Chrome.Border,
                        Margin = new Thickness(0, 6, 0, 6)
                    };
                case MdBlockKind.Quote:
                {
                    var lines = new StackPanel();
                    foreach (var line in block.QuoteLines)
                    {
                        var paragraph = Paragraph();
                        paragraph.Foreground = Chrome.SoftText;
                        paragraph.Margin = new Thickness(0, 2, 0, 2);
                        FillInlines(paragraph, line, wikiClicked, images);
                        lines.Children.Add(paragraph);
                    }
                    return new Border
                    {
                        BorderBrush = Chrome.Accent,
                        BorderThickness = new Thickness(3, 0, 0, 0),
                        Padding = new Thickness(12, 2, 0, 2),
                        Margin = new Thickness(0, 4, 0, 8),
                        Child = lines
                    };
                }
                case MdBlockKind.Code:
                {
                    var paragraph = Paragraph();
                    paragraph.FontFamily = Mono;
                    paragraph.FontSize = 12.5;
                    paragraph.Text = block.CodeText;
                    return new Border
                    {
                        Background = Chrome.BarBgLight,
                        BorderBrush = Chrome.Border,
                        BorderThickness = new Thickness(1),
                        Padding = new Thickness(10, 8, 10, 8),
                        Margin = new Thickness(0, 4, 0, 8),
                        Child = paragraph
                    };
                }
                case MdBlockKind.ListItem:
                {
                    var paragraph = Paragraph();
                    paragraph.Margin = new Thickness(18 + block.Indent * 18, 1, 0, 1);
                    if (block.IsTask)
                    {
                        var box = new CheckBox
                        {
                            IsChecked = block.TaskChecked,
                            VerticalAlignment = VerticalAlignment.Center,
                            Margin = new Thickness(0, 0, 6, -2)
                        };
                        var index = block.TaskIndex;
                        box.Click += delegate
                        {
                            if (taskToggled != null) taskToggled(index);
                        };
                        paragraph.Inlines.Add(new InlineUIContainer(box));
                    }
                    else
                        paragraph.Inlines.Add(new Run(block.Ordered
                            ? block.Number + ". " : "•  ")
                        { FontWeight = FontWeight.SemiBold });
                    FillInlines(paragraph, block.Inlines, wikiClicked, images);
                    return paragraph;
                }
                case MdBlockKind.Table:
                {
                    var grid = new Grid { Margin = new Thickness(0, 6, 0, 10) };
                    var columns = block.TableHeader.Count;
                    for (var c = 0; c < columns; c++)
                        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
                    var rowIndex = 0;
                    grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                    for (var c = 0; c < columns; c++)
                        AddCell(grid, rowIndex, c, block.TableHeader[c], block.TableAligns[c], true, wikiClicked, images);
                    foreach (var row in block.TableRows)
                    {
                        rowIndex++;
                        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                        for (var c = 0; c < row.Count && c < columns; c++)
                            AddCell(grid, rowIndex, c, row[c], block.TableAligns[c], false, wikiClicked, images);
                    }
                    return new Border
                    {
                        BorderBrush = Chrome.Border,
                        BorderThickness = new Thickness(1, 1, 0, 0),
                        HorizontalAlignment = HorizontalAlignment.Left,
                        Child = grid
                    };
                }
                default:
                {
                    var paragraph = Paragraph();
                    paragraph.Margin = new Thickness(0, 4, 0, 8);
                    FillInlines(paragraph, block.Inlines, wikiClicked, images);
                    return paragraph;
                }
            }
        }

        private static void AddCell(Grid grid, int row, int column, List<MdInline> inlines, int align,
            bool header, Action<string> wikiClicked, Func<string, Avalonia.Media.Imaging.Bitmap> images)
        {
            var paragraph = Paragraph();
            paragraph.TextAlignment = align == 1 ? TextAlignment.Center
                : align == 2 ? TextAlignment.Right : TextAlignment.Left;
            if (header) paragraph.FontWeight = FontWeight.SemiBold;
            FillInlines(paragraph, inlines, wikiClicked, images);
            var cell = new Border
            {
                Background = header ? Chrome.BarBgLight : null,
                BorderBrush = Chrome.Border,
                BorderThickness = new Thickness(0, 0, 1, 1),
                Padding = new Thickness(8, 4, 8, 4),
                Child = paragraph
            };
            Grid.SetRow(cell, row);
            Grid.SetColumn(cell, column);
            grid.Children.Add(cell);
        }

        /// <summary>Un lien cliquable : Avalonia n'a pas d'Hyperlink — un
        /// TextBlock accent dans un conteneur en ligne.</summary>
        /// <summary>Un lien EN LIGNE (29/09, comme SheetWiki.Anchor) : le Run
        /// lui-même, accent et souligné — même police, même ligne de base que
        /// le texte, plus aucun décalage — et le paragraphe retrouve le lien
        /// sous la souris par son TextLayout (HitTestPoint) : clic = action,
        /// main au survol, infobulle du lien. (Un InlineUIContainer, même
        /// centré, flottait d'un ou deux pixels dans le Texte libre.)</summary>
        private sealed class LinkSpan { public int Start, Length; public string Tooltip; public Action Click; public string WikiTitle; }

        private static Run Link(TextBlock owner, Run run, string tooltip, Action click, string wikiTitle = null)
        {
            var spans = owner.Tag as List<LinkSpan>;
            if (spans == null)
            {
                spans = new List<LinkSpan>();
                owner.Tag = spans;
                owner.Background = Brushes.Transparent;
                owner.PointerMoved += delegate(object sender, PointerEventArgs e)
                {
                    var over = SpanAt(owner, e.GetPosition(owner));
                    owner.Cursor = over != null ? new Cursor(StandardCursorType.Hand) : new Cursor(StandardCursorType.Arrow);
                    ToolTip.SetTip(owner, over != null ? over.Tooltip : null);
                    SheetPreview.Hover(owner, over != null ? over.WikiTitle : null, over == null ? null : SheetPreview.RangeRect(owner, over.Start, over.Length)); // l'aperçu de la fiche visée (1/11), ancré sous le lien
                };
                owner.PointerExited += delegate { SheetPreview.Leave(owner); };
                owner.PointerPressed += delegate(object sender, PointerPressedEventArgs e)
                {
                    if (!e.GetCurrentPoint(owner).Properties.IsLeftButtonPressed) return;
                    var span = SpanAt(owner, e.GetPosition(owner));
                    if (span == null) return;
                    e.Handled = true;
                    span.Click();
                };
            }
            spans.Add(new LinkSpan { Start = TextLengthOf(owner), Length = (run.Text ?? "").Length, Tooltip = tooltip, Click = click, WikiTitle = wikiTitle });
            run.Foreground = TimeLinks.IsTimeLink(wikiTitle) ? Chrome.Time : Chrome.Accent; // un lien de date a sa teinte (1.2.0)
            run.TextDecorations = TextDecorations.Underline;
            return run;
        }

        private static int TextLengthOf(TextBlock owner)
        {
            var length = 0;
            foreach (var inline in owner.Inlines)
            {
                var run = inline as Run;
                if (run != null) length += (run.Text ?? "").Length;
                else if (inline is LineBreak) length += 1;
            }
            return length;
        }

        /// <summary>Un lien sous ce point du paragraphe ? (sonde)</summary>
        public static bool HasLinkAt(TextBlock owner, Point point)
        {
            return SpanAt(owner, point) != null;
        }

        private static LinkSpan SpanAt(TextBlock owner, Point point)
        {
            var spans = owner.Tag as List<LinkSpan>;
            if (spans == null) return null;
            var position = TextHit.PositionAt(owner, point);
            if (position < 0) return null;
            foreach (var span in spans)
                if (position >= span.Start && position < span.Start + span.Length) return span;
            return null;
        }

        /// <summary>L'image d'un corps Markdown (1.0.5-b) : jamais plus large
        /// que son paragraphe ni plus grande que ses pixels, l'alt en infobulle.
        /// L'optimisation (vignette, cache dédié) viendra plus tard.</summary>
        private static Control StoredImage(TextBlock owner, Avalonia.Media.Imaging.Bitmap bitmap, string alt)
        {
            var image = new Image
            {
                Source = bitmap,
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly,
                MaxHeight = 480,
                Margin = new Thickness(0, 4, 0, 4)
            };
            if (!string.IsNullOrEmpty(alt)) ToolTip.SetTip(image, alt);
            Action fit = delegate
            {
                var width = owner.Bounds.Width - owner.Padding.Left - owner.Padding.Right;
                if (width > 24) image.MaxWidth = width;
            };
            Ui.OnSizeChanged(owner, fit);
            fit();
            return image;
        }

        private static void FillInlines(TextBlock owner,
            List<MdInline> inlines, Action<string> wikiClicked, Func<string, Avalonia.Media.Imaging.Bitmap> images)
        {
            var into = owner.Inlines;
            foreach (var inline in inlines)
            {
                if (inline.Text == "\n") { into.Add(new LineBreak()); continue; }

                var run = new Run(inline.Text);
                if (inline.Bold) run.FontWeight = FontWeight.Bold;
                if (inline.Italic) run.FontStyle = FontStyle.Italic;
                if (inline.Strike)
                {
                    run.TextDecorations = TextDecorations.Strikethrough;
                    run.Foreground = Chrome.SoftText;
                }
                if (inline.Underline)
                    run.TextDecorations = TextDecorations.Underline;
                if (inline.Code)
                {
                    run.FontFamily = Mono;
                    run.FontSize = 12.5;
                    run.Background = Chrome.BarBgLight;
                }

                if (inline.WikiTarget != null)
                {
                    var target = inline.WikiTarget;
                    // Sans infobulle (07/10) : le lien se lit, le clic l'ouvre.
                    into.Add(Link(owner, run, null, delegate
                    {
                        if (wikiClicked != null) wikiClicked(target);
                    }, target));
                }
                else if (inline.LinkUrl != null)
                {
                    var url = inline.LinkUrl;
                    into.Add(Link(owner, run, url, delegate
                    {
                        // Seuls les liens web s'ouvrent (jamais d'exécution
                        // de fichier local depuis un clic de fiche).
                        if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                            || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                            try { AppPlatform.OpenWithShell(url); }
                            catch { }
                    }));
                }
                else if (inline.ImageUrl != null)
                {
                    // Une image du magasin du projet (1.0.5-b) : la vraie
                    // image, réduite à la largeur du paragraphe, l'alt en
                    // infobulle. Les autres adresses (web, chemins) restent
                    // une référence affichée — l'alt en italique doux.
                    // images reçoit l'ID du magasin, sinon l'adresse telle quelle (1/11 : les patch notes résolvent une URL vers une image embarquée).
                    var storedId = MarkdownDialect.StoredImageId(inline.ImageUrl);
                    var bitmap = images != null ? images(storedId ?? inline.ImageUrl) : null;
                    if (bitmap != null)
                    {
                        into.Add(new InlineUIContainer(StoredImage(owner, bitmap, inline.Text)));
                        continue;
                    }
                    run.Text = "🖼 " + ((inline.Text ?? "").Length > 0 ? inline.Text : inline.ImageUrl);
                    run.FontStyle = FontStyle.Italic;
                    run.Foreground = Chrome.SoftText;
                    into.Add(run);
                }
                else into.Add(run);
            }
        }
    }
}
