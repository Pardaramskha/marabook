using System;
using System.Collections.Generic;
using System.IO;
using Marabook.Settings;

namespace Marabook.Tests
{
    /// <summary>C113 — 2.0.0 (26/12) : la Pile se souvient de ses sections. À la toute
    /// première ouverture, « Outils » est repliée ; ensuite l'application retrouve
    /// l'état laissé par l'utilisateur, ouvert ou fermé.</summary>
    public static class PileSectionsTests
    {
        public static void Run(Harness t)
        {
            t.Suite("C113 — la Pile se souvient de ses sections : première ouverture, état laissé, ancien fichier, nom inconnu");
            var before = AppSettings.PileCollapsed;
            var known = new List<string> { "Écriture", "Encyclopédie", "Structure", "Univers", "Outils" };
            var dir = Path.Combine(Path.GetTempPath(), "marabook-pile-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(dir);
                AppSettings.PathOverride = Path.Combine(dir, "settings.json");
                AppSettings.PileCollapsed = null;
                var start = AppSettings.PileCollapsedAtStart(known);
                t.Check(start.Count == 1 && start[0] == "Outils", "toute première ouverture : seule « Outils » est repliée");
                AppSettings.Save();
                t.Check(!File.ReadAllText(AppSettings.PathOverride).Contains("pileCollapsed"), "tant que l'utilisateur n'a touché à rien, la clé ne s'écrit pas");
                AppSettings.PileCollapsed = new List<string> { "x" };
                AppSettings.Load();
                t.Check(AppSettings.PileCollapsed == null, "un fichier de réglages sans la clé (ancien) se lit comme une première ouverture");

                // — l'utilisateur ouvre Outils
                AppSettings.RememberPileSection("Outils", false, known);
                t.Check(AppSettings.PileCollapsed != null && AppSettings.PileCollapsed.Count == 0, "Outils ouverte d'un clic : plus rien n'est replié");
                AppSettings.Save();
                t.Check(File.ReadAllText(AppSettings.PathOverride).Contains("\"pileCollapsed\""), "« tout ouvert » s'écrit : c'est un état laissé, pas une première ouverture");
                AppSettings.PileCollapsed = null;
                AppSettings.Load();
                t.Check(AppSettings.PileCollapsed != null && AppSettings.PileCollapsedAtStart(known).Count == 0, "relancée, l'application retrouve Outils ouverte");

                // — il la referme, et replie Structure
                AppSettings.RememberPileSection("Outils", true, known);
                AppSettings.RememberPileSection("Structure", true, known);
                AppSettings.Save();
                AppSettings.PileCollapsed = null;
                AppSettings.Load();
                start = AppSettings.PileCollapsedAtStart(known);
                t.Check(start.Count == 2 && start.Contains("Outils") && start.Contains("Structure"), "refermée, puis Structure repliée : les deux reviennent repliées");
                AppSettings.RememberPileSection("Structure", false, known);
                start = AppSettings.PileCollapsedAtStart(known);
                t.Check(start.Count == 1 && start[0] == "Outils", "rouvrir Structure ne touche pas à Outils");

                // — un nom inconnu est ignoré
                AppSettings.PileCollapsed = new List<string> { "Outils", "Section d'une autre version", "Outils" };
                start = AppSettings.PileCollapsedAtStart(known);
                t.Check(start.Count == 1 && start[0] == "Outils", "un nom de section inconnu est ignoré, un doublon aussi");
                AppSettings.RememberPileSection("Univers", true, known);
                t.Check(AppSettings.PileCollapsed.Count == 2 && !AppSettings.PileCollapsed.Contains("Section d'une autre version"), "…et ne survit pas au clic suivant");
            }
            finally
            {
                AppSettings.PathOverride = null;
                AppSettings.PileCollapsed = before;
                try { Directory.Delete(dir, true); } catch { }
            }
        }
    }
}
