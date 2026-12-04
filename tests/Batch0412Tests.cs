using System;
using System.Collections.Generic;
using Marabook.Exchange;
using Marabook.Model;

namespace Marabook.Tests
{
    /// <summary>C100 — 2.0.0 (04/12, le lot des mini-features) : « Trimmer » (les lignes vides d'un écrit),
    /// l'état « À relire », l'export d'une seule couleur de texte.</summary>
    public static class Batch0412Tests
    {
        public static void Run(Harness t)
        {
            t.Suite("C100 — lot du 04/12 : Trimmer, état « À relire », export d'une seule couleur");

            // ---- Trimmer
            var document = new TextDocument();
            Func<string, TextParagraph> line = delegate(string words)
            {
                var paragraph = new TextParagraph();
                if (words != null) paragraph.Runs.Add(new TextRun { Text = words });
                document.Paragraphs.Add(paragraph);
                return paragraph;
            };
            var first = line("Premier paragraphe.");
            line("");
            line(null);
            var spaced = line("   ");
            spaced.Runs.Add(new TextRun { IsLineBreak = true });
            var second = line("Second.");
            var rule = line(null); rule.Runs.Add(new TextRun { IsRule = true });
            var picture = line(null); picture.Runs.Add(new TextRun { ImageId = "image" });
            var note = line(null); note.Runs.Add(new TextRun { FootnoteId = "note" });
            line("");
            t.Check(Trimmer.IsEmpty(spaced) && !Trimmer.IsEmpty(first) && !Trimmer.IsEmpty(rule) && !Trimmer.IsEmpty(picture) && !Trimmer.IsEmpty(note) && Trimmer.IsEmpty(null),
                "une ligne vide : rien d'écrit — des espaces ou un retour seul n'en font pas une ligne ; un filet, une image, un appel de note, si");
            t.Equal(4, Trimmer.CountEmpty(document), "quatre lignes vides dans l'écrit");
            int removed;
            var kept = Trimmer.Kept(document, out removed);
            t.Check(removed == 4 && kept.Count == 5 && kept[0] == first && kept[1] == second && kept[2] == rule && kept[3] == picture && kept[4] == note, "Trimmer : elles s'en vont, le reste garde son ordre (les paragraphes mêmes)");
            t.Check(document.Paragraphs.Count == 9, "…le document n'est pas touché : c'est l'éditeur qui pose le résultat, en un cran d'annulation");
            var blank = new TextDocument();
            blank.Paragraphs.Add(new TextParagraph());
            blank.Paragraphs.Add(new TextParagraph());
            kept = Trimmer.Kept(blank, out removed);
            t.Check(kept.Count == 1 && removed == 1 && kept[0] == blank.Paragraphs[0], "un écrit tout vide garde son premier paragraphe");
            kept = Trimmer.Kept(null, out removed);
            t.Check(kept.Count == 0 && removed == 0, "sans document : rien");

            // ---- l'état « À relire »
            var keys = new List<string>(TextStatus.Keys);
            t.Check(keys.Count == 7 && keys.IndexOf("reread") == keys.IndexOf("beta") - 1 && keys.IndexOf("reread") == keys.IndexOf("correct") + 1, "l'état « À relire » se range avant « Bêta », après « À corriger »");
            t.Check(TextStatus.Label("reread") == "À relire" && TextStatus.ColorOf("reread") != TextStatus.ColorOf("beta") && TextStatus.ColorOf("reread") != TextStatus.ColorOf("revise") && TextStatus.ColorOf("reread").Length == 7,
                "…son nom, sa couleur à lui");

            // ---- l'export d'une seule couleur
            var preset = new ExportPreset();
            t.Check(!preset.UniformColor && !ExportTypography.Applies(preset), "d'office, un préréglage laisse les couleurs");
            var signature = preset.Signature();
            preset.UniformColor = true;
            t.Check(ExportTypography.Applies(preset) && preset.Signature() != signature, "« une seule couleur » est une option du préréglage : son empreinte change");
            var back = ExportPreset.FromJson(Json.Parse(Json.Write(preset.ToJson())));
            t.Check(back.UniformColor && !ExportPreset.FromJson(Json.Parse("{}")).UniformColor, "…elle s'enregistre et se relit (absente = non)");
            var colored = new TextDocument();
            var plain = new TextParagraph();
            plain.Runs.Add(new TextRun { Text = "Du noir." });
            colored.Paragraphs.Add(plain);
            var mixed = new TextParagraph();
            mixed.Runs.Add(new TextRun { Text = "Du noir, " });
            mixed.Runs.Add(new TextRun { Text = "du rouge", Color = "#C0392B", Bold = true, Highlight = "#FFFF00" });
            colored.Paragraphs.Add(mixed);
            var tuned = ExportTypography.Document(colored, preset);
            t.Check(tuned != colored && tuned.Paragraphs[0] == plain && tuned.Paragraphs[1] != mixed, "à l'export, seul le paragraphe coloré est repris en copie");
            var run = tuned.Paragraphs[1].Runs[1];
            t.Check(run.Color == null && run.Text == "du rouge" && run.Bold == true && run.Highlight == "#FFFF00" && mixed.Runs[1].Color == "#C0392B", "…son passage prend l'encre, garde son gras et son surlignage ; l'écrit, lui, n'a pas bougé");
            var styles = StyleSheet.CreateDefault();
            styles.Styles[0].Color = "#2980B9";
            var sheet = ExportTypography.Styles(styles, preset);
            t.Check(sheet != styles && sheet.Styles[0].Color == null && styles.Styles[0].Color == "#2980B9", "…et un style coloré prend l'encre dans la feuille de l'export, pas dans le projet");
            preset.UniformColor = false;
            t.Check(ExportTypography.Document(colored, preset) == colored, "option coupée : le document part tel quel");
        }
    }
}
