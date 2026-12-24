using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Marabook.Model;

namespace Marabook.Exchange
{
    /// <summary>LE LECTEUR RTF DU CŒUR (24/12/2026). Sous WPF, le RTF se lisait par l'interface
    /// (TextRange.Load) ; l'application Avalonia n'a jamais branché de convertisseur : « Importer… »
    /// proposait les .rtf et chaque import échouait (« Aucun convertisseur RTF n'est branché »), et
    /// un projet Scrivener — dont chaque texte EST un .rtf — entrait sans son contenu.
    ///
    /// Ce lecteur ne dépend de rien : il lit ce qu'un écrit porte vraiment.
    ///  · les paragraphes (\par), les retours à la ligne (\line), les tabulations ;
    ///  · gras, italique, souligné, barré, petites capitales ;
    ///  · l'alignement (centré, à droite, justifié) ;
    ///  · les caractères : \'hh selon la page de codes (\ansicpg, 1252 par défaut), \uN et ses
    ///    caractères de repli (\ucN), les tirets, guillemets et espaces nommés ;
    ///  · les notes de bas de page (\footnote) ;
    ///  · les images PNG et JPEG (\pict), à leur taille, quand un projet les reçoit.
    /// Les polices, tailles et couleurs ne sont PAS reprises : le texte prend les styles du projet.
    /// Tout le reste (tables de polices, de couleurs, feuilles de styles, en-têtes, champs, objets)
    /// est sauté sans bruit. Un fichier qui n'est pas du RTF lève une FormatException.</summary>
    public static class RtfReader
    {
        private sealed class State
        {
            public bool Bold, Italic, Underline, Strike, SmallCaps, Hidden;
            public int UnicodeSkip = 1;
            public bool Skip;      // une destination qu'on ne lit pas
            public bool Optional;  // « \* » vient de passer : le mot suivant dit si on connaît la destination
            public bool Footnote;  // on est dans le corps d'une note
            public bool Picture;   // on est dans un \pict
            public State Clone() { return (State)MemberwiseClone(); }
        }

        private sealed class Picture
        {
            public string Extension;
            public double WidthTwips, HeightTwips;
            public int BinaryLeft;
            public readonly MemoryStream Bytes = new MemoryStream();
            public int HalfNibble = -1;
        }

        public static TextDocument Read(Stream stream, StyleSheet styles, Project project)
        {
            if (stream == null) throw new ArgumentNullException("stream");
            byte[] data;
            using (var memory = new MemoryStream())
            {
                stream.CopyTo(memory);
                data = memory.ToArray();
            }
            var start = 0;
            if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF) start = 3;
            while (start < data.Length && (data[start] == ' ' || data[start] == '\r' || data[start] == '\n' || data[start] == '\t')) start++;
            if (data.Length - start < 5 || data[start] != '{' || data[start + 1] != '\\' || data[start + 2] != 'r' || data[start + 3] != 't' || data[start + 4] != 'f')
                throw new FormatException("Ce fichier n'est pas un document RTF.");

            var document = new TextDocument();
            document.Paragraphs.Clear();
            var paragraph = new TextParagraph();
            var encoding = CodePage(1252);
            var stack = new Stack<State>();
            var state = new State();
            var pending = new List<byte>();   // octets \'hh en attente de décodage
            var text = new StringBuilder();   // le texte du run en cours
            var skipChars = 0;                 // caractères de repli à sauter après un \uN
            Footnote note = null;
            StringBuilder noteText = null;
            Picture picture = null;
            string align = null;

            Action flushBytes = delegate
            {
                if (pending.Count == 0) return;
                text.Append(encoding.GetString(pending.ToArray()));
                pending.Clear();
            };
            Action flushRun = delegate
            {
                flushBytes();
                if (text.Length == 0) return;
                var value = text.ToString();
                text.Length = 0;
                if (state.Footnote && note != null) { noteText.Append(value); return; }
                var run = new TextRun { Text = value };
                if (state.Bold) run.Bold = true;
                if (state.Italic) run.Italic = true;
                if (state.Underline) run.Underline = true;
                if (state.Strike) run.Strike = true;
                if (state.SmallCaps) run.SmallCaps = true;
                paragraph.Runs.Add(run);
            };
            Action endParagraph = delegate
            {
                flushRun();
                if (state.Footnote && note != null) { noteText.Append(' '); return; }
                paragraph.AlignOverride = align;
                document.Paragraphs.Add(paragraph);
                paragraph = new TextParagraph();
            };
            Action<char> put = delegate(char c)
            {
                if (state.Skip || state.Hidden || state.Picture) return;
                if (skipChars > 0) { skipChars--; return; }
                flushBytes();
                text.Append(c);
            };

            var i = start;
            var depth = 0;
            while (i < data.Length)
            {
                var b = data[i];
                // Les octets bruts d'une image (\binN) ne sont pas de la syntaxe.
                if (picture != null && picture.BinaryLeft > 0)
                {
                    picture.Bytes.WriteByte(b);
                    picture.BinaryLeft--;
                    i++;
                    continue;
                }
                if (b == '{')
                {
                    flushRun();
                    stack.Push(state);
                    state = state.Clone();
                    depth++;
                    i++;
                    continue;
                }
                if (b == '}')
                {
                    flushRun();
                    var wasFootnote = state.Footnote;
                    var wasPicture = state.Picture;
                    if (stack.Count == 0) break;
                    var closing = state;
                    state = stack.Pop();
                    depth--;
                    i++;
                    if (wasPicture && !state.Picture && picture != null)
                    {
                        AddPicture(picture, project, state.Footnote ? null : paragraph, closing.Skip || state.Skip);
                        picture = null;
                    }
                    if (wasFootnote && !state.Footnote && note != null)
                    {
                        note.Text = noteText.ToString().Trim();
                        document.Footnotes.Add(note);
                        paragraph.Runs.Add(new TextRun { FootnoteId = note.Id });
                        note = null;
                        noteText = null;
                    }
                    if (depth == 0) break;
                    continue;
                }
                if (b == '\\')
                {
                    i++;
                    if (i >= data.Length) break;
                    var c = (char)data[i];
                    if (c == '\\' || c == '{' || c == '}') { put(c); i++; continue; }
                    if (c == '\'')
                    {
                        // \'hh : un octet de la page de codes.
                        if (i + 2 < data.Length)
                        {
                            int value;
                            if (int.TryParse(Encoding.ASCII.GetString(data, i + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value)
                                && !state.Skip && !state.Hidden && !state.Picture)
                            {
                                if (skipChars > 0) skipChars--;
                                else pending.Add((byte)value);
                            }
                        }
                        i += 3;
                        continue;
                    }
                    if (c == '*') { state.Optional = true; i++; continue; } // une destination facultative : lue si on la connaît
                    if (c == '~') { put('\u00A0'); i++; continue; }
                    if (c == '-') { i++; continue; }                    // césure facultative
                    if (c == '_') { put('\u2011'); i++; continue; }     // trait d'union insécable
                    if (c == '\r' || c == '\n') { if (!state.Skip && !state.Picture) endParagraph(); i++; continue; } // « \ » + retour = \par
                    if (!IsLetter(c)) { i++; continue; }
                    // Un mot de commande, et son paramètre.
                    var wordStart = i;
                    while (i < data.Length && IsLetter((char)data[i])) i++;
                    var word = Encoding.ASCII.GetString(data, wordStart, i - wordStart);
                    var hasParam = false;
                    var param = 0;
                    var negative = false;
                    if (i < data.Length && data[i] == '-') { negative = true; i++; }
                    var digits = i;
                    while (i < data.Length && data[i] >= '0' && data[i] <= '9' && i - digits < 10) { param = param * 10 + (data[i] - '0'); i++; }
                    if (i > digits) { hasParam = true; if (negative) param = -param; }
                    else if (negative) i--; // un « - » qui n'était pas un signe
                    if (i < data.Length && data[i] == ' ') i++; // l'espace qui clôt le mot en fait partie

                    if (state.Optional)
                    {
                        // « {\*\shppict{\pict…}} » est l'image que Word écrit pour de bon (son repli WMF est dans \nonshppict).
                        state.Optional = false;
                        if (word != "shppict" && word != "pict" && word != "footnote") { state.Skip = true; continue; }
                    }
                    if (state.Picture)
                    {
                        if (picture != null)
                            switch (word)
                            {
                                case "pngblip": picture.Extension = ".png"; break;
                                case "jpegblip": picture.Extension = ".jpg"; break;
                                case "picwgoal": picture.WidthTwips = param; break;
                                case "pichgoal": picture.HeightTwips = param; break;
                                case "bin": if (hasParam && param > 0) picture.BinaryLeft = param; break;
                            }
                        continue;
                    }
                    if (word == "bin") { if (hasParam && param > 0) i = Math.Min(data.Length, i + param); continue; }
                    if (state.Skip) continue;
                    var on = !hasParam || param != 0;
                    switch (word)
                    {
                        case "par": endParagraph(); break;
                        case "sect": case "page": case "shppict": break;
                        case "line": flushRun(); if (state.Footnote) put(' '); else paragraph.Runs.Add(new TextRun { IsLineBreak = true }); break;
                        case "tab": put('\t'); break;
                        case "pard": align = null; break;
                        case "plain": flushRun(); state.Bold = state.Italic = state.Underline = state.Strike = state.SmallCaps = state.Hidden = false; break;
                        case "b": flushRun(); state.Bold = on; break;
                        case "i": flushRun(); state.Italic = on; break;
                        case "ul": case "uld": case "uldb": case "ulw": flushRun(); state.Underline = on; break;
                        case "ulnone": flushRun(); state.Underline = false; break;
                        case "strike": case "striked": flushRun(); state.Strike = on; break;
                        case "scaps": flushRun(); state.SmallCaps = on; break;
                        case "v": flushRun(); state.Hidden = on; break;
                        case "qc": align = "center"; break;
                        case "qr": align = "right"; break;
                        case "qj": align = "justify"; break;
                        case "ql": align = null; break;
                        case "ansicpg": if (hasParam) encoding = CodePage(param); break;
                        case "mac": encoding = CodePage(10000); break;
                        case "pc": encoding = CodePage(437); break;
                        case "pca": encoding = CodePage(850); break;
                        case "uc": if (hasParam) state.UnicodeSkip = Math.Max(0, param); break;
                        case "u":
                            if (hasParam)
                            {
                                var code = param < 0 ? param + 65536 : param;
                                put((char)code);
                                skipChars = state.UnicodeSkip;
                            }
                            break;
                        case "emdash": put('\u2014'); break;
                        case "endash": put('\u2013'); break;
                        case "emspace": put('\u2003'); break;
                        case "enspace": put('\u2002'); break;
                        case "qmspace": put('\u2005'); break;
                        case "bullet": put('\u2022'); break;
                        case "lquote": put('\u2018'); break;
                        case "rquote": put('\u2019'); break;
                        case "ldblquote": put('\u201C'); break;
                        case "rdblquote": put('\u201D'); break;
                        case "footnote":
                            flushRun();
                            state.Footnote = true;
                            note = new Footnote();
                            noteText = new StringBuilder();
                            break;
                        case "chftn": break; // l'appel de note : Marabook pose le sien
                        case "pict":
                            flushRun();
                            state.Picture = true;
                            picture = new Picture();
                            break;
                        // Les destinations qui ne sont pas du texte d'auteur.
                        case "fonttbl": case "colortbl": case "stylesheet": case "info": case "header": case "headerl": case "headerr": case "headerf":
                        case "footer": case "footerl": case "footerr": case "footerf": case "fldinst": case "object": case "datafield":
                        case "themedata": case "colorschememapping": case "latentstyles": case "datastore": case "generator": case "listtable":
                        case "listoverridetable": case "revtbl": case "rsidtbl": case "xmlnstbl": case "pgdsctbl": case "filetbl": case "nonshppict":
                        case "shpinst": case "bkmkstart": case "bkmkend": case "annotation": case "atnid": case "atnauthor": case "comment":
                        case "listtext": case "pntext": case "xe": case "tc":
                            state.Skip = true;
                            break;
                    }
                    continue;
                }
                if (b == '\r' || b == '\n') { i++; continue; } // un retour de ligne du fichier n'est pas du texte
                if (state.Picture)
                {
                    if (picture != null) HexByte(picture, b);
                    i++;
                    continue;
                }
                if (!state.Skip && !state.Hidden)
                {
                    if (skipChars > 0) skipChars--;
                    else if (b < 0x80) { flushBytes(); text.Append((char)b); }
                    else pending.Add(b); // un octet nu au-delà de l'ASCII : la page de codes le lit
                }
                i++;
            }
            flushRun();
            if (paragraph.Runs.Count > 0 || document.Paragraphs.Count == 0)
            {
                paragraph.AlignOverride = align;
                document.Paragraphs.Add(paragraph);
            }
            return document;
        }

        private static bool IsLetter(char c) { return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z'); }

        private static void HexByte(Picture picture, byte b)
        {
            int nibble;
            if (b >= '0' && b <= '9') nibble = b - '0';
            else if (b >= 'a' && b <= 'f') nibble = b - 'a' + 10;
            else if (b >= 'A' && b <= 'F') nibble = b - 'A' + 10;
            else return;
            if (picture.HalfNibble < 0) { picture.HalfNibble = nibble; return; }
            picture.Bytes.WriteByte((byte)(picture.HalfNibble * 16 + nibble));
            picture.HalfNibble = -1;
        }

        /// <summary>Une image lue : au magasin du projet et dans le paragraphe, à sa taille (les twips du RTF
        /// valent 1/1440 de pouce ; le modèle compte en pixels à 96 ppp). Sans projet, ou dans un format
        /// que Marabook n'affiche pas (WMF, EMF), elle est laissée de côté — et signalée.</summary>
        private static void AddPicture(Picture picture, Project project, TextParagraph paragraph, bool skipped)
        {
            if (skipped || paragraph == null) return;
            var bytes = picture.Bytes.ToArray();
            if (bytes.Length == 0) return;
            var extension = picture.Extension;
            if (extension == null)
            {
                ImportedImages.ReportSkipped("image.wmf");
                return;
            }
            if (project == null || bytes.Length > ImportedImages.MaxBytes) return;
            var id = project.AddImage(bytes, extension);
            if (id == null) return;
            var run = new TextRun { ImageId = id };
            if (picture.WidthTwips > 0 && picture.HeightTwips > 0)
                run.Image = new ImageLayout { Width = picture.WidthTwips / 15.0, Height = picture.HeightTwips / 15.0 };
            paragraph.Runs.Add(run);
        }

        // ------------------------------------------------- pages de codes

        /// <summary>La page de codes demandée ; à défaut (plateforme qui ne la fournit pas), Windows-1252 — écrite
        /// ici en clair, pour ne dépendre d'aucun fournisseur d'encodages.</summary>
        private static Encoding CodePage(int codePage)
        {
            if (codePage == 65001) return Encoding.UTF8;
            if (codePage != 1252 && codePage != 0)
            {
                try { return Encoding.GetEncoding(codePage); }
                catch { }
            }
            return Windows1252.Instance;
        }

        private sealed class Windows1252 : Encoding
        {
            public static readonly Windows1252 Instance = new Windows1252();
            // 0x80–0x9F : là où 1252 s'écarte de Latin-1.
            private const string High = "\u20AC\u0081\u201A\u0192\u201E\u2026\u2020\u2021\u02C6\u2030\u0160\u2039\u0152\u008D\u017D\u008F\u0090\u2018\u2019\u201C\u201D\u2022\u2013\u2014\u02DC\u2122\u0161\u203A\u0153\u009D\u017E\u0178";

            public override int GetCharCount(byte[] bytes, int index, int count) { return count; }
            public override int GetChars(byte[] bytes, int byteIndex, int byteCount, char[] chars, int charIndex)
            {
                for (var i = 0; i < byteCount; i++)
                {
                    var b = bytes[byteIndex + i];
                    chars[charIndex + i] = b >= 0x80 && b <= 0x9F ? High[b - 0x80] : (char)b;
                }
                return byteCount;
            }
            public override int GetMaxCharCount(int byteCount) { return byteCount; }
            public override int GetByteCount(char[] chars, int index, int count) { return count; }
            public override int GetBytes(char[] chars, int charIndex, int charCount, byte[] bytes, int byteIndex)
            {
                for (var i = 0; i < charCount; i++)
                {
                    var c = chars[charIndex + i];
                    var high = c > 0xFF || (c >= 0x80 && c <= 0x9F) ? High.IndexOf(c) : -1;
                    bytes[byteIndex + i] = high >= 0 ? (byte)(0x80 + high) : c <= 0xFF ? (byte)c : (byte)'?';
                }
                return charCount;
            }
            public override int GetMaxByteCount(int charCount) { return charCount; }
        }
    }
}
