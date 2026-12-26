using System;
using System.Text;

namespace Marabook.Print
{
    /// <summary>LA CONVERSION RVB → CMJN PAR LE PROFIL ICC (lot A des images,
    /// 05/12/2026). Avant ce lot, une image partait en CMJN par la formule
    /// d'école (k = 1 − max(r, v, b)) : des couleurs fausses, des noirs à
    /// 400 % d'encre, rien de ce que la presse imprime vraiment. Ici, chaque
    /// couleur sRVB passe par l'espace Lab puis par la table « B2A » du profil
    /// de la condition d'impression (ISO Coated v2, FOGRA39, livré avec
    /// Marabook) : c'est la séparation que ferait un logiciel de mise en page,
    /// avec le noir et l'encrage total de la condition.
    ///
    /// La table du profil est interrogée une fois sur une grille de 33 × 33 × 33
    /// couleurs ; les pixels s'interpolent ensuite dans cette grille (rapide,
    /// et sans écart visible). L'intention est PERCEPTIVE (B2A0, celle des
    /// photographies), à défaut colorimétrique relative (B2A1).
    ///
    /// Le TEXTE et les filets ne passent PAS par ici : leur noir reste sur le
    /// noir seul (0 0 0 1), comme l'imprimeur l'attend.</summary>
    public sealed class IccCmyk
    {
        private const int Grid = 33;
        private readonly byte[] _cube = new byte[Grid * Grid * Grid * 4];

        // La table B2A du profil.
        private int _inputEntries, _outputEntries, _clutPoints;
        private double[][] _input;   // 3 courbes d'entrée
        private double[] _clut;      // points^3 × 4
        private double[][] _output;  // 4 courbes de sortie
        private bool _lab8;          // table 8 bits (mft1) : Lab codé autrement

        private IccCmyk() { }

        private static IccCmyk _cachedConverter;
        private static byte[] _cachedProfile;

        /// <summary>Le convertisseur d'un profil d'imprimante CMJN, ou null
        /// quand le profil ne s'y prête pas (pas CMJN, PCS autre que Lab,
        /// table d'un type non lu) — l'appelant retombe alors sur la formule.</summary>
        public static IccCmyk For(byte[] profile)
        {
            if (profile == null) return null;
            lock (typeof(IccCmyk))
            {
                if (ReferenceEquals(profile, _cachedProfile)) return _cachedConverter;
                IccCmyk converter = null;
                try { converter = Build(profile); }
                catch (Exception) { converter = null; }
                _cachedProfile = profile;
                _cachedConverter = converter;
                return converter;
            }
        }

        private static string Tag(byte[] b, int o) { return o + 4 <= b.Length ? Encoding.ASCII.GetString(b, o, 4) : ""; }
        private static int U32(byte[] b, int o) { return (b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3]; }
        private static int U16(byte[] b, int o) { return (b[o] << 8) | b[o + 1]; }

        private static IccCmyk Build(byte[] p)
        {
            if (!IccProfiles.IsCmykPrinterProfile(p) || Tag(p, 20) != "Lab ") return null;
            var table = FindTag(p, "B2A0");
            if (table < 0) table = FindTag(p, "B2A1");
            if (table < 0) return null;
            var converter = new IccCmyk();
            if (!converter.ReadTable(p, table)) return null;
            converter.Fill();
            return converter;
        }

        private static int FindTag(byte[] p, string tag)
        {
            var count = U32(p, 128);
            for (var i = 0; i < count && i < 200; i++)
            {
                var entry = 132 + 12 * i;
                if (entry + 12 > p.Length) break;
                if (Tag(p, entry) == tag)
                {
                    var offset = U32(p, entry + 4);
                    return offset > 0 && offset + 52 < p.Length ? offset : -1;
                }
            }
            return -1;
        }

        /// <summary>Lit une table « mft2 » (16 bits) ou « mft1 » (8 bits) : trois
        /// entrées Lab, quatre sorties CMJN.</summary>
        private bool ReadTable(byte[] p, int at)
        {
            var type = Tag(p, at);
            if (type != "mft2" && type != "mft1") return false;
            if (p[at + 8] != 3 || p[at + 9] != 4) return false;
            _clutPoints = p[at + 10];
            if (_clutPoints < 2) return false;
            _lab8 = type == "mft1";
            var cursor = at + 48; // signature, réserve, canaux, points, bourrage, puis la matrice (inutile en Lab)
            if (_lab8)
            {
                _inputEntries = 256;
                _outputEntries = 256;
            }
            else
            {
                _inputEntries = U16(p, cursor);
                _outputEntries = U16(p, cursor + 2);
                cursor += 4;
            }
            if (_inputEntries < 2 || _outputEntries < 2) return false;
            var width = _lab8 ? 1 : 2;
            var scale = _lab8 ? 255.0 : 65535.0;
            var clutSize = _clutPoints * _clutPoints * _clutPoints * 4;
            if (cursor + (3 * _inputEntries + clutSize + 4 * _outputEntries) * width > p.Length) return false;
            _input = new double[3][];
            for (var c = 0; c < 3; c++)
            {
                _input[c] = new double[_inputEntries];
                for (var i = 0; i < _inputEntries; i++, cursor += width)
                    _input[c][i] = (_lab8 ? p[cursor] : U16(p, cursor)) / scale;
            }
            _clut = new double[clutSize];
            for (var i = 0; i < clutSize; i++, cursor += width)
                _clut[i] = (_lab8 ? p[cursor] : U16(p, cursor)) / scale;
            _output = new double[4][];
            for (var c = 0; c < 4; c++)
            {
                _output[c] = new double[_outputEntries];
                for (var i = 0; i < _outputEntries; i++, cursor += width)
                    _output[c][i] = (_lab8 ? p[cursor] : U16(p, cursor)) / scale;
            }
            return true;
        }

        private static double Curve(double[] curve, double x)
        {
            if (x <= 0) return curve[0];
            if (x >= 1) return curve[curve.Length - 1];
            var position = x * (curve.Length - 1);
            var index = (int)position;
            var t = position - index;
            return curve[index] + (curve[index + 1] - curve[index]) * t;
        }

        // ---------------------------------------------------------------- sRVB → Lab (D50)

        private static double Linear(double v)
        {
            return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }

        private static double LabF(double t)
        {
            return t > 216.0 / 24389.0 ? Math.Pow(t, 1.0 / 3.0) : (24389.0 / 27.0 * t + 16) / 116;
        }

        /// <summary>sRVB (0–1) vers Lab sous l'illuminant D50, celui des profils
        /// ICC (matrice sRVB adaptée de D65 à D50 par Bradford).</summary>
        public static void SrgbToLab(double r, double g, double b, out double l, out double a, out double bb)
        {
            r = Linear(r); g = Linear(g); b = Linear(b);
            var x = 0.4360747 * r + 0.3850649 * g + 0.1430804 * b;
            var y = 0.2225045 * r + 0.7168786 * g + 0.0606169 * b;
            var z = 0.0139322 * r + 0.0971045 * g + 0.7141733 * b;
            // Le blanc de la matrice (la somme de ses lignes) : le blanc sRVB tombe sur Lab 100, 0, 0.
            var fx = LabF(x / 0.96422);
            var fy = LabF(y);
            var fz = LabF(z / 0.82521);
            l = 116 * fy - 16;
            a = 500 * (fx - fy);
            bb = 200 * (fy - fz);
        }

        /// <summary>Une couleur Lab par la table du profil : courbes d'entrée,
        /// grille interpolée (trilinéaire), courbes de sortie. Sortie en 0–1.</summary>
        private void LabToCmyk(double l, double a, double b, double[] cmyk)
        {
            // Le codage Lab des tables : L sur 0–100, a et b sur −128…+127 (la
            // table 16 bits « à l'ancienne » s'arrête à FF00 pour L = 100).
            double x0, x1, x2;
            if (_lab8)
            {
                x0 = l / 100.0;
                x1 = (a + 128.0) / 255.0;
                x2 = (b + 128.0) / 255.0;
            }
            else
            {
                x0 = l * 652.8 / 65535.0;
                x1 = (a + 128.0) * 256.0 / 65535.0;
                x2 = (b + 128.0) * 256.0 / 65535.0;
            }
            x0 = Curve(_input[0], x0);
            x1 = Curve(_input[1], x1);
            x2 = Curve(_input[2], x2);
            var n = _clutPoints;
            var p0 = Math.Max(0, Math.Min(1, x0)) * (n - 1);
            var p1 = Math.Max(0, Math.Min(1, x1)) * (n - 1);
            var p2 = Math.Max(0, Math.Min(1, x2)) * (n - 1);
            var i0 = Math.Min(n - 2, (int)p0);
            var i1 = Math.Min(n - 2, (int)p1);
            var i2 = Math.Min(n - 2, (int)p2);
            var t0 = p0 - i0;
            var t1 = p1 - i1;
            var t2 = p2 - i2;
            for (var c = 0; c < 4; c++)
            {
                double sum = 0;
                for (var corner = 0; corner < 8; corner++)
                {
                    var d0 = corner & 1;
                    var d1 = (corner >> 1) & 1;
                    var d2 = (corner >> 2) & 1;
                    var weight = (d0 == 1 ? t0 : 1 - t0) * (d1 == 1 ? t1 : 1 - t1) * (d2 == 1 ? t2 : 1 - t2);
                    if (weight == 0) continue;
                    // La première entrée varie le plus lentement dans la grille.
                    sum += weight * _clut[(((i0 + d0) * n + (i1 + d1)) * n + (i2 + d2)) * 4 + c];
                }
                cmyk[c] = Curve(_output[c], sum);
            }
        }

        /// <summary>Interroge le profil sur la grille des couleurs sRVB.</summary>
        private void Fill()
        {
            var cmyk = new double[4];
            for (var r = 0; r < Grid; r++)
                for (var g = 0; g < Grid; g++)
                    for (var b = 0; b < Grid; b++)
                    {
                        double l, a, bb;
                        SrgbToLab(r / (double)(Grid - 1), g / (double)(Grid - 1), b / (double)(Grid - 1), out l, out a, out bb);
                        LabToCmyk(l, a, bb, cmyk);
                        var o = ((r * Grid + g) * Grid + b) * 4;
                        for (var c = 0; c < 4; c++)
                            _cube[o + c] = (byte)Math.Round(Math.Max(0, Math.Min(1, cmyk[c])) * 255);
                    }
        }

        /// <summary>Une couleur sRVB (octets) vers ses quatre encres (octets,
        /// 255 = aplat), interpolée dans la grille.</summary>
        public void Convert(byte r, byte g, byte b, byte[] target, int at)
        {
            // 255 / 32 n'est pas entier : la position se calcule en 1/255e de pas.
            var pr = r * (Grid - 1);
            var pg = g * (Grid - 1);
            var pb = b * (Grid - 1);
            var ir = pr / 255; if (ir > Grid - 2) ir = Grid - 2;
            var ig = pg / 255; if (ig > Grid - 2) ig = Grid - 2;
            var ib = pb / 255; if (ib > Grid - 2) ib = Grid - 2;
            var tr = pr - ir * 255;
            var tg = pg - ig * 255;
            var tb = pb - ib * 255;
            var baseIndex = ((ir * Grid + ig) * Grid + ib) * 4;
            const int StepR = Grid * Grid * 4, StepG = Grid * 4, StepB = 4;
            for (var c = 0; c < 4; c++)
            {
                var o = baseIndex + c;
                // Trilinéaire, en entiers : les poids sont des 255e.
                var c00 = _cube[o] * (255 - tb) + _cube[o + StepB] * tb;
                var c01 = _cube[o + StepG] * (255 - tb) + _cube[o + StepG + StepB] * tb;
                var c10 = _cube[o + StepR] * (255 - tb) + _cube[o + StepR + StepB] * tb;
                var c11 = _cube[o + StepR + StepG] * (255 - tb) + _cube[o + StepR + StepG + StepB] * tb;
                var c0 = c00 * (255 - tg) + c01 * tg;
                var c1 = c10 * (255 - tg) + c11 * tg;
                long value = (long)c0 * (255 - tr) + (long)c1 * tr;
                target[at + c] = (byte)((value + 255L * 255 * 255 / 2) / (255L * 255 * 255));
            }
        }

        /// <summary>Des pixels RVB24 vers des pixels CMJN (4 octets par pixel).</summary>
        public byte[] Convert(byte[] rgb)
        {
            var count = rgb.Length / 3;
            var cmyk = new byte[count * 4];
            // Les aplats et les dégradés lents répètent la même couleur : on ne recalcule pas.
            var lastR = -1; var lastG = -1; var lastB = -1;
            for (int i = 0, o = 0; i < count; i++, o += 4)
            {
                var r = rgb[i * 3];
                var g = rgb[i * 3 + 1];
                var b = rgb[i * 3 + 2];
                if (r == lastR && g == lastG && b == lastB)
                {
                    cmyk[o] = cmyk[o - 4]; cmyk[o + 1] = cmyk[o - 3]; cmyk[o + 2] = cmyk[o - 2]; cmyk[o + 3] = cmyk[o - 1];
                    continue;
                }
                Convert(r, g, b, cmyk, o);
                lastR = r; lastG = g; lastB = b;
            }
            return cmyk;
        }
    }
}
