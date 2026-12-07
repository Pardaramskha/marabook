using System;
using System.Collections.Generic;
using System.IO;

namespace Marabook.Model
{
    /// <summary>LES IMAGES LIÉES (lot E des images, E3, 07/12/2026). Une image
    /// d'écrit peut garder le CHEMIN du fichier dont elle vient : Marabook
    /// voit alors que ce fichier a changé (retouché dans un autre logiciel,
    /// réexporté par l'illustratrice) et propose de le reprendre — partout
    /// où l'image est posée, placements, cadres et légendes gardés.
    ///
    /// Le lien est EN OPTION et ne remplace rien : l'image reste entière dans
    /// le .plot, le projet s'ouvre et s'exporte sans le fichier. Le lien ne
    /// porte qu'un chemin, une date et un poids — l'état se lit sans ouvrir
    /// le fichier.</summary>
    public static class ImageLinks
    {
        public const int None = 0;     // pas de lien
        public const int Fresh = 1;    // le fichier est celui qu'on a pris
        public const int Changed = 2;  // le fichier a changé depuis
        public const int Missing = 3;  // le fichier n'est plus là

        /// <summary>Lie l'image à ce fichier, tel qu'il est maintenant.</summary>
        public static void Link(ProjectImage image, string path)
        {
            if (image == null || string.IsNullOrEmpty(path)) return;
            image.LinkPath = path;
            long time, size;
            Stamp(path, out time, out size);
            image.LinkTime = time;
            image.LinkSize = size;
        }

        public static void Unlink(ProjectImage image)
        {
            if (image == null) return;
            image.LinkPath = null;
            image.LinkTime = 0;
            image.LinkSize = 0;
        }

        /// <summary>La date (ticks UTC) et le poids d'un fichier ; faux s'il n'est pas lisible.</summary>
        public static bool Stamp(string path, out long time, out long size)
        {
            time = 0;
            size = 0;
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists) return false;
                time = info.LastWriteTimeUtc.Ticks;
                size = info.Length;
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>Où en est le lien d'une image. Une date qui diffère de
        /// moins de deux secondes avec le même poids ne compte pas : une clé
        /// USB ou un dossier synchronisé arrondissent les dates.</summary>
        public static int StateOf(ProjectImage image)
        {
            if (image == null || !image.IsLinked) return None;
            long time, size;
            if (!Stamp(image.LinkPath, out time, out size)) return Missing;
            if (size != image.LinkSize) return Changed;
            return Math.Abs(time - image.LinkTime) > 2 * TimeSpan.TicksPerSecond ? Changed : Fresh;
        }

        public static string StateLabel(int state)
        {
            switch (state)
            {
                case Fresh: return "Lien à jour";
                case Changed: return "Fichier modifié";
                case Missing: return "Fichier introuvable";
                default: return "";
            }
        }

        /// <summary>Les images UTILISÉES dont le fichier lié a changé (leurs identifiants).</summary>
        public static List<string> ChangedIds(Project project)
        {
            var changed = new List<string>();
            if (project == null) return changed;
            HashSet<string> used = null;
            foreach (var pair in project.Images)
            {
                if (pair.Value == null || !pair.Value.IsLinked) continue;
                if (used == null) used = project.UsedImageIds();
                if (used.Contains(pair.Key) && StateOf(pair.Value) == Changed) changed.Add(pair.Key);
            }
            return changed;
        }

        /// <summary>Le projet a-t-il au moins une image liée ? (Rien n'est regardé sur le disque.)</summary>
        public static bool Any(Project project)
        {
            if (project == null) return false;
            foreach (var pair in project.Images)
                if (pair.Value != null && pair.Value.IsLinked) return true;
            return false;
        }
    }
}
