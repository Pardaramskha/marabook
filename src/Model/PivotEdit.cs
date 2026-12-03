using System;
using System.Collections.Generic;
using System.Text;

namespace Marabook.Model
{
    /// <summary>Editing operations on the pivot model, addressed by flat
    /// offsets: each text character counts 1, and each element run (footnote
    /// marker, image, rule, line break) counts 1. This is the model half of
    /// the home-grown editing engine — the composed view drives it.</summary>
    /// <summary>La nature de ce qu'un cran d'annulation change (30/11).</summary>
    public enum DocumentChangeKind { None, Text, Format, ParagraphFormat, Annotation, Image, Footnote }

    public sealed class DocumentChange
    {
        public DocumentChangeKind Kind = DocumentChangeKind.None;
        public int FirstParagraph = -1;
        /// <summary>Le premier caractère qui diffère dans ce paragraphe.</summary>
        public int FirstOffset;
    }

    public static class PivotEdit
    {
        public static bool IsElement(TextRun run)
        {
            return run.FootnoteId != null || run.ImageId != null || run.IsRule || run.IsLineBreak;
        }

        public static int FlatLength(TextParagraph paragraph)
        {
            var length = 0;
            foreach (var run in paragraph.Runs)
                length += IsElement(run) ? 1 : run.Text.Length;
            return length;
        }

        /// <summary>Plain text with U+FFFC standing for element runs.</summary>
        public static string FlatText(TextParagraph paragraph)
        {
            var sb = new StringBuilder();
            foreach (var run in paragraph.Runs)
                if (IsElement(run)) sb.Append('￼');
                else sb.Append(run.Text);
            return sb.ToString();
        }

        /// <summary>Locates a flat offset: the run containing it and the offset
        /// inside that run. offset == FlatLength → (Runs.Count, 0).</summary>
        public static void Locate(TextParagraph paragraph, int offset,
            out int runIndex, out int inner)
        {
            var cursor = 0;
            for (var i = 0; i < paragraph.Runs.Count; i++)
            {
                var length = IsElement(paragraph.Runs[i]) ? 1 : paragraph.Runs[i].Text.Length;
                if (offset < cursor + length)
                {
                    runIndex = i;
                    inner = offset - cursor;
                    return;
                }
                cursor += length;
            }
            runIndex = paragraph.Runs.Count;
            inner = 0;
        }

        /// <summary>Les bornes du mot (lettres/chiffres) que touche l'offset :
        /// le caractère à l'offset, sinon celui d'avant (un caret en fin de
        /// mot appartient au mot). Faux hors de tout mot. La seule définition
        /// du « mot » de la souris (double-clic, auto-sélecteur).</summary>
        public static bool WordBounds(string text, int offset, out int start, out int end)
        {
            start = offset;
            end = offset;
            if (string.IsNullOrEmpty(text)) return false;
            var i = Math.Min(Math.Max(offset, 0), text.Length - 1);
            if (!char.IsLetterOrDigit(text[i]) && i > 0) i--;
            if (!char.IsLetterOrDigit(text[i])) return false;
            start = i;
            end = i;
            while (start > 0 && char.IsLetterOrDigit(text[start - 1])) start--;
            while (end < text.Length && char.IsLetterOrDigit(text[end])) end++;
            return true;
        }

        /// <summary>L'auto-sélecteur de mot (0.50.0), la règle pure du
        /// cliquer-glisser façon Word. L'ancre est le point EXACT du clic
        /// (paragraphe anchorParagraph), le caret la position brute sous la
        /// souris. Tant que le caret reste dans le mot de départ, la sélection
        /// se fait au caractère ; dès qu'il en sort, l'ancre saute au bord
        /// opposé de son mot et le caret au bord lointain du mot qu'il touche.
        /// wholeWords (glisser après un double-clic) : des mots entiers même
        /// à l'intérieur du mot de départ. Rend l'ancre et le caret effectifs
        /// (offsets, dans leurs paragraphes respectifs).</summary>
        public static void SnapWordSelection(string anchorText, int anchorParagraph, int anchor,
            string caretText, int caretParagraph, int caret, bool wholeWords,
            out int anchorOut, out int caretOut)
        {
            anchorOut = anchor;
            caretOut = caret;
            var forward = caretParagraph > anchorParagraph
                || (caretParagraph == anchorParagraph && caret > anchor);
            var backward = caretParagraph < anchorParagraph
                || (caretParagraph == anchorParagraph && caret < anchor);
            int wordStart, wordEnd;
            if (!forward && !backward)
            {
                if (wholeWords && WordBounds(anchorText, anchor, out wordStart, out wordEnd))
                { anchorOut = wordStart; caretOut = wordEnd; }
                return;
            }
            // Le mot de départ est celui du CARACTÈRE qu'on quitte : devant
            // l'ancre en avançant, derrière en reculant ; le mot d'arrivée,
            // celui du caractère que le caret vient de couvrir. Un signe de
            // ponctuation n'est pas un mot : partir de la virgule de
            // « Idiot, » sélectionne la virgule seule, jamais « Idiot, »
            // entier (29/10, Rémi) — sans mot de départ, l'ancre reste où
            // elle est et le caret s'aligne quand même sur le mot qu'il
            // touche. Mots entiers (double-clic puis glisser) : le mot sous
            // l'ancre, comme avant.
            var hasStartWord = wholeWords
                ? WordBounds(anchorText, anchor, out wordStart, out wordEnd)
                : WordAtChar(anchorText, forward ? anchor : anchor - 1, out wordStart, out wordEnd);
            if (hasStartWord)
            {
                var insideStartWord = caretParagraph == anchorParagraph && caret >= wordStart && caret <= wordEnd;
                if (insideStartWord && !wholeWords) return;
                anchorOut = forward ? wordStart : wordEnd;
            }
            int caretWordStart, caretWordEnd;
            if (WordAtChar(caretText, forward ? caret - 1 : caret, out caretWordStart, out caretWordEnd))
                caretOut = forward ? caretWordEnd : caretWordStart;
        }

        /// <summary>Le mot qui contient le caractère d'index donné — sans
        /// chercher à côté : un blanc ou un signe n'est dans aucun mot.</summary>
        private static bool WordAtChar(string text, int index, out int start, out int end)
        {
            start = end = Math.Max(0, index);
            if (string.IsNullOrEmpty(text) || index < 0 || index >= text.Length || !char.IsLetterOrDigit(text[index])) return false;
            start = index;
            end = index + 1;
            while (start > 0 && char.IsLetterOrDigit(text[start - 1])) start--;
            while (end < text.Length && char.IsLetterOrDigit(text[end])) end++;
            return true;
        }

        /// <summary>Copies every FORMAT field of a run (not its content).
        /// RÈGLE : tout nouveau champ de format de TextRun doit être ajouté
        /// ici ET dans TextRun.HasSameFormat — sinon il meurt au premier
        /// split de run (SliceRun, Split, ApplyFormat passent tous par là).</summary>
        /// <summary>Copie intégrale d'un run (format, texte, élément).</summary>
        public static TextRun CloneRun(TextRun run)
        {
            var r = CloneFormat(run);
            r.Text = run.Text;
            r.FootnoteId = run.FootnoteId;
            r.ImageId = run.ImageId;
            r.Image = run.Image == null ? null : run.Image.Clone(); // placement (0.50.0)
            r.IsRule = run.IsRule;
            r.IsLineBreak = run.IsLineBreak;
            return r;
        }

        /// <summary>Le paragraphe SANS ses runs (style, alignement, liste,
        /// sauts…) — la coquille qu'une redistribution remplit.</summary>
        public static TextParagraph CloneParagraphShell(TextParagraph paragraph)
        {
            return new TextParagraph
            {
                StyleId = paragraph.StyleId,
                AlignOverride = paragraph.AlignOverride,
                ListKind = paragraph.ListKind,
                ListLevel = paragraph.ListLevel,
                Indent = paragraph.Indent,
                FirstIndent = paragraph.FirstIndent,
                PageBreakBefore = paragraph.PageBreakBefore,
                AllowWidows = paragraph.AllowWidows,
                StartOnRecto = paragraph.StartOnRecto,
                Decor = paragraph.Decor
            };
        }

        /// <summary>Deux paragraphes ont-ils la même coquille (tout sauf leurs runs) ?</summary>
        public static bool SameShell(TextParagraph a, TextParagraph b)
        {
            return a.StyleId == b.StyleId && a.AlignOverride == b.AlignOverride && a.ListKind == b.ListKind && a.ListLevel == b.ListLevel
                && a.Indent == b.Indent && a.FirstIndent == b.FirstIndent && a.PageBreakBefore == b.PageBreakBefore && a.AllowWidows == b.AllowWidows
                && a.StartOnRecto == b.StartOnRecto && ReferenceEquals(a.Decor, b.Decor);
        }

        public static TextRun CloneFormat(TextRun source)
        {
            return new TextRun
            {
                Bold = source.Bold,
                Weight = source.Weight,
                Italic = source.Italic,
                Underline = source.Underline,
                Strike = source.Strike,
                SmallCaps = source.SmallCaps,
                Tracking = source.Tracking,
                FontFamily = source.FontFamily,
                FontSize = source.FontSize,
                Color = source.Color,
                Highlight = source.Highlight,
                AnnotationId = source.AnnotationId,
                NoProof = source.NoProof
            };
        }

        /// <summary>Inserts text, inheriting the format of the character before
        /// the caret (word-processor rule), or of the following text when at
        /// the very start.</summary>
        public static void InsertText(TextParagraph paragraph, int offset, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            int runIndex, inner;
            Locate(paragraph, offset, out runIndex, out inner);

            // Inside a text run: straight splice.
            if (runIndex < paragraph.Runs.Count && !IsElement(paragraph.Runs[runIndex]) && inner > 0)
            {
                var run = paragraph.Runs[runIndex];
                run.Text = run.Text.Substring(0, inner) + text + run.Text.Substring(inner);
                return;
            }
            // At a boundary: extend the previous text run when there is one.
            var previous = runIndex - 1;
            if (inner == 0 && previous >= 0 && !IsElement(paragraph.Runs[previous]))
            {
                paragraph.Runs[previous].Text += text;
                return;
            }
            // Element boundary or empty paragraph: new run copying the nearest
            // text format.
            TextRun format = null;
            for (var i = Math.Min(runIndex, paragraph.Runs.Count - 1); i >= 0 && format == null; i--)
                if (i < paragraph.Runs.Count && !IsElement(paragraph.Runs[i])) format = paragraph.Runs[i];
            for (var i = runIndex; i < paragraph.Runs.Count && format == null; i++)
                if (!IsElement(paragraph.Runs[i])) format = paragraph.Runs[i];
            var fresh = format != null ? CloneFormat(format) : new TextRun();
            fresh.Text = text;
            paragraph.Runs.Insert(Math.Min(runIndex, paragraph.Runs.Count), fresh);
        }

        /// <summary>Insère du texte qui porte SON format (0.50.0 : le format
        /// d'insertion choisi sans sélection — police, taille, gras…), quitte
        /// à couper en deux le run où tombe le caret. format null = la règle
        /// ordinaire (hériter du voisin).</summary>
        public static void InsertText(TextParagraph paragraph, int offset, string text, TextRun format)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (format == null) { InsertText(paragraph, offset, text); return; }
            SplitAt(paragraph, offset);
            int runIndex, inner;
            Locate(paragraph, offset, out runIndex, out inner);
            var fresh = CloneFormat(format);
            fresh.Text = text;
            paragraph.Runs.Insert(Math.Min(runIndex, paragraph.Runs.Count), fresh);
            MergeAdjacent(paragraph);
        }

        /// <summary>Inserts an element run (image, rule, break, marker) at the
        /// offset, splitting a text run if needed.</summary>
        public static void InsertElement(TextParagraph paragraph, int offset, TextRun element)
        {
            int runIndex, inner;
            Locate(paragraph, offset, out runIndex, out inner);
            if (runIndex < paragraph.Runs.Count && !IsElement(paragraph.Runs[runIndex]) && inner > 0)
            {
                var run = paragraph.Runs[runIndex];
                var tail = CloneFormat(run);
                tail.Text = run.Text.Substring(inner);
                run.Text = run.Text.Substring(0, inner);
                paragraph.Runs.Insert(runIndex + 1, element);
                if (tail.Text.Length > 0) paragraph.Runs.Insert(runIndex + 2, tail);
                return;
            }
            paragraph.Runs.Insert(Math.Min(runIndex, paragraph.Runs.Count), element);
        }

        /// <summary>Remplace [start, end) par un texte qui GARDE le format du
        /// premier caractère remplacé (batch 37) : effacer puis insérer
        /// perdait le gras d'un mot entièrement recouvert (le run mourait, le
        /// texte neuf prenait le format du voisin).</summary>
        public static void ReplaceText(TextParagraph paragraph, int start, int end, string text)
        {
            int runIndex, inner;
            Locate(paragraph, start, out runIndex, out inner);
            TextRun format = null;
            if (runIndex < paragraph.Runs.Count && !IsElement(paragraph.Runs[runIndex]))
                format = CloneFormat(paragraph.Runs[runIndex]);
            DeleteInParagraph(paragraph, start, end);
            if (string.IsNullOrEmpty(text)) return;
            if (format == null)
            {
                InsertText(paragraph, start, text);
                return;
            }
            format.Text = text;
            InsertElement(paragraph, start, format); // insère (en coupant au besoin) n'importe quel run
            MergeAdjacent(paragraph);
        }

        /// <summary>Deletes [start, end) inside one paragraph.</summary>
        public static void DeleteInParagraph(TextParagraph paragraph, int start, int end)
        {
            if (end <= start) return;
            var remaining = new List<TextRun>();
            var cursor = 0;
            foreach (var run in paragraph.Runs)
            {
                var length = IsElement(run) ? 1 : run.Text.Length;
                var runStart = cursor;
                var runEnd = cursor + length;
                cursor = runEnd;
                if (runEnd <= start || runStart >= end) { remaining.Add(run); continue; }
                if (IsElement(run)) continue; // fully covered by the range
                var keepHead = Math.Max(0, start - runStart);
                var keepTail = Math.Max(0, runEnd - end);
                var text = "";
                if (keepHead > 0) text += run.Text.Substring(0, keepHead);
                if (keepTail > 0) text += run.Text.Substring(run.Text.Length - keepTail);
                if (text.Length > 0)
                {
                    run.Text = text;
                    remaining.Add(run);
                }
            }
            paragraph.Runs.Clear();
            paragraph.Runs.AddRange(remaining);
            MergeAdjacent(paragraph);
        }

        /// <summary>Splits at offset; returns the new following paragraph
        /// (same style and list kind).</summary>
        public static TextParagraph Split(TextParagraph paragraph, int offset)
        {
            var tail = new TextParagraph
            {
                StyleId = paragraph.StyleId,
                AlignOverride = paragraph.AlignOverride,
                ListKind = paragraph.ListKind,
                ListLevel = paragraph.ListLevel,
                Indent = paragraph.Indent
            };
            int runIndex, inner;
            Locate(paragraph, offset, out runIndex, out inner);
            if (runIndex < paragraph.Runs.Count && !IsElement(paragraph.Runs[runIndex]) && inner > 0)
            {
                var run = paragraph.Runs[runIndex];
                var moved = CloneFormat(run);
                moved.Text = run.Text.Substring(inner);
                run.Text = run.Text.Substring(0, inner);
                if (moved.Text.Length > 0) tail.Runs.Add(moved);
                runIndex++;
            }
            while (paragraph.Runs.Count > runIndex)
            {
                tail.Runs.Add(paragraph.Runs[runIndex]);
                paragraph.Runs.RemoveAt(runIndex);
            }
            return tail;
        }

        /// <summary>Appends every run of <paramref name="next"/> to
        /// <paramref name="paragraph"/> (backspace at paragraph start).</summary>
        public static void MergeInto(TextParagraph paragraph, TextParagraph next)
        {
            paragraph.Runs.AddRange(next.Runs);
            MergeAdjacent(paragraph);
        }

        /// <summary>Soude les runs voisins de même format (public depuis le 29/09 :
        /// la repasse typographique rend un paragraphe fragmenté — un run par
        /// blanc inséré — et le compositeur y voyait autant d'occasions de couper).</summary>
        public static void MergeAdjacent(TextParagraph paragraph)
        {
            for (var i = paragraph.Runs.Count - 1; i > 0; i--)
            {
                var a = paragraph.Runs[i - 1];
                var b = paragraph.Runs[i];
                if (!IsElement(a) && !IsElement(b) && a.HasSameFormat(b))
                {
                    a.Text += b.Text;
                    paragraph.Runs.RemoveAt(i);
                }
            }
            if (paragraph.Runs.Count == 1 && !IsElement(paragraph.Runs[0])
                && paragraph.Runs[0].Text.Length == 0)
                paragraph.Runs.Clear();
        }

        /// <summary>Splits runs at [start, end) borders and applies a mutation
        /// to every fully covered text run (bold, color…).</summary>
        public static void ApplyFormat(TextParagraph paragraph, int start, int end,
            Action<TextRun> setter)
        {
            if (end <= start) return;
            SplitAt(paragraph, end);
            SplitAt(paragraph, start);
            var cursor = 0;
            foreach (var run in paragraph.Runs)
            {
                var length = IsElement(run) ? 1 : run.Text.Length;
                if (cursor >= start && cursor + length <= end && !IsElement(run))
                    setter(run);
                cursor += length;
            }
            MergeAdjacent(paragraph);
        }

        private static void SplitAt(TextParagraph paragraph, int offset)
        {
            int runIndex, inner;
            Locate(paragraph, offset, out runIndex, out inner);
            if (runIndex >= paragraph.Runs.Count || inner == 0) return;
            var run = paragraph.Runs[runIndex];
            if (IsElement(run)) return;
            var tail = CloneFormat(run);
            tail.Text = run.Text.Substring(inner);
            run.Text = run.Text.Substring(0, inner);
            paragraph.Runs.Insert(runIndex + 1, tail);
        }

        /// <summary>True when every text character in the range satisfies the
        /// predicate (empty ranges: the char before the caret).</summary>
        public static bool RangeHas(TextParagraph paragraph, int start, int end,
            ParagraphStyle style, Func<TextRun, ParagraphStyle, bool> predicate)
        {
            var cursor = 0;
            var any = false;
            foreach (var run in paragraph.Runs)
            {
                var length = IsElement(run) ? 1 : run.Text.Length;
                if (cursor + length > start && cursor < end && !IsElement(run))
                {
                    any = true;
                    if (!predicate(run, style)) return false;
                }
                cursor += length;
            }
            return any;
        }

        /// <summary>La plage porte-t-elle du TEXTE (30/11) ? Un paragraphe vide
        /// pris dans une sélection, ou la tête du paragraphe suivant, n'en
        /// porte pas : les bascules (gras, italique…) ne doivent pas le
        /// compter comme « pas en italique » — sinon on ne peut plus jamais
        /// RETIRER l'italique d'une sélection qui enjambe une ligne vide.</summary>
        public static bool RangeHasText(TextParagraph paragraph, int start, int end)
        {
            var cursor = 0;
            foreach (var run in paragraph.Runs)
            {
                var length = IsElement(run) ? 1 : run.Text.Length;
                if (cursor + length > start && cursor < end && !IsElement(run)) return true;
                cursor += length;
            }
            return false;
        }

        /// <summary>Drops footnotes whose marker no longer exists.</summary>
        public static void PurgeFootnotes(TextDocument document)
        {
            var referenced = new HashSet<string>();
            foreach (var paragraph in document.Paragraphs)
                foreach (var run in paragraph.Runs)
                    if (run.FootnoteId != null) referenced.Add(run.FootnoteId);
            for (var i = document.Footnotes.Count - 1; i >= 0; i--)
                if (!referenced.Contains(document.Footnotes[i].Id))
                    document.Footnotes.RemoveAt(i);
        }

        /// <summary>Deep clone for the undo stack (strings shared).
        /// RÈGLE : tout nouveau champ de TextParagraph, TextRun, Footnote ou
        /// Annotation DOIT être ajouté ici (et dans CloneFormat pour un champ
        /// de FORMAT de TextRun) — l'oubli est silencieux et se paie en
        /// réglage perdu au premier Ctrl+Z (AllowWidows l'a payé au batch 24).
        /// Le test C3 du harnais compare Clone par réflexion champ à champ :
        /// un futur oubli fera échouer build-tests.bat.</summary>
        public static TextDocument Clone(TextDocument document)
        {
            var copy = new TextDocument();
            foreach (var paragraph in document.Paragraphs)
            {
                var p = new TextParagraph
                {
                    StyleId = paragraph.StyleId,
                    AlignOverride = paragraph.AlignOverride,
                    ListKind = paragraph.ListKind,
                    ListLevel = paragraph.ListLevel,
                    Indent = paragraph.Indent,
                    FirstIndent = paragraph.FirstIndent,
                    PageBreakBefore = paragraph.PageBreakBefore,
                    AllowWidows = paragraph.AllowWidows,
                    // Transitoires de compilation (jamais persistés) — copiés
                    // quand même : Clone reste exhaustif, champ par champ.
                    StartOnRecto = paragraph.StartOnRecto,
                    Decor = paragraph.Decor
                };
                foreach (var run in paragraph.Runs)
                    p.Runs.Add(CloneRun(run)); // placement d'image compris (0.50.0)
                copy.Paragraphs.Add(p);
            }
            foreach (var note in document.Footnotes)
                copy.Footnotes.Add(note.Clone()); // runs compris (0.50.0)
            // Les annotations sont dans le flux d'annulation depuis le 21/11 : chaque geste
            // sur un commentaire (créer, écrire, résoudre, supprimer) pose son propre cran,
            // si bien qu'annuler du texte ne ravale jamais un commentaire tapé APRÈS lui —
            // Ctrl+Z défait d'abord le commentaire.
            foreach (var annotation in document.Annotations) copy.Annotations.Add(CloneAnnotation(annotation));
            copy.LineSpacing = document.LineSpacing;
            return copy;
        }

        public static Annotation CloneAnnotation(Annotation annotation)
        {
            return new Annotation
            {
                Id = annotation.Id, Text = annotation.Text, Created = annotation.Created, Resolved = annotation.Resolved,
                Author = annotation.Author, Kind = annotation.Kind, Source = annotation.Source
            };
        }

        public static TextParagraph CloneParagraph(TextParagraph paragraph)
        {
            var copy = CloneParagraphShell(paragraph);
            foreach (var run in paragraph.Runs) copy.Runs.Add(CloneRun(run));
            return copy;
        }

        /// <summary>Deux runs disent-ils exactement la même chose — texte,
        /// mise en forme, nature ? Un run qui porte un placement d'image est
        /// toujours tenu pour différent (on le recopie : c'est rare, et sûr).</summary>
        public static bool SameRun(TextRun a, TextRun b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a.Image != null || b.Image != null) return false;
            return (ReferenceEquals(a.Text, b.Text) || a.Text == b.Text)
                && a.Bold == b.Bold && a.Italic == b.Italic && a.Underline == b.Underline && a.Strike == b.Strike && a.SmallCaps == b.SmallCaps
                && a.Weight == b.Weight && a.Tracking == b.Tracking && a.FontFamily == b.FontFamily && a.FontSize == b.FontSize
                && a.Color == b.Color && a.Highlight == b.Highlight && a.FootnoteId == b.FootnoteId && a.AnnotationId == b.AnnotationId
                && a.NoProof == b.NoProof && a.IsLineBreak == b.IsLineBreak && a.ImageId == b.ImageId && a.IsRule == b.IsRule;
        }

        /// <summary>Deux paragraphes identiques : même coquille, mêmes runs.</summary>
        public static bool SameParagraph(TextParagraph a, TextParagraph b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null || a.Runs.Count != b.Runs.Count || !SameShell(a, b)) return false;
            for (var i = 0; i < a.Runs.Count; i++) if (!SameRun(a.Runs[i], b.Runs[i])) return false;
            return true;
        }

        /// <summary>UN POINT D'ANNULATION PAR DIFFÉRENCE (21/11). Une copie du
        /// document qui PARTAGE avec le point précédent tous les paragraphes
        /// restés identiques : seuls ceux qui ont changé sont recopiés. Avant,
        /// chaque point d'annulation recopiait le document entier — cent
        /// points d'un chapitre de 300 000 signes, c'était cent chapitres en
        /// mémoire, et une copie complète à chaque salve de frappe.
        ///
        /// Un paragraphe inchangé se reconnaît vite : ses runs portent les
        /// MÊMES chaînes (une copie reprend la référence), la comparaison
        /// s'arrête donc à la référence. Un paragraphe est cherché à sa place,
        /// puis à sa place décalée du nombre de paragraphes ajoutés ou ôtés.
        ///
        /// Les paragraphes d'un point d'annulation sont donc PARTAGÉS et ne
        /// doivent jamais être modifiés ni remis tels quels dans un document
        /// vivant : RestoreFrom les recopie.</summary>
        public static TextDocument CloneSharing(TextDocument document, TextDocument previous, out int shared)
        {
            shared = 0;
            if (previous == null) return Clone(document);
            var copy = new TextDocument { LineSpacing = document.LineSpacing };
            var shift = previous.Paragraphs.Count - document.Paragraphs.Count;
            for (var i = 0; i < document.Paragraphs.Count; i++)
            {
                var paragraph = document.Paragraphs[i];
                TextParagraph same = null;
                if (i < previous.Paragraphs.Count && SameParagraph(paragraph, previous.Paragraphs[i])) same = previous.Paragraphs[i];
                else if (shift != 0 && i + shift >= 0 && i + shift < previous.Paragraphs.Count && SameParagraph(paragraph, previous.Paragraphs[i + shift])) same = previous.Paragraphs[i + shift];
                if (same != null) { copy.Paragraphs.Add(same); shared++; }
                else copy.Paragraphs.Add(CloneParagraph(paragraph));
            }
            foreach (var note in document.Footnotes) copy.Footnotes.Add(note.Clone());
            foreach (var annotation in document.Annotations) copy.Annotations.Add(CloneAnnotation(annotation));
            return copy;
        }

        /// <summary>CE QU'UN CRAN D'ANNULATION CHANGE (30/11) : du texte, ou
        /// autre chose — pour dire à l'auteur ce qu'un Ctrl+Z vient de rendre
        /// quand ce n'est pas du texte, et pour ramener la vue au passage
        /// quand c'en est. FirstParagraph : le premier paragraphe qui diffère,
        /// dans <paramref name="after"/> (-1 : aucun).</summary>
        public static DocumentChange Compare(TextDocument before, TextDocument after)
        {
            var change = new DocumentChange();
            var count = Math.Min(before.Paragraphs.Count, after.Paragraphs.Count);
            var first = -1;
            for (var i = 0; i < count; i++)
                if (!SameParagraph(before.Paragraphs[i], after.Paragraphs[i])) { first = i; break; }
            if (first < 0 && before.Paragraphs.Count != after.Paragraphs.Count) first = Math.Max(0, Math.Min(count, after.Paragraphs.Count - 1));
            change.FirstParagraph = first;
            if (first >= 0 && first < count)
            {
                var x = FlatText(before.Paragraphs[first]);
                var y = FlatText(after.Paragraphs[first]);
                var common = 0;
                while (common < x.Length && common < y.Length && x[common] == y[common]) common++;
                change.FirstOffset = common < x.Length || common < y.Length ? common : 0;
            }

            // Le texte : le nombre de paragraphes, ou les caractères de l'un d'eux.
            var textChanged = before.Paragraphs.Count != after.Paragraphs.Count;
            for (var i = Math.Max(0, first); !textChanged && first >= 0 && i < count; i++)
                if (!SameFlatText(before.Paragraphs[i], after.Paragraphs[i])) textChanged = true;
            if (textChanged)
            {
                // Un élément posé ou ôté (image, appel de note) se dit par son nom ; le reste est du texte.
                if (CountRuns(before, true) != CountRuns(after, true)) change.Kind = DocumentChangeKind.Image;
                else if (CountRuns(before, false) != CountRuns(after, false)) change.Kind = DocumentChangeKind.Footnote;
                else change.Kind = DocumentChangeKind.Text;
                return change;
            }
            if (!SameAnnotations(before, after)) { change.Kind = DocumentChangeKind.Annotation; return change; }
            if (!SameFootnotes(before, after))
            {
                change.Kind = DocumentChangeKind.Text; // le texte d'une note est du texte
                change.FirstParagraph = first >= 0 ? first : FootnoteParagraph(before, after);
                return change;
            }
            if (first < 0) return change; // rien dans le document : une feuille de styles, un réglage
            for (var i = first; i < count; i++)
            {
                var a = before.Paragraphs[i];
                var b = after.Paragraphs[i];
                if (SameParagraph(a, b)) continue;
                if (!SameShell(a, b)) { change.Kind = DocumentChangeKind.ParagraphFormat; return change; }
                foreach (var run in a.Runs) if (run.ImageId != null || run.Image != null) { change.Kind = DocumentChangeKind.Image; return change; }
            }
            change.Kind = DocumentChangeKind.Format;
            return change;
        }

        private static bool SameFlatText(TextParagraph a, TextParagraph b)
        {
            int ia = 0, ib = 0, ca = 0, cb = 0;
            while (true)
            {
                while (ia < a.Runs.Count && ca >= RunLength(a.Runs[ia])) { ia++; ca = 0; }
                while (ib < b.Runs.Count && cb >= RunLength(b.Runs[ib])) { ib++; cb = 0; }
                var enda = ia >= a.Runs.Count;
                var endb = ib >= b.Runs.Count;
                if (enda || endb) return enda && endb;
                var ra = a.Runs[ia];
                var rb = b.Runs[ib];
                var ea = IsElement(ra);
                var eb = IsElement(rb);
                if (ea != eb) return false;
                if (ea)
                {
                    if (ra.FootnoteId != rb.FootnoteId || ra.ImageId != rb.ImageId || ra.IsRule != rb.IsRule || ra.IsLineBreak != rb.IsLineBreak) return false;
                    ca = cb = 1;
                    continue;
                }
                var take = Math.Min(ra.Text.Length - ca, rb.Text.Length - cb);
                if (string.CompareOrdinal(ra.Text, ca, rb.Text, cb, take) != 0) return false;
                ca += take;
                cb += take;
            }
        }

        private static int RunLength(TextRun run)
        {
            return IsElement(run) ? 1 : run.Text.Length;
        }

        private static int CountRuns(TextDocument document, bool images)
        {
            var total = 0;
            foreach (var paragraph in document.Paragraphs)
                foreach (var run in paragraph.Runs)
                    if (images ? run.ImageId != null : run.FootnoteId != null) total++;
            return total;
        }

        private static bool SameAnnotations(TextDocument a, TextDocument b)
        {
            if (a.Annotations.Count != b.Annotations.Count) return false;
            for (var i = 0; i < a.Annotations.Count; i++)
            {
                var x = a.Annotations[i];
                var y = b.Annotations[i];
                if (x.Id != y.Id || x.Text != y.Text || x.Resolved != y.Resolved || x.Kind != y.Kind || x.Author != y.Author) return false;
            }
            return AnnotatedLengths(a) == AnnotatedLengths(b);
        }

        /// <summary>Ce que les annotations couvrent, en une chaîne comparable.</summary>
        private static string AnnotatedLengths(TextDocument document)
        {
            var lengths = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (var paragraph in document.Paragraphs)
                foreach (var run in paragraph.Runs)
                {
                    if (run.AnnotationId == null) continue;
                    int known;
                    lengths.TryGetValue(run.AnnotationId, out known);
                    lengths[run.AnnotationId] = known + RunLength(run);
                }
            var sb = new StringBuilder();
            foreach (var pair in lengths) sb.Append(pair.Key).Append(':').Append(pair.Value).Append(';');
            return sb.ToString();
        }

        private static bool SameFootnoteRuns(Footnote x, Footnote y)
        {
            if (x == null || y == null || x.Id != y.Id || x.Runs.Count != y.Runs.Count) return false;
            for (var r = 0; r < x.Runs.Count; r++) if (!SameRun(x.Runs[r], y.Runs[r])) return false;
            return true;
        }

        private static bool SameFootnotes(TextDocument a, TextDocument b)
        {
            if (a.Footnotes.Count != b.Footnotes.Count) return false;
            for (var i = 0; i < a.Footnotes.Count; i++)
                if (!SameFootnoteRuns(a.Footnotes[i], b.Footnotes[i])) return false;
            return true;
        }

        /// <summary>Le paragraphe qui porte l'appel de la première note changée.</summary>
        private static int FootnoteParagraph(TextDocument before, TextDocument after)
        {
            string id = null;
            for (var i = 0; i < after.Footnotes.Count && id == null; i++)
                if (!SameFootnoteRuns(i < before.Footnotes.Count ? before.Footnotes[i] : null, after.Footnotes[i])) id = after.Footnotes[i].Id;
            if (id == null) return -1;
            for (var p = 0; p < after.Paragraphs.Count; p++)
                foreach (var run in after.Paragraphs[p].Runs)
                    if (run.FootnoteId == id) return p;
            return -1;
        }

        /// <summary>Remet dans le document vivant l'état d'un point
        /// d'annulation : ses paragraphes RECOPIÉS (ils sont partagés), ses
        /// notes, ses annotations.</summary>
        public static void RestoreFrom(TextDocument document, TextDocument snapshot)
        {
            document.Paragraphs.Clear();
            foreach (var paragraph in snapshot.Paragraphs) document.Paragraphs.Add(CloneParagraph(paragraph));
            document.Footnotes.Clear();
            foreach (var note in snapshot.Footnotes) document.Footnotes.Add(note.Clone());
            document.Annotations.Clear();
            foreach (var annotation in snapshot.Annotations) document.Annotations.Add(CloneAnnotation(annotation));
        }
    }
}
