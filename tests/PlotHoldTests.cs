using System;
using System.IO;
using Marabook.Model;
using Marabook.Persistence;

namespace Marabook.Tests
{
    /// <summary>C110 — la prise sur un .plot ouvert (2.0.0, 24/12) : sous Windows, le fichier tenu ne se
    /// déplace ni ne se supprime, il se lit toujours, et un enregistrement passe (la prise se relâche le
    /// temps de l'échange). Ailleurs, la prise ne fait rien — et ne gêne rien.</summary>
    public static class PlotHoldTests
    {
        public static void Run(Harness t)
        {
            var dir = Path.Combine(Path.GetTempPath(), "marabook-hold-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var enabled = PlotHold.Enabled;
            try
            {
                PlotHold.Enabled = true;
                var path = Path.Combine(dir, "projet.plot");
                var project = Project.CreateNew();
                PlotFile.Save(project, path);
                PlotHold.Hold(path);
                t.Equal(PlotHold.Supported ? path : null, PlotHold.HeldPath, "prise : le fichier est tenu sous Windows, rien ailleurs");

                // Le fichier tenu se lit toujours (un client de synchronisation l'envoie).
                var read = false;
                try { using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) read = stream.Length > 0; }
                catch (IOException) { }
                t.Check(read, "prise : le fichier tenu reste lisible");

                var moved = Path.Combine(dir, "ailleurs.plot");
                var refused = false;
                try { File.Move(path, moved); }
                catch (IOException) { refused = true; }
                catch (UnauthorizedAccessException) { refused = true; }
                t.Equal(PlotHold.Supported, refused, "prise : sous Windows, le fichier ouvert ne se déplace pas");
                if (!refused) File.Move(moved, path);

                // Un enregistrement passe : la prise se relâche, puis revient.
                var saved = true;
                try { PlotFile.Save(project, path); }
                catch (Exception) { saved = false; }
                t.Check(saved, "prise : l'enregistrement du projet tenu passe");
                t.Equal(PlotHold.Supported ? path : null, PlotHold.HeldPath, "prise : reprise après l'enregistrement");

                // Pause / Resume s'emboîtent ; un autre chemin ne relâche rien.
                PlotHold.Pause(Path.Combine(dir, "autre.plot"));
                t.Equal(PlotHold.Supported ? path : null, PlotHold.HeldPath, "prise : la pause d'un autre fichier ne relâche pas celui-ci");
                PlotHold.Pause(path);
                PlotHold.Pause(path);
                t.Check(PlotHold.HeldPath == null, "prise : relâchée pendant une pause");
                PlotHold.Resume(path);
                t.Check(PlotHold.HeldPath == null, "prise : encore relâchée tant qu'une pause reste ouverte");
                PlotHold.Resume(path);
                t.Equal(PlotHold.Supported ? path : null, PlotHold.HeldPath, "prise : reprise à la dernière reprise");

                PlotHold.Drop();
                t.Check(PlotHold.HeldPath == null, "prise : lâchée à la fermeture");
                var free = true;
                try { File.Move(path, moved); }
                catch (Exception) { free = false; }
                t.Check(free && File.Exists(moved), "prise : le fichier lâché se déplace");

                PlotHold.Enabled = false;
                PlotHold.Hold(moved);
                t.Check(PlotHold.HeldPath == null, "prise : débrayée, elle ne tient rien");
                PlotHold.Drop();
            }
            finally
            {
                PlotHold.Drop();
                PlotHold.Enabled = enabled;
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }
    }
}
