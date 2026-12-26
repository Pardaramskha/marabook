using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Marabook.Model
{
    /// <summary>Ce qu'un profil ICC dit de lui : son espace (RVB, gris, CMJN),
    /// son nom, et s'il n'est autre que le sRVB — auquel cas il n'y a rien à
    /// déclarer, c'est déjà ce que tout lecteur suppose.</summary>
    public sealed class IccInfo
    {
        public const string Rgb = "RGB ", Gray = "GRAY", Cmyk = "CMYK";
        public string Space = "";
        public int Components;
        public string Name = "";
        public bool IsSrgb;
    }

    /// <summary>LE PROFIL DE COULEUR QU'UNE IMAGE PORTE (reste du lot A, A9,
    /// 06/12/2026). Une photographie sortie d'un appareil ou d'un logiciel de
    /// retouche dit souvent dans quel espace ses couleurs sont écrites : Adobe
    /// RVB (1998), Display P3, ProPhoto… Lues comme du sRVB, ces couleurs
    /// sortent ternes ou fausses. Ici on retrouve le profil dans le fichier
    /// (JPEG, PNG, WebP, TIFF) et on lit son en-tête ; le PDF le déclare
    /// ensuite pour l'image qui entre telle quelle. Rien n'est converti ici.</summary>
    public static class ImageProfile
    {
        private const int MaxProfile = 16 * 1024 * 1024;

        /// <summary>Le profil ICC incorporé au fichier, ou null (pas de profil,
        /// format sans profil, fichier abîmé).</summary>
        public static byte[] Read(byte[] b)
        {
            if (b == null || b.Length < 16) return null;
            try
            {
                byte[] profile = null;
                if (b[0] == 0xFF && b[1] == 0xD8) profile = OfJpeg(b);
                else if (b[0] == 0x89 && b[1] == 'P' && b[2] == 'N' && b[3] == 'G') profile = OfPng(b);
                else if (b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b.Length > 16 && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P') profile = OfWebp(b);
                else if (Tiff.IsTiff(b)) profile = Tiff.ReadIccProfile(b);
                return Describe(profile) == null ? null : profile;
            }
            catch (Exception) { return null; }
        }

        /// <summary>JPEG : le profil est découpé en segments APP2 « ICC_PROFILE »,
        /// numérotés de 1 à n — on les recolle dans l'ordre.</summary>
        private static byte[] OfJpeg(byte[] b)
        {
            byte[][] parts = null;
            var i = 2;
            while (i + 4 <= b.Length)
            {
                if (b[i] != 0xFF) return null;
                var marker = b[i + 1];
                if (marker == 0xFF) { i++; continue; }
                if (marker == 0xD8 || (marker >= 0xD0 && marker <= 0xD7) || marker == 0x01) { i += 2; continue; }
                if (marker == 0xD9 || marker == 0xDA) break;
                var length = (b[i + 2] << 8) | b[i + 3];
                if (length < 2 || i + 2 + length > b.Length) return null;
                var data = i + 4;
                if (marker == 0xE2 && length >= 16 && Encoding.ASCII.GetString(b, data, 11) == "ICC_PROFILE" && b[data + 11] == 0)
                {
                    int sequence = b[data + 12], count = b[data + 13];
                    if (count == 0 || sequence == 0 || sequence > count) return null;
                    if (parts == null) parts = new byte[count][];
                    if (parts.Length != count) return null;
                    var part = new byte[length - 16];
                    Buffer.BlockCopy(b, data + 14, part, 0, part.Length);
                    parts[sequence - 1] = part;
                }
                i += 2 + length;
            }
            if (parts == null) return null;
            long total = 0;
            foreach (var part in parts) { if (part == null) return null; total += part.Length; }
            if (total > MaxProfile) return null;
            var profile = new byte[total];
            var at = 0;
            foreach (var part in parts) { Buffer.BlockCopy(part, 0, profile, at, part.Length); at += part.Length; }
            return profile;
        }

        /// <summary>PNG : le bloc « iCCP » — un nom, un octet nul, la méthode (0), puis le profil compressé (zlib).</summary>
        private static byte[] OfPng(byte[] b)
        {
            var i = 8;
            while (i + 12 <= b.Length)
            {
                var length = (b[i] << 24) | (b[i + 1] << 16) | (b[i + 2] << 8) | b[i + 3];
                if (length < 0 || i + 12 + (long)length > b.Length) return null;
                var type = Encoding.ASCII.GetString(b, i + 4, 4);
                if (type == "IDAT" || type == "IEND") return null; // le profil précède toujours les pixels
                if (type == "iCCP")
                {
                    var data = i + 8;
                    var end = data + length;
                    var zero = data;
                    while (zero < end && b[zero] != 0) zero++;
                    if (zero + 4 >= end || b[zero + 1] != 0) return null;
                    // Enveloppe zlib : deux octets d'en-tête, puis le flux deflate.
                    using (var source = new MemoryStream(b, zero + 4, end - zero - 4))
                    using (var inflate = new DeflateStream(source, CompressionMode.Decompress))
                    using (var buffer = new MemoryStream())
                    {
                        var block = new byte[8192];
                        int got;
                        while ((got = inflate.Read(block, 0, block.Length)) > 0)
                        {
                            buffer.Write(block, 0, got);
                            if (buffer.Length > MaxProfile) return null;
                        }
                        return buffer.ToArray();
                    }
                }
                i += 12 + length;
            }
            return null;
        }

        /// <summary>WebP étendu : le bloc « ICCP » du conteneur RIFF.</summary>
        private static byte[] OfWebp(byte[] b)
        {
            var i = 12;
            while (i + 8 <= b.Length)
            {
                var size = b[i + 4] | (b[i + 5] << 8) | (b[i + 6] << 16) | (b[i + 7] << 24);
                if (size < 0 || i + 8 + (long)size > b.Length) return null;
                if (b[i] == 'I' && b[i + 1] == 'C' && b[i + 2] == 'C' && b[i + 3] == 'P')
                {
                    if (size > MaxProfile) return null;
                    var profile = new byte[size];
                    Buffer.BlockCopy(b, i + 8, profile, 0, size);
                    return profile;
                }
                i += 8 + size + (size & 1);
            }
            return null;
        }

        private static int U32(byte[] b, int o) { return (b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3]; }

        private static int FindTag(byte[] p, string tag, out int size)
        {
            size = 0;
            var count = U32(p, 128);
            for (var i = 0; i < count && i < 200; i++)
            {
                var entry = 132 + 12 * i;
                if (entry + 12 > p.Length) break;
                if (Encoding.ASCII.GetString(p, entry, 4) != tag) continue;
                var offset = U32(p, entry + 4);
                size = U32(p, entry + 8);
                return offset >= 128 && size >= 8 && offset + (long)size <= p.Length ? offset : -1;
            }
            return -1;
        }

        /// <summary>L'en-tête d'un profil ICC ; null si ce n'en est pas un.</summary>
        public static IccInfo Describe(byte[] p)
        {
            if (p == null || p.Length < 132 || p.Length > MaxProfile) return null;
            try
            {
                if (Encoding.ASCII.GetString(p, 36, 4) != "acsp") return null;
                var info = new IccInfo { Space = Encoding.ASCII.GetString(p, 16, 4) };
                info.Components = info.Space == IccInfo.Rgb ? 3 : info.Space == IccInfo.Gray ? 1 : info.Space == IccInfo.Cmyk ? 4 : 0;
                if (info.Components == 0) return null; // Lab, XYZ, n encres : rien que le PDF de Marabook sache déclarer
                info.Name = Description(p);
                info.IsSrgb = info.Space == IccInfo.Rgb && (HasSrgbPrimaries(p) || info.Name.IndexOf("sRGB", StringComparison.OrdinalIgnoreCase) >= 0);
                return info;
            }
            catch (Exception) { return null; }
        }

        /// <summary>Le nom du profil : la balise « desc », en ASCII (profils v2) ou en UTF-16 (« mluc », profils v4).</summary>
        private static string Description(byte[] p)
        {
            int size;
            var at = FindTag(p, "desc", out size);
            if (at < 0) return "";
            var type = Encoding.ASCII.GetString(p, at, 4);
            if (type == "desc" && size >= 12)
            {
                var count = U32(p, at + 8);
                if (count <= 0 || at + 12 + (long)count > p.Length) return "";
                return Encoding.ASCII.GetString(p, at + 12, count).TrimEnd('\0', ' ');
            }
            if (type == "mluc" && size >= 28)
            {
                var records = U32(p, at + 8);
                if (records <= 0) return "";
                var length = U32(p, at + 20);
                var offset = U32(p, at + 24);
                if (length <= 0 || offset < 0 || at + offset + (long)length > p.Length) return "";
                return Encoding.BigEndianUnicode.GetString(p, at + offset, length).TrimEnd('\0', ' ');
            }
            return "";
        }

        /// <summary>Les trois primaires du profil sont-elles celles du sRVB
        /// (adaptées à D50, comme tout profil ICC) ?</summary>
        private static bool HasSrgbPrimaries(byte[] p)
        {
            var expected = new[] { 0.4360, 0.2225, 0.0139, 0.3851, 0.7169, 0.0971, 0.1431, 0.0606, 0.7141 };
            var tags = new[] { "rXYZ", "gXYZ", "bXYZ" };
            for (var t = 0; t < 3; t++)
            {
                int size;
                var at = FindTag(p, tags[t], out size);
                if (at < 0 || size < 20) return false;
                for (var c = 0; c < 3; c++)
                    if (Math.Abs(U32(p, at + 8 + 4 * c) / 65536.0 - expected[t * 3 + c]) > 0.004) return false;
            }
            return true;
        }

        /// <summary>Ce que le panneau de l'image dit de ses couleurs, ou "" quand
        /// il n'y a rien à en dire (du sRVB, ou pas de profil).</summary>
        public static string Label(byte[] image)
        {
            var info = Describe(Read(image));
            if (info == null || info.IsSrgb) return "";
            var space = info.Space == IccInfo.Cmyk ? "CMJN" : info.Space == IccInfo.Gray ? "gris" : "RVB";
            return string.IsNullOrEmpty(info.Name) ? "Profil " + space + " incorporé" : info.Name + " (" + space + ")";
        }
    }
}
