using System;
using System.Collections.Generic;
using System.Threading;

namespace Marabook.Model
{
    /// <summary>DES OCTETS LUS À LA DEMANDE (A10 b, 06/12/2026) — ceux d'une
    /// image du projet, ou de son original d'imprimeur. À l'ouverture d'un
    /// .plot, rien n'est lu : l'image ne garde que son ADRESSE dans le fichier
    /// (chemin, entrée, CRC, taille) et ses octets arrivent la première fois
    /// qu'on les demande — quand son écrit s'ouvre, quand elle part dans un
    /// PDF. Un projet de 500 Mo d'images s'ouvre sans les charger.
    ///
    /// Le même principe que les tuiles des cartes (lot 12, MapTileSet), avec
    /// les mêmes garde-fous :
    /// — à l'enregistrement, une image qui dort est RECOPIÉE par bloc depuis
    ///   son fichier, jamais relue en mémoire, puis reliée au fichier neuf ;
    /// — une image que le projet n'écrit plus (supprimée du texte, mais qu'un
    ///   Ctrl+Z peut ramener) est réveillée AVANT que son fichier ne soit
    ///   réécrit sans elle ;
    /// — une image réveillée reste en mémoire : rien n'est relu deux fois.
    /// Une lecture qui échoue (fichier déplacé, remplacé) rend null, se
    /// compte dans Lost, et sera retentée à la demande suivante.</summary>
    public sealed class StoredBytes
    {
        private sealed class Place
        {
            public string Path, Entry;
            public uint Crc;
            public long Size;
            // Le fichier d'avant (06/12) : une copie du projet enregistrée ailleurs, puis
            // supprimée, ne doit pas emporter l'image — elle se relit là où elle dormait.
            public Place Previous;
        }

        private const int MaxPlaces = 4;

        private static Place Chain(string path, string entry, uint crc, long size, Place before)
        {
            var place = new Place { Path = path, Entry = entry, Crc = crc, Size = size };
            var tail = place;
            var kept = 1;
            for (var old = before; old != null && kept < MaxPlaces; old = old.Previous)
            {
                if (string.Equals(old.Path, path, StringComparison.OrdinalIgnoreCase)) continue; // ce fichier vient d'être réécrit : son ancienne adresse ne vaut plus
                tail.Previous = new Place { Path = old.Path, Entry = old.Entry, Crc = old.Crc, Size = old.Size };
                tail = tail.Previous;
                kept++;
            }
            return place;
        }

        private readonly object _sync = new object();
        private byte[] _bytes;
        private Place _place; // jamais modifié : remplacé d'un bloc

        /// <summary>Le lecteur d'une entrée de .plot (chemin, entrée, CRC, taille) — branché par la persistance.</summary>
        public static Func<string, string, uint, long, byte[]> Reader;

        /// <summary>Les lectures qui ont échoué depuis le lancement (sonde, essais).</summary>
        public static long Lost;

        /// <summary>Les lectures faites sur le disque depuis le lancement (sonde, essais).</summary>
        public static long Reads;

        public byte[] Value
        {
            get
            {
                var bytes = _bytes;
                if (bytes != null) return bytes;
                var place = _place;
                if (place == null) return null;
                var reader = Reader;
                byte[] read = null;
                for (var from = place; from != null && read == null && reader != null; from = from.Previous)
                    read = reader(from.Path, from.Entry, from.Crc, from.Size);
                lock (_sync)
                {
                    if (_bytes != null) return _bytes; // arrivés entre-temps par un autre fil
                    if (read == null)
                    {
                        Interlocked.Increment(ref Lost);
                        return null;
                    }
                    Interlocked.Increment(ref Reads);
                    _bytes = read;
                    return read;
                }
            }
            set
            {
                lock (_sync)
                {
                    _bytes = value;
                    _place = null;
                }
            }
        }

        /// <summary>Les octets SANS LES GARDER (lot E, 07/12) : ceux qui sont en
        /// mémoire, sinon une lecture du fichier que rien ne retient — pour
        /// lire un en-tête ou fabriquer une vignette de toutes les images d'un
        /// projet (la médiathèque) sans les charger toutes pour de bon.
        /// null si la lecture échoue (elle ne compte pas dans Lost).</summary>
        public byte[] Peek()
        {
            var bytes = _bytes;
            if (bytes != null) return bytes;
            var place = _place;
            var reader = Reader;
            if (place == null || reader == null) return null;
            byte[] read = null;
            for (var from = place; from != null && read == null; from = from.Previous)
                read = reader(from.Path, from.Entry, from.Crc, from.Size);
            return read;
        }

        /// <summary>Le poids des octets, sans les lire.</summary>
        public long Length
        {
            get
            {
                var bytes = _bytes;
                if (bytes != null) return bytes.Length;
                var place = _place;
                return place == null ? 0 : place.Size;
            }
        }

        /// <summary>Où dorment les octets, fichier après fichier (diagnostic : sonde, journal).</summary>
        public string Describe()
        {
            if (_bytes != null) return "en mémoire";
            var text = "";
            for (var place = _place; place != null; place = place.Previous)
                text += (text.Length > 0 ? " ; avant : " : "") + place.Path + " › " + place.Entry + " (" + place.Size + " octets" + (System.IO.File.Exists(place.Path) ? "" : ", FICHIER ABSENT") + ")";
            return text.Length > 0 ? text : "nulle part";
        }

        /// <summary>Les octets dorment-ils encore dans leur fichier ?</summary>
        public bool IsAsleep { get { return _bytes == null && _place != null; } }

        /// <summary>À l'ouverture : les octets restent dans ce .plot, à cette entrée.</summary>
        public void PutStored(string path, string entry, uint crc, long size)
        {
            lock (_sync)
            {
                _bytes = null;
                _place = new Place { Path = path, Entry = entry, Crc = crc, Size = size };
            }
            lock (Registry) Registry.Add(new WeakReference<StoredBytes>(this));
        }

        /// <summary>Après un enregistrement : c'est dans CE fichier qu'ils sont désormais. Des octets déjà en mémoire y restent.</summary>
        public void MarkStored(string path, string entry, uint crc, long size)
        {
            bool register;
            lock (_sync)
            {
                register = _place == null && _bytes == null;
                _place = Chain(path, entry, crc, size, _bytes == null ? _place : null);
            }
            if (register) lock (Registry) Registry.Add(new WeakReference<StoredBytes>(this));
        }

        /// <summary>L'adresse d'octets qui dorment ; faux s'ils sont en mémoire (ou s'il n'y en a pas).</summary>
        public bool Asleep(out string path, out string entry, out uint crc, out long size)
        {
            path = entry = null;
            crc = 0;
            size = 0;
            var place = _place;
            if (_bytes != null || place == null) return false;
            path = place.Path;
            entry = place.Entry;
            crc = place.Crc;
            size = place.Size;
            return true;
        }

        public bool SleepsIn(string path, Func<string, string, bool> samePath)
        {
            var place = _place;
            return _bytes == null && place != null && samePath(place.Path, path);
        }

        /// <summary>Ramène les octets en mémoire ; faux s'ils dormaient et n'ont pas pu être lus.</summary>
        public bool Materialize()
        {
            if (!IsAsleep) return true;
            return Value != null;
        }

        // Toutes les adresses posées, tenues faiblement : l'enregistrement y cherche
        // les octets qui dorment dans le fichier qu'il va réécrire.
        private static readonly List<WeakReference<StoredBytes>> Registry = new List<WeakReference<StoredBytes>>();

        /// <summary>Les octets encore en vie qui dorment dans un fichier.</summary>
        public static List<StoredBytes> Sleeping()
        {
            var result = new List<StoredBytes>();
            lock (Registry)
            {
                for (var i = Registry.Count - 1; i >= 0; i--)
                {
                    StoredBytes stored;
                    if (!Registry[i].TryGetTarget(out stored) || !stored.IsAsleep) Registry.RemoveAt(i); // morts ou réveillés : plus rien à surveiller
                    else result.Add(stored);
                }
            }
            return result;
        }
    }
}
