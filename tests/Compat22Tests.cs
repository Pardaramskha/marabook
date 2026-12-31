using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Marabook.Model;
using Marabook.Persistence;

namespace Marabook.Tests
{
    /// <summary>C124 — la compatibilité de la 2.2 (lot F) : un .plot écrit par un Marabook d'avant s'ouvre, se
    /// réenregistre et se rouvre sans rien perdre ; tant que l'auteur ne se sert pas des nouveautés du
    /// correcteur, aucune de leurs clés n'est écrite — le fichier reste celui qu'un Marabook d'avant sait lire.</summary>
    public static class Compat22Tests
    {
        private static readonly string[] NewKeys = { "\"notebook\"", "\"proofSeen\"", "\"coherenceKept\"", "\"printDismissed\"", "\"proofProfile\"", "\"glossary\"" };

        public static void Run(Harness t)
        {
            t.Suite("C124 — compatibilité des .plot avec la 2.2");
            string source = null;
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            for (var i = 0; i < 8 && dir != null && source == null; i++, dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, Path.Combine("assets", Path.Combine("tutoriel", "PROJET-TEST.plot")));
                if (File.Exists(candidate)) source = candidate;
            }
            if (source == null) { t.Info("projet d'exemple introuvable : vérification sautée"); return; }
            var path = Path.Combine(Path.GetTempPath(), "marabook-test-compat-" + Guid.NewGuid().ToString("N") + ".plot");
            try
            {
                var old = PlotFile.Load(source);
                var before = Count(old);
                t.Check(before.Key > 10 && before.Value > 100, "le projet d'exemple, écrit par un Marabook d'avant (format " + old.LoadedFormatVersion + "), s'ouvre : " + before.Key + " éléments, " + before.Value + " mots");
                PlotFile.Save(old, path);
                var again = PlotFile.Load(path);
                var after = Count(again);
                t.Check(after.Key == before.Key && after.Value == before.Value, "réenregistré puis rouvert : mêmes éléments, mêmes mots (" + after.Key + ", " + after.Value + ")");
                t.Check(again.Notebook.Count == 0 && again.ProofSeen.Count == 0 && again.CoherenceKept.Count == 0 && again.Glossary.Count == 0, "…sans carnet, sans mémoire d'analyse, sans paire gardée, sans glossaire");
                // Le glossaire du livre fait l'aller-retour, et sa clé n'est écrite que s'il sert.
                again.Glossary.Add(new GlossaryEntry { Right = "détente", Wrong = "gâchette" });
                PlotFile.Save(again, path);
                var withGlossary = PlotFile.Load(path);
                t.Check(withGlossary.Glossary.Count == 1 && withGlossary.Glossary[0].Right == "détente" && withGlossary.Glossary[0].Wrong == "gâchette" && Manifest(path).Contains("\"glossary\""),
                    "le glossaire du livre s'enregistre et se relit");
                withGlossary.Glossary.Clear();
                PlotFile.Save(withGlossary, path);
                var manifest = Manifest(path);
                var written = new List<string>();
                foreach (var key in NewKeys) if (manifest.Contains(key)) written.Add(key);
                t.Check(manifest.Length > 0 && written.Count == 0, "aucune clé de la 2.2 n'est écrite tant qu'elle ne sert pas (" + string.Join(", ", written.ToArray()) + ")");
                t.Check(manifest.Contains("\"version\":50") || manifest.Contains("\"version\": 50"), "le format du fichier est le 50 : un Marabook d'avant l'ouvre en lecture seule");
            }
            finally { try { File.Delete(path); } catch (Exception) { } }
        }

        private static KeyValuePair<int, int> Count(Project project)
        {
            var items = 0;
            var words = 0;
            foreach (var item in project.AllItems())
            {
                items++;
                if (item.Kind != ItemKind.Text || item.Document == null) continue;
                foreach (var paragraph in item.Document.Paragraphs)
                    words += (paragraph.ToPlainText() ?? "").Split(new[] { ' ', '\u00A0', '\t' }, StringSplitOptions.RemoveEmptyEntries).Length;
            }
            return new KeyValuePair<int, int>(items, words);
        }

        private static string Manifest(string path)
        {
            using (var archive = ZipFile.OpenRead(path))
            {
                var entry = archive.GetEntry("manifest.json");
                if (entry == null) return "";
                using (var reader = new StreamReader(entry.Open(), Encoding.UTF8)) return reader.ReadToEnd();
            }
        }
    }
}
