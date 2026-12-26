using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Marabook.Exchange;
using Marabook.Model;

namespace Marabook.Tests
{
    /// <summary>C109 — le lecteur RTF du cœur (2.0.0, 24/12) : l'import d'un .rtf échouait dans
    /// l'application Avalonia (aucun convertisseur branché). Paragraphes, mise en forme, caractères
    /// (page de codes, \u, noms), notes, images, destinations sautées, fichier qui n'est pas du RTF.</summary>
    public static class RtfReaderTests
    {
        private static TextDocument Read(string rtf, Project project = null)
        {
            using (var stream = new MemoryStream(Encoding.ASCII.GetBytes(rtf)))
                return Rtf.ImportStream(stream, StyleSheet.CreateDefault(), project);
        }

        private static string Flat(TextParagraph paragraph)
        {
            var sb = new StringBuilder();
            foreach (var run in paragraph.Runs) sb.Append(run.IsLineBreak ? "\n" : run.FootnoteId != null ? "[n]" : run.ImageId != null ? "[img]" : run.Text);
            return sb.ToString();
        }

        public static void Run(Harness t)
        {
            // TextEdit (macOS) : « \ » + retour vaut \par ; \'e9 en 1252 ; \uN suivi de son repli.
            var doc = Read("{\\rtf1\\ansi\\ansicpg1252\\cocoartf2761\n{\\fonttbl\\f0\\fswiss\\fcharset0 Helvetica;}\n{\\colortbl;\\red255\\green255\\blue255;}\n" +
                "\\pard\\pardirnatural\\partightenfactor0\n\\f0\\fs24 \\cf0 Un \\b gras\\b0  et un \\i italique\\i0 .\\\n" +
                "L\\'e9t\\'e9 \\u8212 ? l\\'92\\u339 ?uvre \\{ok\\}.}");
            t.Equal(2, doc.Paragraphs.Count, "rtf : deux paragraphes (« \\ » + retour vaut \\par)");
            t.Equal("Un gras et un italique.", Flat(doc.Paragraphs[0]), "rtf : le texte du premier paragraphe, sans les tables de polices ni de couleurs");
            var bold = doc.Paragraphs[0].Runs.Find(delegate(TextRun run) { return run.Text == "gras"; });
            var italic = doc.Paragraphs[0].Runs.Find(delegate(TextRun run) { return run.Text == "italique"; });
            t.Check(bold != null && bold.Bold == true && bold.Italic != true, "rtf : le gras s'ouvre et se referme (\\b … \\b0)");
            t.Check(italic != null && italic.Italic == true && italic.Bold != true, "rtf : l'italique s'ouvre et se referme");
            t.Equal("L\u00E9t\u00E9 \u2014 l\u2019\u0153uvre {ok}.", Flat(doc.Paragraphs[1]), "rtf : \\'hh en 1252, \\uN sans son caractère de repli, accolades échappées");

            // Word : groupes, \par, alignement, \line, noms de caractères, destination inconnue.
            doc = Read("{\\rtf1\\ansi\\deff0{\\*\\generator Msftedit;}{\\info{\\title Secret}}\\pard\\qc{\\b Titre}\\par\\pard\\qj Corps\\~ins\\'e9cable\\line suite \\endash  \\ldblquote oui\\rdblquote\\par\\pard\\qr {\\scaps Fin}{\\strike x}{\\ul y}\\par}");
            t.Equal(3, doc.Paragraphs.Count, "rtf : trois paragraphes, pas de paragraphe vide en trop");
            t.Equal("Titre", Flat(doc.Paragraphs[0]), "rtf : ni le générateur ni les informations du fichier n'entrent dans le texte");
            t.Equal("center", doc.Paragraphs[0].AlignOverride, "rtf : centré");
            t.Equal("justify", doc.Paragraphs[1].AlignOverride, "rtf : justifié (\\pard remet l'alignement à zéro)");
            t.Equal("right", doc.Paragraphs[2].AlignOverride, "rtf : à droite");
            t.Equal("Corps\u00A0ins\u00E9cable\nsuite \u2013 \u201Coui\u201D", Flat(doc.Paragraphs[1]), "rtf : espace insécable, retour à la ligne, tiret et guillemets nommés");
            t.Check(doc.Paragraphs[0].Runs[0].Bold == true, "rtf : le gras d'un groupe");
            var last = doc.Paragraphs[2].Runs;
            t.Check(last.Count == 3 && last[0].SmallCaps == true && last[1].Strike == true && last[2].Underline == true && last[2].Strike != true,
                "rtf : petites capitales, barré, souligné — chacun dans son groupe");

            // Une note de bas de page.
            doc = Read("{\\rtf1\\ansi Avant{\\super\\chftn}{\\footnote \\pard\\plain{\\super\\chftn} La {\\i note}.} apr\\'e8s.\\par}");
            t.Equal(1, doc.Footnotes.Count, "rtf : la note entre dans les notes du document");
            t.Equal("La note.", doc.Footnotes.Count == 1 ? doc.Footnotes[0].Text : "", "rtf : le texte de la note");
            t.Equal("Avant[n] apr\u00E8s.", Flat(doc.Paragraphs[0]), "rtf : l'appel de note est à sa place, le corps de la note hors du texte");

            // Une image PNG (hex), à sa taille ; le repli WMF de Word est laissé de côté.
            var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4 };
            var hex = new StringBuilder();
            foreach (var b in png) hex.Append(b.ToString("x2"));
            var withImage = "{\\rtf1\\ansi Texte {\\*\\shppict{\\pict\\pngblip\\picw10\\pich10\\picwgoal900\\pichgoal450 " + hex.ToString().Insert(8, "\n") + "}}{\\nonshppict{\\pict\\wmetafile8 0100090000}} suite.\\par}";
            var project = Project.CreateNew();
            doc = Read(withImage, project);
            var images = doc.Paragraphs[0].Runs.FindAll(delegate(TextRun run) { return run.ImageId != null; });
            t.Check(images.Count == 1 && project.Images.Count == 1, "rtf : l'image PNG entre dans le magasin du projet, une fois (" + images.Count + ")");
            t.Check(images.Count == 1 && images[0].Image != null && Math.Abs(images[0].Image.Width - 60) < 0.01 && Math.Abs(images[0].Image.Height - 30) < 0.01, "rtf : sa taille voyage (900 × 450 twips = 60 × 30 px)");
            t.Equal("Texte [img] suite.", Flat(doc.Paragraphs[0]), "rtf : l'image est à sa place dans le texte");
            doc = Read(withImage);
            t.Equal("Texte  suite.", Flat(doc.Paragraphs[0]), "rtf sans projet : aucune image, le texte reste");

            // Du texte masqué, un champ : le résultat se lit, l'instruction non.
            doc = Read("{\\rtf1\\ansi A{\\v cach\\'e9}B {\\field{\\*\\fldinst HYPERLINK \"http://x\"}{\\fldrslt lien}}.\\par}");
            t.Equal("AB lien.", Flat(doc.Paragraphs[0]), "rtf : le texte masqué et l'instruction d'un champ sont sautés, son résultat reste");

            // Pas du RTF.
            var refused = false;
            try { Read("Bonjour, ceci est un texte."); }
            catch (FormatException) { refused = true; }
            t.Check(refused, "rtf : un fichier qui n'est pas du RTF est refusé par une FormatException");
            t.Check(Read("{\\rtf1}").Paragraphs.Count == 1, "rtf : un document vide garde un paragraphe");
        }
    }
}
