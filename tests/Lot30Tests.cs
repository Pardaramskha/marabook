using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Marabook.Model;
using Marabook.Print;
using Marabook.Settings;

namespace Marabook.Tests
{
    /// <summary>C91 — 2.0.0, lot 30 (22/11) : ce que le lot met dans le cœur —
    /// la palette nommée (couleurs d'origine, couleurs personnalisées, reprise
    /// de celles d'un projet) et les réglages d'accessibilité. 24/12 (la
    /// Toolbox) : les listes de pages, le compacteur de PDF et le verrou par
    /// mot de passe sont partis dans le DLC « Toolbox », et leurs tests avec
    /// eux (marabook-dlc-toolbox, tests/PdfOperationTests.cs).</summary>
    public static class Lot30Tests
    {
        public static void Run(Harness t)
        {
            t.Suite("C91 — lot 30 : palette nommée, accessibilité");
            Palette(t);
            Access(t);
        }

        // ------------------------------------------------------------ l'accessibilité (22/11)

        private static void Access(Harness t)
        {
            t.Check(AppSettings.ClampZoom(1) == 1.0 && AppSettings.ClampZoom(0.2) == 1.0 && AppSettings.ClampZoom(double.NaN) == 1.0 && AppSettings.ClampZoom(9) == 2.0, "le zoom de l'interface tient entre 100 et 200 %");
            t.Check(AppSettings.ClampZoom(1.23) == 1.25 && AppSettings.ClampZoom(1.52) == 1.5 && AppSettings.ClampZoom(1.98) == 2.0, "…par pas de 5 %");
        }

        // ------------------------------------------------------------ la palette

        private static void Palette(Harness t)
        {
            var customBefore = new List<PaletteColor>(ColorPalette.Custom);
            var dismissedBefore = new List<string>(ColorPalette.Dismissed);
            try
            {
                ColorPalette.Custom.Clear();
                ColorPalette.Dismissed.Clear();
                t.Equal("Indigo", ColorPalette.Label("#5B67D8"), "une couleur d'origine paraît sous son nom");
                t.Equal("Rouge", ColorPalette.Label("#c0392b"), "…quelle que soit la casse de son code");
                t.Equal("#123456", ColorPalette.Label("#123456"), "une couleur inconnue garde son code");
                t.Equal("Sarcelle — #16A085", ColorPalette.Describe("#16a085"), "l'infobulle donne le nom et le code");
                var names = new HashSet<string>();
                var allNamed = true;
                var count = 0;
                foreach (var group in ColorPalette.Groups)
                    foreach (var color in group.Colors)
                    {
                        count++;
                        if (string.IsNullOrWhiteSpace(color.Name) || ColorPalette.Normalize(color.Hex) != color.Hex) allNamed = false;
                        names.Add(group.Name + "/" + color.Name);
                    }
                t.Check(allNamed && names.Count == count && count >= 30 && ColorPalette.Groups.Length == 4, "quatre nuanciers d'origine, chaque couleur nommée, sans doublon de nom dans un nuancier (" + count + " couleurs)");
                t.Check(ColorPalette.Normalize("5b67d8") == "#5B67D8" && ColorPalette.Normalize("#5B67D") == null && ColorPalette.Normalize("rouge") == null && ColorPalette.Normalize(null) == null, "un code se normalise (« #RRGGBB »), ou n'en est pas un");

                var changes = 0;
                Action counter = delegate { changes++; };
                ColorPalette.Changed += counter;
                try
                {
                    var mine = ColorPalette.Add("#1b6e5a", "  Vert sapin ");
                    t.Check(mine != null && mine.Hex == "#1B6E5A" && mine.Name == "Vert sapin" && ColorPalette.Label("#1B6E5A") == "Vert sapin" && changes == 1, "une couleur ajoutée entre dans la palette, sous son nom");
                    t.Check(ColorPalette.Add("#1B6E5A", null) == mine && ColorPalette.Custom.Count == 1 && ColorPalette.Add("pas une couleur", "x") == null, "l'ajouter deux fois ne la double pas ; un mauvais code est refusé");
                    var second = ColorPalette.Add("#222222", "");
                    t.Check(ColorPalette.Custom[0] == second && ColorPalette.Label("#222222") == "#222222", "une couleur sans nom se dit par son code ; la dernière ajoutée vient en tête");
                    t.Check(!ColorPalette.Recolor(second, "#1B6E5A") && ColorPalette.Recolor(second, "#333333") && ColorPalette.FindCustom("#222222") == null, "changer le code d'une couleur : refusé si une autre l'a déjà");
                    ColorPalette.Rename(mine, "Sapin");
                    t.Equal("Sapin", ColorPalette.Label("#1b6e5a"), "renommée, elle change de nom partout");
                    // Une couleur d'origine renommée par l'auteur : son nom à lui l'emporte.
                    var indigo = ColorPalette.Add("#5B67D8", "Bleu de travail");
                    t.Check(ColorPalette.Label("#5B67D8") == "Bleu de travail" && ColorPalette.IsDefault("#5B67D8"), "une couleur d'origine peut recevoir un nom à soi");
                    ColorPalette.Remove(indigo);
                    t.Equal("Indigo", ColorPalette.Label("#5B67D8"), "…retirée, elle retrouve son nom d'origine");

                    // Les couleurs d'un projet d'avant la palette.
                    t.Check(ColorPalette.Absorb(new[] { "#abcdef", "#1B6E5A", "n'importe quoi" }) && ColorPalette.FindCustom("#ABCDEF") != null && ColorPalette.Custom.Count == 3, "les couleurs personnalisées d'un projet sont reprises : les inconnues seulement");
                    t.Check(!ColorPalette.Absorb(new[] { "#ABCDEF" }), "…une seule fois");
                    ColorPalette.Remove(ColorPalette.FindCustom("#ABCDEF"));
                    t.Check(!ColorPalette.Absorb(new[] { "#ABCDEF" }) && ColorPalette.FindCustom("#ABCDEF") == null, "une couleur retirée ne revient pas d'elle-même à la prochaine ouverture du projet");
                    t.Check(ColorPalette.Add("#ABCDEF", "Ciel d'hiver") != null && !ColorPalette.Dismissed.Contains("#ABCDEF"), "…mais on peut la rajouter");

                    // L'aller-retour par les réglages.
                    ColorPalette.Remove(ColorPalette.FindCustom("#333333"));
                    var json = Json.Write(new Dictionary<string, object> { { "palette", ColorPalette.ToJson() }, { "gone", new List<object>(new List<string>(ColorPalette.Dismissed).ToArray()) } });
                    var order = ColorPalette.Custom[0].Hex + " " + ColorPalette.Custom[1].Hex;
                    ColorPalette.Custom.Clear();
                    ColorPalette.Dismissed.Clear();
                    var root = Json.Parse(json);
                    ColorPalette.FromJson(Json.Field(root, "palette"), Json.Field(root, "gone"));
                    t.Check(ColorPalette.Custom.Count == 2 && ColorPalette.Custom[0].Hex + " " + ColorPalette.Custom[1].Hex == order && ColorPalette.Label("#ABCDEF") == "Ciel d'hiver" && ColorPalette.Dismissed.Contains("#333333"), "la palette se range dans les réglages et s'en relit : couleurs, noms, ordre, couleurs retirées");
                    ColorPalette.FromJson(Json.Parse("[{\"hex\":\"zzz\"},{\"hex\":\"#010203\",\"name\":\"A\"},{\"hex\":\"#010203\",\"name\":\"B\"},42]"), null);
                    t.Check(ColorPalette.Custom.Count == 1 && ColorPalette.Custom[0].Name == "A", "des réglages abîmés ne cassent rien : les entrées illisibles et les doublons tombent");
                }
                finally { ColorPalette.Changed -= counter; }
                t.Check(changes > 8, "chaque changement de la palette s'annonce (" + changes + ")");
            }
            finally
            {
                ColorPalette.Custom.Clear();
                ColorPalette.Custom.AddRange(customBefore);
                ColorPalette.Dismissed.Clear();
                foreach (var hex in dismissedBefore) ColorPalette.Dismissed.Add(hex);
            }
        }
    }
}
