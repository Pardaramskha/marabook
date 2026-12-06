using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace Marabook.Model
{
    /// <summary>Une image TIFF décodée : ses pixels RVBA (8 bits, alpha non
    /// prémultiplié), ligne après ligne.</summary>
    public sealed class TiffImage
    {
        public int Width, Height;
        public byte[] Rgba;
        public bool HasAlpha;
        /// <summary>L'image d'origine était en CMJN (convertie en RVB pour l'écran).</summary>
        public bool WasCmyk;
        /// <summary>Elle portait 16 bits par composante (ramenés à 8).</summary>
        public bool Was16Bit;
        /// <summary>LES ENCRES D'ORIGINE d'un TIFF CMJN (A8, 06/12) : quatre
        /// octets par pixel — cyan, magenta, jaune, noir, 255 = aplat —, tels
        /// que le fichier les porte. Rempli par DecodeInks seulement.</summary>
        public byte[] Cmyk;
    }

    /// <summary>LE DÉCODEUR TIFF (lot A des images, 05/12/2026). Le TIFF est le
    /// format des scans et des illustrations qu'on envoie à l'imprimeur, et le
    /// moteur graphique de Marabook (Skia) ne le lit pas : avant ce lot, une
    /// image .tif entrait dans le projet et restait un cadre vide. Ce décodeur
    /// lit le TIFF « de base » et ses variantes courantes : octets dans les
    /// deux ordres, bandes ou tuiles, sans compression, LZW, Deflate ou
    /// PackBits, prédicteur horizontal, 8 ou 16 bits, gris, palette, RVB ou
    /// CMJN, avec ou sans alpha. Le JPEG dans un TIFF, le BigTIFF et les plans
    /// séparés ne sont pas lus : Decode rend alors null et l'import le dit.
    /// Zéro dépendance, comme le reste.</summary>
    public static class Tiff
    {
        public static bool IsTiff(byte[] b)
        {
            if (b == null || b.Length < 8) return false;
            return (b[0] == 'I' && b[1] == 'I' && b[2] == 42 && b[3] == 0)
                || (b[0] == 'M' && b[1] == 'M' && b[2] == 0 && b[3] == 42);
        }

        public static bool TryReadSize(byte[] b, out int width, out int height)
        {
            width = 0;
            height = 0;
            try
            {
                var reader = new Reader(b);
                var tags = reader.ReadDirectory();
                if (tags == null) return false;
                width = (int)reader.First(tags, 256, 0);
                height = (int)reader.First(tags, 257, 0);
                return width > 0 && height > 0;
            }
            catch (Exception) { return false; }
        }

        /// <summary>L'image décodée, ou null (pas un TIFF, variante non lue,
        /// fichier abîmé, ou image déraisonnablement grande).</summary>
        public static TiffImage Decode(byte[] b)
        {
            if (!IsTiff(b)) return null;
            try { return DecodeCore(b, false); }
            catch (Exception) { return null; }
        }

        /// <summary>Un TIFF CMJN décodé AVEC ses encres d'origine (A8, 06/12) :
        /// le PDF pour l'imprimeur les écrit telles quelles, au lieu de
        /// séparer une seconde fois le RVB que l'écran montre. Null pour tout
        /// autre TIFF, ou une variante non lue.</summary>
        public static TiffImage DecodeInks(byte[] b)
        {
            if (!IsCmyk(b)) return null;
            try { return DecodeCore(b, true); }
            catch (Exception) { return null; }
        }

        /// <summary>Ce TIFF est-il en CMJN (encres séparées) ?</summary>
        public static bool IsCmyk(byte[] b)
        {
            if (!IsTiff(b)) return false;
            try
            {
                var reader = new Reader(b);
                var tags = reader.ReadDirectory();
                return tags != null && reader.First(tags, 262, 1) == 5 && reader.First(tags, 277, 1) >= 4;
            }
            catch (Exception) { return false; }
        }

        /// <summary>Le profil ICC que le TIFF porte (balise 34675), ou null.</summary>
        public static byte[] ReadIccProfile(byte[] b)
        {
            if (!IsTiff(b)) return null;
            try
            {
                var reader = new Reader(b);
                var tags = reader.ReadDirectory();
                Entry entry;
                if (tags == null || !tags.TryGetValue(34675, out entry) || entry.Count < 132 || entry.Count > 16 * 1024 * 1024) return null;
                var profile = new byte[entry.Count];
                Buffer.BlockCopy(b, entry.ValueOffset, profile, 0, profile.Length);
                return profile;
            }
            catch (Exception) { return null; }
        }

        private sealed class Entry
        {
            public int Type;
            public long Count;
            public int ValueOffset; // où lire les valeurs (dans l'entrée, ou ailleurs)
        }

        private sealed class Reader
        {
            public readonly byte[] B;
            public readonly bool Little;

            public Reader(byte[] bytes)
            {
                B = bytes;
                Little = bytes[0] == 'I';
            }

            public int U16(int o) { return Little ? B[o] | (B[o + 1] << 8) : (B[o] << 8) | B[o + 1]; }

            public long U32(int o)
            {
                return Little
                    ? (uint)(B[o] | (B[o + 1] << 8) | (B[o + 2] << 16) | (B[o + 3] << 24))
                    : (uint)((B[o] << 24) | (B[o + 1] << 16) | (B[o + 2] << 8) | B[o + 3]);
            }

            public Dictionary<int, Entry> ReadDirectory()
            {
                var ifd = U32(4);
                if (ifd < 8 || ifd + 2 > B.Length) return null;
                var count = U16((int)ifd);
                var tags = new Dictionary<int, Entry>();
                for (var k = 0; k < count; k++)
                {
                    var at = (int)ifd + 2 + 12 * k;
                    if (at + 12 > B.Length) break;
                    var entry = new Entry { Type = U16(at + 2), Count = U32(at + 4) };
                    var size = entry.Type == 3 ? 2 : entry.Type == 4 ? 4 : entry.Type == 1 || entry.Type == 2 || entry.Type == 6 || entry.Type == 7 ? 1 : entry.Type == 5 ? 8 : 0;
                    if (size == 0) continue;
                    entry.ValueOffset = size * entry.Count <= 4 ? at + 8 : (int)U32(at + 8);
                    if (entry.ValueOffset < 0 || entry.ValueOffset + size * entry.Count > B.Length) continue;
                    tags[U16(at)] = entry;
                }
                return tags;
            }

            public long Value(Entry entry, long index)
            {
                switch (entry.Type)
                {
                    case 3: return U16(entry.ValueOffset + (int)index * 2);
                    case 4: return U32(entry.ValueOffset + (int)index * 4);
                    default: return B[entry.ValueOffset + (int)index];
                }
            }

            public long First(Dictionary<int, Entry> tags, int tag, long fallback)
            {
                Entry entry;
                return tags.TryGetValue(tag, out entry) && entry.Count > 0 ? Value(entry, 0) : fallback;
            }

            public long[] All(Dictionary<int, Entry> tags, int tag)
            {
                Entry entry;
                if (!tags.TryGetValue(tag, out entry)) return new long[0];
                var values = new long[entry.Count];
                for (long i = 0; i < entry.Count; i++) values[i] = Value(entry, i);
                return values;
            }
        }

        private static TiffImage DecodeCore(byte[] b, bool keepInks)
        {
            var reader = new Reader(b);
            var tags = reader.ReadDirectory();
            if (tags == null) return null;
            var width = (int)reader.First(tags, 256, 0);
            var height = (int)reader.First(tags, 257, 0);
            if (width <= 0 || height <= 0 || (long)width * height > 400L * 1000 * 1000) return null;
            var compression = (int)reader.First(tags, 259, 1);
            var photometric = (int)reader.First(tags, 262, 1);
            var samples = (int)reader.First(tags, 277, 1);
            var planar = (int)reader.First(tags, 284, 1);
            var predictor = (int)reader.First(tags, 317, 1);
            var fillOrder = (int)reader.First(tags, 266, 1);
            var bitsAll = reader.All(tags, 258);
            var bits = bitsAll.Length == 0 ? 1 : (int)bitsAll[0];
            foreach (var value in bitsAll) if (value != bits) return null; // composantes de tailles mêlées
            if (bits != 8 && bits != 16) return null;                       // ni 1 bit (trait), ni 32 (flottant)
            if (planar != 1 && samples > 1) return null;
            if (fillOrder != 1) return null;
            if (compression != 1 && compression != 5 && compression != 8 && compression != 32946 && compression != 32773) return null;
            if (predictor != 1 && predictor != 2) return null;

            int colors; // composantes de couleur, hors alpha
            switch (photometric)
            {
                case 0: case 1: case 3: colors = 1; break;
                case 2: colors = 3; break;
                case 5: colors = 4; break;
                default: return null; // YCbCr, Lab…
            }
            if (samples < colors) return null;
            var extra = reader.All(tags, 338);
            var hasAlpha = samples > colors && extra.Length > 0 && (extra[0] == 1 || extra[0] == 2);
            var premultiplied = hasAlpha && extra[0] == 1;
            long[] palette = photometric == 3 ? reader.All(tags, 320) : null;
            if (photometric == 3 && (bits != 8 || palette.Length < 3 * 256)) return null;

            var bytesPerSample = bits / 8;
            var pixelBytes = samples * bytesPerSample;
            var image = new TiffImage
            {
                Width = width,
                Height = height,
                Rgba = new byte[width * height * 4],
                HasAlpha = hasAlpha,
                WasCmyk = photometric == 5,
                Was16Bit = bits == 16
            };
            if (keepInks && photometric == 5) image.Cmyk = new byte[width * height * 4];

            // Bandes ou tuiles : des blocs de (blockW × blockH) pixels, rangés de gauche à droite puis de haut en bas.
            var tiled = tags.ContainsKey(322);
            int blockW, blockH;
            long[] offsets, counts;
            if (tiled)
            {
                blockW = (int)reader.First(tags, 322, 0);
                blockH = (int)reader.First(tags, 323, 0);
                offsets = reader.All(tags, 324);
                counts = reader.All(tags, 325);
            }
            else
            {
                blockW = width;
                blockH = (int)Math.Min(height, reader.First(tags, 278, height));
                offsets = reader.All(tags, 273);
                counts = reader.All(tags, 279);
            }
            if (blockW <= 0 || blockH <= 0 || offsets.Length == 0) return null;
            var across = (width + blockW - 1) / blockW;
            var down = (height + blockH - 1) / blockH;
            if (offsets.Length < across * down) return null;

            for (var index = 0; index < across * down; index++)
            {
                var offset = offsets[index];
                // Sans compression et sans table des tailles (vieux fichiers à une bande) : jusqu'au bout.
                var count = index < counts.Length ? counts[index] : b.Length - offset;
                if (offset < 0 || count <= 0 || offset + count > b.Length) return null;
                var rows = tiled ? blockH : Math.Min(blockH, height - index * blockH);
                var expected = blockW * rows * pixelBytes;
                var data = Unpack(b, (int)offset, (int)count, compression, expected);
                if (data == null || data.Length < expected) return null;
                if (predictor == 2) Undifference(data, blockW, rows, samples, bytesPerSample, reader.Little);
                var originX = (index % across) * blockW;
                var originY = (index / across) * blockH;
                for (var y = 0; y < rows; y++)
                {
                    var targetY = originY + y;
                    if (targetY >= height) break;
                    for (var x = 0; x < blockW; x++)
                    {
                        var targetX = originX + x;
                        if (targetX >= width) break;
                        Convert(data, (y * blockW + x) * pixelBytes, bytesPerSample, reader.Little, photometric, colors,
                            hasAlpha, premultiplied, palette, image.Rgba, (targetY * width + targetX) * 4, image.Cmyk);
                    }
                }
            }
            return image;
        }

        /// <summary>Une composante en 8 bits (l'octet fort d'une composante de 16 bits).</summary>
        private static int Sample(byte[] data, int at, int bytesPerSample, bool little)
        {
            if (bytesPerSample == 1) return data[at];
            return little ? data[at + 1] : data[at];
        }

        private static void Convert(byte[] data, int at, int bytesPerSample, bool little, int photometric, int colors,
            bool hasAlpha, bool premultiplied, long[] palette, byte[] rgba, int o, byte[] inks = null)
        {
            int r, g, bl;
            var first = Sample(data, at, bytesPerSample, little);
            switch (photometric)
            {
                case 0: r = g = bl = 255 - first; break;  // le blanc vaut zéro
                case 1: r = g = bl = first; break;
                case 3:
                    r = (int)(palette[first] >> 8);
                    g = (int)(palette[256 + first] >> 8);
                    bl = (int)(palette[512 + first] >> 8);
                    break;
                case 5:
                    {
                        // CMJN vers RVB pour l'ÉCRAN, par la formule simple (le PDF, lui, repart du RVB obtenu).
                        var c = first;
                        var m = Sample(data, at + bytesPerSample, bytesPerSample, little);
                        var y = Sample(data, at + 2 * bytesPerSample, bytesPerSample, little);
                        var k = Sample(data, at + 3 * bytesPerSample, bytesPerSample, little);
                        if (inks != null) { inks[o] = (byte)c; inks[o + 1] = (byte)m; inks[o + 2] = (byte)y; inks[o + 3] = (byte)k; }
                        r = (255 - c) * (255 - k) / 255;
                        g = (255 - m) * (255 - k) / 255;
                        bl = (255 - y) * (255 - k) / 255;
                        break;
                    }
                default:
                    r = first;
                    g = Sample(data, at + bytesPerSample, bytesPerSample, little);
                    bl = Sample(data, at + 2 * bytesPerSample, bytesPerSample, little);
                    break;
            }
            var alpha = hasAlpha ? Sample(data, at + colors * bytesPerSample, bytesPerSample, little) : 255;
            if (premultiplied && alpha > 0 && alpha < 255)
            {
                r = Math.Min(255, r * 255 / alpha);
                g = Math.Min(255, g * 255 / alpha);
                bl = Math.Min(255, bl * 255 / alpha);
            }
            rgba[o] = (byte)r;
            rgba[o + 1] = (byte)g;
            rgba[o + 2] = (byte)bl;
            rgba[o + 3] = (byte)alpha;
        }

        /// <summary>Le prédicteur horizontal : chaque composante est stockée
        /// comme sa différence avec celle du pixel de gauche.</summary>
        private static void Undifference(byte[] data, int width, int rows, int samples, int bytesPerSample, bool little)
        {
            var rowBytes = width * samples * bytesPerSample;
            for (var y = 0; y < rows; y++)
            {
                var row = y * rowBytes;
                if (bytesPerSample == 1)
                {
                    for (var i = samples; i < rowBytes; i++)
                        data[row + i] = (byte)(data[row + i] + data[row + i - samples]);
                    continue;
                }
                var step = samples * 2;
                for (var i = step; i + 1 < rowBytes; i += 2)
                {
                    var at = row + i;
                    var current = little ? data[at] | (data[at + 1] << 8) : (data[at] << 8) | data[at + 1];
                    var before = little ? data[at - step] | (data[at - step + 1] << 8) : (data[at - step] << 8) | data[at - step + 1];
                    var sum = (current + before) & 0xFFFF;
                    if (little) { data[at] = (byte)sum; data[at + 1] = (byte)(sum >> 8); }
                    else { data[at] = (byte)(sum >> 8); data[at + 1] = (byte)sum; }
                }
            }
        }

        private static byte[] Unpack(byte[] b, int offset, int count, int compression, int expected)
        {
            switch (compression)
            {
                case 1:
                    {
                        var raw = new byte[Math.Max(expected, count)];
                        Buffer.BlockCopy(b, offset, raw, 0, count);
                        return raw;
                    }
                case 5: return Lzw(b, offset, count, expected);
                case 32773: return PackBits(b, offset, count, expected);
                default: return Inflate(b, offset, count, expected);
            }
        }

        private static byte[] Inflate(byte[] b, int offset, int count, int expected)
        {
            if (count < 6) return null;
            var output = new byte[expected];
            // Enveloppe zlib : deux octets d'en-tête, puis le flux deflate.
            using (var source = new MemoryStream(b, offset + 2, count - 2))
            using (var deflate = new DeflateStream(source, CompressionMode.Decompress))
            {
                var read = 0;
                while (read < expected)
                {
                    var got = deflate.Read(output, read, expected - read);
                    if (got <= 0) break;
                    read += got;
                }
            }
            return output;
        }

        private static byte[] PackBits(byte[] b, int offset, int count, int expected)
        {
            var output = new byte[expected];
            var o = 0;
            var i = offset;
            var end = offset + count;
            while (i < end && o < expected)
            {
                var n = (sbyte)b[i++];
                if (n >= 0)
                {
                    var length = n + 1;
                    for (var k = 0; k < length && i < end && o < expected; k++) output[o++] = b[i++];
                }
                else if (n != -128)
                {
                    if (i >= end) break;
                    var value = b[i++];
                    var length = 1 - n;
                    for (var k = 0; k < length && o < expected; k++) output[o++] = value;
                }
            }
            return output;
        }

        /// <summary>Le LZW du TIFF : codes de 9 à 12 bits, bit fort d'abord,
        /// avec le « changement précoce » (la largeur du code grandit un code
        /// plus tôt que dans le GIF).</summary>
        private static byte[] Lzw(byte[] b, int offset, int count, int expected)
        {
            var output = new byte[expected];
            var o = 0;
            var prefix = new int[4096];
            var suffix = new byte[4096];
            var lengths = new int[4096];
            for (var k = 0; k < 256; k++) { prefix[k] = -1; suffix[k] = (byte)k; lengths[k] = 1; }
            const int Clear = 256, End = 257;
            var next = 258;
            var width = 9;
            var previous = -1;
            long buffer = 0;
            var held = 0;
            var i = offset;
            var end = offset + count;
            while (o < expected)
            {
                while (held < width && i < end) { buffer = (buffer << 8) | b[i++]; held += 8; }
                if (held < width) break;
                var code = (int)((buffer >> (held - width)) & ((1 << width) - 1));
                held -= width;
                if (code == End) break;
                if (code == Clear)
                {
                    next = 258;
                    width = 9;
                    previous = -1;
                    continue;
                }
                int entry;
                if (previous < 0)
                {
                    if (code >= 256) return null;
                    entry = code;
                }
                else if (code < next) entry = code;
                else if (code == next) entry = -2; // la chaîne d'avant, plus sa première lettre
                else return null;

                var length = entry == -2 ? lengths[previous] + 1 : lengths[entry];
                if (o + length > expected) length = expected - o;
                // La chaîne s'écrit de la fin vers le début (la table la range par préfixes).
                byte firstByte;
                if (entry == -2)
                {
                    var full = lengths[previous] + 1;
                    firstByte = FirstOf(prefix, suffix, previous);
                    if (full - 1 < length) output[o + full - 1] = firstByte;
                    WriteChain(prefix, suffix, lengths, previous, output, o, length);
                }
                else
                {
                    firstByte = FirstOf(prefix, suffix, entry);
                    WriteChain(prefix, suffix, lengths, entry, output, o, length);
                }
                o += length;
                if (previous >= 0 && next < 4096)
                {
                    prefix[next] = previous;
                    suffix[next] = firstByte;
                    lengths[next] = lengths[previous] + 1;
                    next++;
                }
                previous = entry == -2 ? next - 1 : entry;
                if (next >= 4095) width = 12;
                else if (next >= 2047) width = 12;
                else if (next >= 1023) width = 11;
                else if (next >= 511) width = 10;
                else width = 9;
            }
            return output;
        }

        private static byte FirstOf(int[] prefix, byte[] suffix, int code)
        {
            while (prefix[code] >= 0) code = prefix[code];
            return suffix[code];
        }

        /// <summary>Écrit les <paramref name="limit"/> premiers octets de la chaîne d'un code.</summary>
        private static void WriteChain(int[] prefix, byte[] suffix, int[] lengths, int code, byte[] output, int at, int limit)
        {
            var position = lengths[code] - 1;
            while (code >= 0)
            {
                if (position < limit) output[at + position] = suffix[code];
                position--;
                code = prefix[code];
            }
        }
    }
}
