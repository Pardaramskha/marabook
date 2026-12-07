using System;
using System.IO;
using System.IO.Compression;

namespace Marabook.Model
{
    /// <summary>UN PNG ÉCRIT PAR LE CŒUR (lot F des images, 07/12/2026) : les
    /// exports rendent eux-mêmes une image en cadre (rognée, tournée,
    /// retouchée) et doivent l'écrire sans passer par l'interface. RVBA
    /// 8 bits, sans filtre, compressé en zlib — rien de plus.</summary>
    public static class PngEncoder
    {
        private static readonly byte[] Signature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        private static uint[] _crcTable;

        /// <summary>Le PNG d'une image RVBA (4 octets par pixel, alpha non prémultiplié).</summary>
        public static byte[] Rgba(byte[] rgba, int width, int height)
        {
            if (rgba == null || width <= 0 || height <= 0 || rgba.Length < (long)width * height * 4) return null;
            using (var output = new MemoryStream())
            {
                output.Write(Signature, 0, Signature.Length);
                var header = new byte[13];
                WriteInt(header, 0, width);
                WriteInt(header, 4, height);
                header[8] = 8;  // 8 bits par canal
                header[9] = 6;  // RVB + alpha
                Chunk(output, "IHDR", header, header.Length);
                using (var packed = new MemoryStream())
                {
                    using (var zlib = new ZLibStream(packed, CompressionLevel.Optimal, true))
                    {
                        var stride = width * 4;
                        var zero = new byte[1];
                        for (var y = 0; y < height; y++)
                        {
                            zlib.Write(zero, 0, 1); // filtre « aucun »
                            zlib.Write(rgba, y * stride, stride);
                        }
                    }
                    Chunk(output, "IDAT", packed.GetBuffer(), (int)packed.Length);
                }
                Chunk(output, "IEND", new byte[0], 0);
                return output.ToArray();
            }
        }

        private static void Chunk(Stream output, string type, byte[] data, int length)
        {
            var head = new byte[8];
            WriteInt(head, 0, length);
            for (var i = 0; i < 4; i++) head[4 + i] = (byte)type[i];
            output.Write(head, 0, 8);
            output.Write(data, 0, length);
            var crc = Crc(head, 4, 4, 0xFFFFFFFF);
            crc = Crc(data, 0, length, crc) ^ 0xFFFFFFFF;
            var tail = new byte[4];
            WriteInt(tail, 0, unchecked((int)crc));
            output.Write(tail, 0, 4);
        }

        private static void WriteInt(byte[] target, int at, int value)
        {
            target[at] = (byte)(value >> 24);
            target[at + 1] = (byte)(value >> 16);
            target[at + 2] = (byte)(value >> 8);
            target[at + 3] = (byte)value;
        }

        private static uint Crc(byte[] data, int start, int length, uint crc)
        {
            if (_crcTable == null)
            {
                var table = new uint[256];
                for (uint n = 0; n < 256; n++)
                {
                    var c = n;
                    for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
                    table[n] = c;
                }
                _crcTable = table;
            }
            for (var i = start; i < start + length; i++) crc = _crcTable[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
            return crc;
        }
    }
}
