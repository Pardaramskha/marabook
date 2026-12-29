using System;
using System.Collections.Generic;
using Marabook.Exchange;
using Marabook.History;
using Marabook.Model;
using Marabook.Persistence;

namespace Marabook.Tests
{
    /// <summary>C109 — 2.1.0, les correctifs du 28/12/2026 (Rémi) : le
    /// séparateur de scène entre les écrits d'un export, DEMANDÉ seulement
    /// (éteint d'office : il ajoute des caractères) ; l'état d'un gabarit de
    /// pages, pour l'annuler ; le miroir d'une zone ; le rappel d'une police
    /// récente, marqué dans le sélecteur.</summary>
    public static class Patch2812Tests
    {
        public static void Run(Harness t)
        {
            t.Suite("C109 — 2.1.0 : séparateur de scène à l'export sur demande, gabarits annulables, polices récentes marquées (28/12)");
            Separators(t);
            Gabarits(t);
            Fonts(t);
        }

        private static BinderItem Text(BinderItem parent, string title, string body)
        {
            var item = new BinderItem { Kind = ItemKind.Text, Title = title, Document = TextDocument.FromPlainText(body), Parent = parent };
            item.Page = parent.Book.Template.Clone();
            parent.Children.Add(item);
            return item;
        }

        private static string Flat(TextDocument document)
        {
            var lines = new List<string>();
            foreach (var paragraph in document.Paragraphs)
                lines.Add((paragraph.PageBreakBefore ? "§" : "") + (paragraph.StyleId == StyleSheet.SeparatorId ? "<sep>" : "") + paragraph.ToPlainText());
            return string.Join("|", lines.ToArray());
        }

        private static void Separators(Harness t)
        {
            var project = Project.CreateNew();
            var writings = project.Category(Project.KeyWritings);
            var book = new BinderItem { Kind = ItemKind.Book, Title = "Livre", Book = new BookInfo(), Parent = writings };
            writings.Children.Add(book);
            var one = Text(book, "Un", "Premier écrit.");
            var two = Text(book, "Deux", "Deuxième écrit.");
            var three = Text(book, "Trois", "Troisième écrit.");
            var ids = new List<string> { one.Id, two.Id, three.Id };

            var preset = new ExportPreset { Format = ExportFormats.Docx, ChapterHeadings = false };
            t.Check(!preset.SceneSeparators && !preset.SeparatesTexts, "un préréglage neuf : le séparateur de scène entre les écrits est ÉTEINT");
            foreach (var builtIn in ExportPresets.BuiltIn())
                t.Check(!builtIn.SceneSeparators, "préréglage de la maison « " + builtIn.Name + " » : éteint aussi");

            var segments = ExportFlow.Build(project, ExportPlan.Build(project, ids, preset, null), preset, null);
            t.Equal("Premier écrit.|§Deuxième écrit.|§Troisième écrit.", Flat(segments[0].Document), "une page par écrit : rien entre eux");

            preset.PageBreakPerText = false;
            segments = ExportFlow.Build(project, ExportPlan.Build(project, ids, preset, null), preset, null);
            t.Equal("Premier écrit.|Deuxième écrit.|Troisième écrit.", Flat(segments[0].Document),
                "les écrits s'enchaînent : PLUS de séparateur posé d'office — aucun caractère ajouté au texte");

            preset.SceneSeparators = true;
            t.Check(preset.SeparatesTexts, "l'option cochée, sans saut de page : elle joue");
            segments = ExportFlow.Build(project, ExportPlan.Build(project, ids, preset, null), preset, null);
            var separator = project.Styles.SeparatorFor(book).Content ?? "***";
            t.Equal("Premier écrit.|<sep>" + separator + "|Deuxième écrit.|<sep>" + separator + "|Troisième écrit.", Flat(segments[0].Document),
                "demandé : le séparateur de scène du livre entre deux écrits, ni avant le premier ni après le dernier");

            preset.ChapterHeadings = true;
            segments = ExportFlow.Build(project, ExportPlan.Build(project, ids, preset, null), preset, null);
            t.Equal("Un|Premier écrit.|<sep>" + separator + "|Deux|Deuxième écrit.|<sep>" + separator + "|Trois|Troisième écrit.", Flat(segments[0].Document),
                "avec les titres : le séparateur ferme l'écrit d'avant, le titre vient après lui");
            preset.ChapterHeadings = false;

            preset.PageBreakPerText = true;
            t.Check(!preset.SeparatesTexts, "une page par écrit : l'option ne joue pas, même cochée");
            segments = ExportFlow.Build(project, ExportPlan.Build(project, ids, preset, null), preset, null);
            t.Equal("Premier écrit.|§Deuxième écrit.|§Troisième écrit.", Flat(segments[0].Document), "…et rien n'est ajouté");

            // L'aller-retour et l'empreinte.
            preset.PageBreakPerText = false;
            var back = ExportPreset.FromJson(Json.Parse(Json.Write(preset.ToJson())));
            t.Check(back.SceneSeparators && !back.PageBreakPerText, "le réglage survit à l'enregistrement du préréglage");
            var plain = preset.Clone();
            plain.SceneSeparators = false;
            t.Check(plain.Signature() != preset.Signature(), "il change l'empreinte du préréglage (« modifié »)");
            t.Check(!plain.ToJson().ContainsKey("sceneSeparators"), "éteint, il n'écrit rien");
            var old = plain.ToJson();
            t.Check(!ExportPreset.FromJson(old).SceneSeparators, "un préréglage d'avant la 2.1.0, sans saut de page : il ne pose plus de séparateur");
        }

        private static void Gabarits(Harness t)
        {
            var gabarit = new BinderItem { Kind = ItemKind.PageTemplate, Title = "Roman" };
            var empty = GabaritFile.Capture(gabarit);
            var rich = new TextParagraph { AlignOverride = "right" };
            rich.Runs.Add(new TextRun { Text = "{page}", Bold = true, FontFamily = "Maragsa", FontSize = 16 });
            gabarit.FooterRecto = new HeaderFooter { Rich = rich };
            gabarit.HeaderRecto = new HeaderFooter { Text = "{titre}", Align = "left", Italic = true };
            gabarit.HeaderGapMm = 3;
            gabarit.FooterHideFirst = true;
            gabarit.TemplateColor = "#AA3300";
            var full = GabaritFile.Capture(gabarit);
            t.Check(full != empty, "l'état d'un gabarit change avec ses zones, ses écarts, ses masquages, sa pastille");
            t.Equal(full, GabaritFile.Capture(GabaritFile.Duplicate(gabarit)), "deux gabarits pareils ont le même état");

            var action = new GabaritEditAction(gabarit, empty, full);
            action.Undo();
            t.Check(gabarit.FooterRecto == null && gabarit.HeaderRecto == null && gabarit.HeaderGapMm == 0 && !gabarit.FooterHideFirst && gabarit.TemplateColor == null,
                "annulé : le gabarit revient à l'état d'avant, tout entier");
            t.Equal(empty, GabaritFile.Capture(gabarit), "…au caractère près");
            action.Do();
            t.Equal(full, GabaritFile.Capture(gabarit), "rétabli : l'état d'après, au caractère près");
            t.Check(gabarit.FooterRecto.Rich.Runs[0].FontFamily == "Maragsa" && gabarit.FooterRecto.Rich.Runs[0].Bold == true && gabarit.FooterRecto.Rich.AlignOverride == "right",
                "la police, le gras et l'alignement d'une zone reviennent");
            t.Equal("Roman", gabarit.Title, "le titre du gabarit n'est pas de son état : un renommage a sa propre annulation");

            // Le miroir.
            var mirrored = GabaritFile.Mirror(gabarit.FooterRecto);
            t.Check(mirrored != gabarit.FooterRecto && mirrored.Rich != gabarit.FooterRecto.Rich, "le miroir est une copie");
            t.Check(mirrored.Rich.AlignOverride == "left" && mirrored.Rich.Runs[0].Text == "{page}" && mirrored.Rich.Runs[0].FontFamily == "Maragsa",
                "le folio à droite du recto passe à gauche du verso, même texte, même police");
            t.Equal("right", GabaritFile.Mirror(gabarit.HeaderRecto).Align, "une zone d'avant (champs simples) se retourne aussi");
            var centered = new HeaderFooter { Text = "x", Align = "center" };
            t.Equal("center", GabaritFile.Mirror(centered).Align, "une zone centrée le reste");
            t.Check(GabaritFile.Mirror(null) == null, "une zone vide donne une zone vide");
            var bare = new TextParagraph();
            bare.Runs.Add(new TextRun { Text = "x" });
            t.Equal("right", GabaritFile.Mirror(new HeaderFooter { Rich = bare }).Rich.AlignOverride, "une zone sans alignement posé est à gauche : son miroir est à droite");
        }

        private static void Fonts(Harness t)
        {
            var catalog = new List<string> { "Arial", "Garamond", "Maragsa", "Times New Roman" };
            var slots = FontOrder.Arrange(catalog, new List<string> { "Garamond" }, new List<string> { "Maragsa", "Garamond" }, new List<string>(), 5);
            var seen = new List<string>();
            foreach (var slot in slots) seen.Add(slot.IsSeparator ? "—" : slot.Badge + slot.Name);
            t.Equal("★Garamond|—|" + FontOrder.Slot.RecentBadge + "Maragsa|—|Arial|Garamond|Maragsa|Times New Roman", string.Join("|", seen.ToArray()),
                "une police employée il y a peu : son rappel en tête est MARQUÉ, sa ligne de la liste ne l'est pas — plus deux « Maragsa » pareilles");
            var count = 0;
            foreach (var slot in slots) if (slot.IsRecentCopy) count++;
            t.Equal(1, count, "une favorite n'est pas rappelée une seconde fois comme récente");
        }
    }
}
