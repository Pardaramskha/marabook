using System;
using System.Collections.Generic;
using System.Text;

namespace Marabook.Print
{
    /// <summary>Ce qu'il faut lire d'un fichier de police (TrueType, OpenType, collection .ttc) pour
    /// l'INCORPORER à un projet (2.0.0, 04/12/2026) : est-ce une collection, combien de faces, le nom de
    /// famille, la graisse et l'italique de chacune, est-elle variable — et sortir UNE face d'une
    /// collection en fichier autonome (le moteur de dessin ne charge que la première face d'un flux).
    /// Rien n'est interprété au-delà : les tables sont recopiées telles quelles. Toute lecture hors
    /// bornes rend « rien » (null, 0, faux), jamais d'exception.</summary>
    public static class SfntTools
    {
        public static bool IsCollection(byte[] font)
        {
            return font != null && font.Length >= 12 && font[0] == (byte)'t' && font[1] == (byte)'t' && font[2] == (byte)'c' && font[3] == (byte)'f';
        }

        /// <summary>Vrai pour un fichier qui a l'air d'une police : une collection, du TrueType ou de l'OpenType.</summary>
        public static bool LooksLikeFont(byte[] font)
        {
            if (font == null || font.Length < 12) return false;
            if (IsCollection(font)) return true;
            var tag = U32(font, 0);
            return tag == 0x00010000 || tag == 0x4F54544F /* OTTO */ || tag == 0x74727565 /* true */;
        }

        /// <summary>« .otf » pour des contours CFF, « .ttf » sinon (une face sortie d'une collection est un .ttf ou un .otf).</summary>
        public static string ExtensionOf(byte[] font)
        {
            if (IsCollection(font)) return ".ttc";
            return font != null && font.Length >= 4 && U32(font, 0) == 0x4F54544F ? ".otf" : ".ttf";
        }

        public static int FaceCount(byte[] font)
        {
            if (!LooksLikeFont(font)) return 0;
            if (!IsCollection(font)) return 1;
            var count = (int)U32(font, 8);
            return count < 0 || 12 + (long)count * 4 > font.Length ? 0 : count;
        }

        /// <summary>Où commence le répertoire de tables de la face (0 pour un fichier simple), -1 si elle n'existe pas.</summary>
        private static int DirectoryOf(byte[] font, int face)
        {
            if (face < 0 || face >= FaceCount(font)) return -1;
            if (!IsCollection(font)) return 0;
            var offset = U32(font, 12 + face * 4);
            return offset + 12 > font.Length ? -1 : (int)offset;
        }

        /// <summary>La table de ce nom dans la face : son début et sa longueur, ou faux.</summary>
        private static bool Table(byte[] font, int face, string tag, out int start, out int length)
        {
            start = 0;
            length = 0;
            var directory = DirectoryOf(font, face);
            if (directory < 0) return false;
            var tables = U16(font, directory + 4);
            for (var i = 0; i < tables; i++)
            {
                var record = directory + 12 + i * 16;
                if (record + 16 > font.Length) return false;
                if (font[record] != tag[0] || font[record + 1] != tag[1] || font[record + 2] != tag[2] || font[record + 3] != tag[3]) continue;
                var at = U32(font, record + 8);
                var size = U32(font, record + 12);
                if (at + size > font.Length) return false;
                start = (int)at;
                length = (int)size;
                return true;
            }
            return false;
        }

        /// <summary>Une table « fvar » : un seul fichier pour toutes les graisses.</summary>
        public static bool IsVariable(byte[] font, int face)
        {
            int start, length;
            return Table(font, face, "fvar", out start, out length);
        }

        /// <summary>La graisse de la face (OS/2 usWeightClass), 400 faute de table.</summary>
        public static int WeightOf(byte[] font, int face)
        {
            int start, length;
            if (!Table(font, face, "OS/2", out start, out length) || length < 6) return 400;
            var weight = U16(font, start + 4);
            return weight < 1 || weight > 1000 ? 400 : weight;
        }

        /// <summary>La face est italique ou oblique (OS/2 fsSelection, sinon head macStyle).</summary>
        public static bool ItalicOf(byte[] font, int face)
        {
            int start, length;
            if (Table(font, face, "OS/2", out start, out length) && length >= 64)
            {
                var selection = U16(font, start + 62);
                return (selection & 0x0001) != 0 || (selection & 0x0200) != 0;
            }
            if (Table(font, face, "head", out start, out length) && length >= 46)
                return (U16(font, start + 44) & 0x0002) != 0;
            return false;
        }

        /// <summary>Les noms de famille de la face : la famille typographique (16) et la famille (1),
        /// toutes langues confondues, sans doublon — « EB Garamond », « EB Garamond Medium ».</summary>
        public static List<string> FamilyNames(byte[] font, int face)
        {
            var names = new List<string>();
            int start, length;
            if (!Table(font, face, "name", out start, out length) || length < 6) return names;
            var count = U16(font, start + 2);
            var strings = start + U16(font, start + 4);
            foreach (var wanted in new[] { 16, 1 })
                for (var i = 0; i < count; i++)
                {
                    var record = start + 6 + i * 12;
                    if (record + 12 > start + length) break;
                    if (U16(font, record + 6) != wanted) continue;
                    var platform = U16(font, record);
                    var size = U16(font, record + 8);
                    var at = strings + U16(font, record + 10);
                    if (size == 0 || at + size > font.Length) continue;
                    string text;
                    try
                    {
                        // Windows (3) et Unicode (0) : UTF-16 gros-boutiste ; Macintosh (1) : un octet par caractère.
                        text = platform == 1 ? Encoding.GetEncoding("ISO-8859-1").GetString(font, at, size) : Encoding.BigEndianUnicode.GetString(font, at, size);
                    }
                    catch (Exception) { continue; }
                    text = text.Trim();
                    if (text.Length == 0) continue;
                    var known = false;
                    foreach (var name in names) if (string.Equals(name, text, StringComparison.OrdinalIgnoreCase)) { known = true; break; }
                    if (!known) names.Add(text);
                }
            return names;
        }

        /// <summary>Une face en fichier AUTONOME : le fichier lui-même s'il n'est pas une collection,
        /// sinon ses tables recopiées derrière un répertoire neuf. Null si la face ne se lit pas.</summary>
        public static byte[] Extract(byte[] font, int face)
        {
            var directory = DirectoryOf(font, face);
            if (directory < 0) return null;
            if (!IsCollection(font)) return font;
            var tables = U16(font, directory + 4);
            if (tables == 0 || directory + 12 + tables * 16 > font.Length) return null;
            long total = 12 + tables * 16;
            for (var i = 0; i < tables; i++)
            {
                var record = directory + 12 + i * 16;
                var at = U32(font, record + 8);
                var size = U32(font, record + 12);
                if (at + size > font.Length) return null;
                total += (size + 3) & ~3L;
            }
            if (total > int.MaxValue) return null;
            var result = new byte[total];
            Buffer.BlockCopy(font, directory, result, 0, 12); // version, nombre de tables, aides de recherche
            var cursor = 12 + tables * 16;
            for (var i = 0; i < tables; i++)
            {
                var record = directory + 12 + i * 16;
                var target = 12 + i * 16;
                Buffer.BlockCopy(font, record, result, target, 8); // nom, somme de contrôle
                var at = (int)U32(font, record + 8);
                var size = (int)U32(font, record + 12);
                Put32(result, target + 8, (uint)cursor);
                Put32(result, target + 12, (uint)size);
                Buffer.BlockCopy(font, at, result, cursor, size);
                cursor += (size + 3) & ~3;
            }
            return result;
        }

        /// <summary>La face d'une collection qui répond à ce nom de famille, au plus près de la graisse et
        /// du style voulus ; -1 si aucune ne porte ce nom.</summary>
        public static int FindFace(byte[] font, IEnumerable<string> families, int weight, bool italic)
        {
            var best = -1;
            var bestScore = int.MaxValue;
            var count = FaceCount(font);
            for (var face = 0; face < count; face++)
            {
                var named = false;
                foreach (var name in FamilyNames(font, face))
                {
                    foreach (var family in families)
                        if (!string.IsNullOrEmpty(family) && string.Equals(name, family.Trim(), StringComparison.OrdinalIgnoreCase)) { named = true; break; }
                    if (named) break;
                }
                if (!named) continue;
                var score = Math.Abs(WeightOf(font, face) - weight) + (ItalicOf(font, face) == italic ? 0 : 10000);
                if (score < bestScore) { bestScore = score; best = face; }
            }
            return best;
        }

        private static int U16(byte[] data, int at)
        {
            return at < 0 || at + 2 > data.Length ? 0 : (data[at] << 8) | data[at + 1];
        }

        private static long U32(byte[] data, int at)
        {
            return at < 0 || at + 4 > data.Length ? 0 : ((long)data[at] << 24) | ((long)data[at + 1] << 16) | ((long)data[at + 2] << 8) | data[at + 3];
        }

        private static void Put32(byte[] data, int at, uint value)
        {
            data[at] = (byte)(value >> 24);
            data[at + 1] = (byte)(value >> 16);
            data[at + 2] = (byte)(value >> 8);
            data[at + 3] = (byte)value;
        }
    }
}
