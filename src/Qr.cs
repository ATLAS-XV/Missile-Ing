// QR Code Model 2, byte mode. The drawing, ECC and masking follow the Nayuki library (MIT).
// Copyright (c) Project Nayuki. https://www.nayuki.io/page/qr-code-generator-library
using System;
using System.Collections.Generic;
using System.Text;

namespace MissileIng
{
    sealed class Qr
    {
        public readonly int Size;
        readonly bool[,] dark;

        Qr(int size, bool[,] dark) { Size = size; this.dark = dark; }
        public bool Dark(int x, int y) { return x >= 0 && y >= 0 && x < Size && y < Size && dark[y, x]; }

        public static Qr Encode(string text)
        {
            return Encode(Encoding.UTF8.GetBytes(text ?? ""));
        }

        public static Qr Encode(byte[] data)
        {
            if (data == null) data = new byte[0];
            int version = 0, ecl = 1;
            for (int v = 1; v <= 20; v++)
            {
                int bits = 4 + CharBits(v) + data.Length * 8;
                if (bits <= DataCodewords(v, 1) * 8) { version = v; break; }
            }
            if (version == 0) throw new InvalidOperationException("QR data too long");
            for (int better = 2; better <= 3; better++)
                if (4 + CharBits(version) + data.Length * 8 <= DataCodewords(version, better) * 8) ecl = better;

            List<int> bitsBuf = new List<int>();
            Append(bitsBuf, 4, 4);
            Append(bitsBuf, data.Length, CharBits(version));
            foreach (byte b in data) Append(bitsBuf, b, 8);
            int cap = DataCodewords(version, ecl) * 8;
            Append(bitsBuf, 0, Math.Min(4, cap - bitsBuf.Count));
            while (bitsBuf.Count % 8 != 0) bitsBuf.Add(0);
            for (int pad = 0xEC; bitsBuf.Count < cap; pad ^= 0xEC ^ 0x11) Append(bitsBuf, pad, 8);

            byte[] codewords = new byte[bitsBuf.Count / 8];
            for (int i = 0; i < bitsBuf.Count; i++) codewords[i >> 3] |= (byte)(bitsBuf[i] << (7 - (i & 7)));
            return new QrMaker(version, ecl, codewords).Finish();
        }

        static int CharBits(int version) { return version < 10 ? 8 : 16; }
        static void Append(List<int> bb, int val, int n) { for (int i = n - 1; i >= 0; i--) bb.Add((val >> i) & 1); }

        internal static int RawModules(int ver)
        {
            int result = (16 * ver + 128) * ver + 64;
            if (ver >= 2)
            {
                int numalign = ver / 7 + 2;
                result -= (25 * numalign - 10) * numalign - 55;
            }
            if (ver >= 7) result -= 36;
            return result;
        }

        internal static int DataCodewords(int ver, int ecl)
        {
            return RawModules(ver) / 8 - EccPerBlock[ecl][ver] * Blocks[ecl][ver];
        }

        internal static readonly int[][] EccPerBlock = {
            new[] { -1, 7, 10, 15, 20, 26, 18, 20, 24, 30, 18, 20, 24, 26, 30, 22, 24, 28, 30, 28, 28 },
            new[] { -1, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26 },
            new[] { -1, 13, 22, 18, 26, 18, 24, 18, 22, 20, 24, 28, 26, 24, 20, 30, 24, 28, 28, 26, 30 },
            new[] { -1, 17, 28, 22, 16, 22, 28, 26, 26, 24, 28, 24, 28, 22, 24, 24, 30, 28, 28, 26, 28 }
        };
        internal static readonly int[][] Blocks = {
            new[] { -1, 1, 1, 1, 1, 1, 2, 2, 2, 2, 4, 4, 4, 4, 4, 6, 6, 6, 6, 7, 8 },
            new[] { -1, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16 },
            new[] { -1, 1, 1, 2, 2, 4, 4, 6, 6, 8, 8, 8, 10, 12, 16, 12, 17, 16, 18, 21, 20 },
            new[] { -1, 1, 1, 2, 4, 4, 4, 5, 6, 8, 8, 11, 11, 16, 16, 18, 16, 19, 21, 25, 25 }
        };
        internal static readonly int[] FormatBits = { 1, 0, 3, 2 };

        sealed class QrMaker
        {
            readonly int version, size, ecl;
            readonly byte[] data;
            readonly bool[,] modules, func;

            public QrMaker(int version, int ecl, byte[] data)
            {
                this.version = version;
                this.ecl = ecl;
                this.data = data;
                size = version * 4 + 17;
                modules = new bool[size, size];
                func = new bool[size, size];
            }

            public Qr Finish()
            {
                DrawFunction();
                DrawCodewords(AddEcc());
                int mask = 0, best = int.MaxValue;
                for (int i = 0; i < 8; i++)
                {
                    ApplyMask(i);
                    DrawFormat(i);
                    int p = Penalty();
                    if (p < best) { best = p; mask = i; }
                    ApplyMask(i);
                }
                ApplyMask(mask);
                DrawFormat(mask);
                return new Qr(size, modules);
            }

            void DrawFunction()
            {
                for (int i = 0; i < size; i++)
                {
                    SetFunc(6, i, i % 2 == 0);
                    SetFunc(i, 6, i % 2 == 0);
                }
                Finder(3, 3);
                Finder(size - 4, 3);
                Finder(3, size - 4);
                int[] align = Align();
                for (int i = 0; i < align.Length; i++)
                    for (int j = 0; j < align.Length; j++)
                        if (!((i == 0 && j == 0) || (i == 0 && j == align.Length - 1) || (i == align.Length - 1 && j == 0)))
                            AlignPat(align[i], align[j]);
                DrawFormat(0);
                DrawVersion();
            }

            void DrawFormat(int mask)
            {
                int dataBits = FormatBits[ecl] << 3 | mask, rem = dataBits;
                for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
                int bits = (dataBits << 10 | rem) ^ 0x5412;
                for (int i = 0; i <= 5; i++) SetFunc(8, i, Bit(bits, i));
                SetFunc(8, 7, Bit(bits, 6));
                SetFunc(8, 8, Bit(bits, 7));
                SetFunc(7, 8, Bit(bits, 8));
                for (int i = 9; i < 15; i++) SetFunc(14 - i, 8, Bit(bits, i));
                for (int i = 0; i < 8; i++) SetFunc(size - 1 - i, 8, Bit(bits, i));
                for (int i = 8; i < 15; i++) SetFunc(8, size - 15 + i, Bit(bits, i));
                SetFunc(8, size - 8, true);
            }

            void DrawVersion()
            {
                if (version < 7) return;
                int rem = version;
                for (int i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
                int bits = version << 12 | rem;
                for (int i = 0; i < 18; i++)
                {
                    bool bit = Bit(bits, i);
                    int a = size - 11 + i % 3, b = i / 3;
                    SetFunc(a, b, bit);
                    SetFunc(b, a, bit);
                }
            }

            void Finder(int x, int y)
            {
                for (int dy = -4; dy <= 4; dy++)
                    for (int dx = -4; dx <= 4; dx++)
                    {
                        int xx = x + dx, yy = y + dy;
                        if (xx >= 0 && xx < size && yy >= 0 && yy < size)
                        {
                            int d = Math.Max(Math.Abs(dx), Math.Abs(dy));
                            SetFunc(xx, yy, d != 2 && d != 4);
                        }
                    }
            }

            void AlignPat(int x, int y)
            {
                for (int dy = -2; dy <= 2; dy++)
                    for (int dx = -2; dx <= 2; dx++)
                        SetFunc(x + dx, y + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
            }

            void SetFunc(int x, int y, bool on) { modules[y, x] = on; func[y, x] = true; }

            byte[] AddEcc()
            {
                int numBlocks = Blocks[ecl][version], eccLen = EccPerBlock[ecl][version];
                int raw = RawModules(version) / 8;
                int shortBlocks = numBlocks - raw % numBlocks;
                int shortLen = raw / numBlocks;
                byte[] divisor = RsDivisor(eccLen);
                byte[][] blocks = new byte[numBlocks][];
                int k = 0;
                for (int i = 0; i < numBlocks; i++)
                {
                    int datLen = shortLen - eccLen + (i < shortBlocks ? 0 : 1);
                    byte[] dat = new byte[datLen];
                    Array.Copy(data, k, dat, 0, datLen);
                    k += datLen;
                    byte[] ecc = RsRemainder(dat, divisor);
                    byte[] block = new byte[shortLen + 1];
                    Array.Copy(dat, block, datLen);
                    if (i < shortBlocks) { Array.Copy(ecc, 0, block, datLen + 1, eccLen); block[datLen] = 0; }
                    else Array.Copy(ecc, 0, block, datLen, eccLen);
                    blocks[i] = block;
                }
                byte[] result = new byte[raw];
                int n = 0;
                for (int i = 0; i < blocks[0].Length; i++)
                    for (int j = 0; j < numBlocks; j++)
                        if (i != shortLen - eccLen || j >= shortBlocks) result[n++] = blocks[j][i];
                return result;
            }

            void DrawCodewords(byte[] all)
            {
                int i = 0;
                for (int right = size - 1; right >= 1; right -= 2)
                {
                    if (right == 6) right = 5;
                    for (int vert = 0; vert < size; vert++)
                        for (int j = 0; j < 2; j++)
                        {
                            int x = right - j;
                            bool upward = ((right + 1) & 2) == 0;
                            int y = upward ? size - 1 - vert : vert;
                            if (!func[y, x] && i < all.Length * 8)
                            {
                                modules[y, x] = Bit(all[i >> 3], 7 - (i & 7));
                                i++;
                            }
                        }
                }
            }

            void ApplyMask(int mask)
            {
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                        if (!func[y, x] && MaskBit(mask, x, y)) modules[y, x] = !modules[y, x];
            }

            static bool MaskBit(int mask, int x, int y)
            {
                switch (mask)
                {
                    case 0: return (x + y) % 2 == 0;
                    case 1: return y % 2 == 0;
                    case 2: return x % 3 == 0;
                    case 3: return (x + y) % 3 == 0;
                    case 4: return (x / 3 + y / 2) % 2 == 0;
                    case 5: return x * y % 2 + x * y % 3 == 0;
                    case 6: return (x * y % 2 + x * y % 3) % 2 == 0;
                    default: return ((x + y) % 2 + x * y % 3) % 2 == 0;
                }
            }

            int Penalty()
            {
                int result = 0;
                for (int y = 0; y < size; y++) result += LinePenalty(true, y);
                for (int x = 0; x < size; x++) result += LinePenalty(false, x);
                for (int y = 0; y < size - 1; y++)
                    for (int x = 0; x < size - 1; x++)
                        if (modules[y, x] == modules[y, x + 1] && modules[y, x] == modules[y + 1, x] && modules[y, x] == modules[y + 1, x + 1])
                            result += 3;
                int dark = 0;
                for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) if (modules[y, x]) dark++;
                int total = size * size;
                int k = (Math.Abs(dark * 20 - total * 10) + total - 1) / total - 1;
                return result + k * 10;
            }

            int LinePenalty(bool row, int a)
            {
                int result = 0;
                bool runColor = false;
                int run = 0;
                int[] hist = new int[7];
                for (int b = 0; b < size; b++)
                {
                    bool color = row ? modules[a, b] : modules[b, a];
                    if (color == runColor)
                    {
                        run++;
                        if (run == 5) result += 3;
                        else if (run > 5) result++;
                    }
                    else
                    {
                        AddHist(run, hist);
                        if (!runColor) result += CountPat(hist) * 40;
                        runColor = color;
                        run = 1;
                    }
                }
                if (runColor) { AddHist(run, hist); run = 0; }
                run += size;
                AddHist(run, hist);
                return result + CountPat(hist) * 40;
            }

            void AddHist(int run, int[] hist)
            {
                if (hist[0] == 0) run += size;
                for (int i = 6; i > 0; i--) hist[i] = hist[i - 1];
                hist[0] = run;
            }

            static int CountPat(int[] h)
            {
                int n = h[1];
                bool core = n > 0 && h[2] == n && h[4] == n && h[5] == n && h[3] == n * 3;
                return (core && h[0] >= n * 4 && h[6] >= n ? 1 : 0) + (core && h[6] >= n * 4 && h[0] >= n ? 1 : 0);
            }

            int[] Align()
            {
                if (version == 1) return new int[0];
                int num = version / 7 + 2;
                int step = (version * 8 + num * 3 + 5) / (num * 4 - 4) * 2;
                int[] pos = new int[num];
                pos[0] = 6;
                for (int i = 1, p = size - 7; i < num; i++, p -= step) pos[num - i] = p;
                // rebuild ascending
                int[] asc = new int[num];
                asc[0] = 6;
                for (int i = num - 1, p = size - 7; i >= 1; i--, p -= step) asc[i] = p;
                return asc;
            }

            static byte[] RsDivisor(int degree)
            {
                byte[] result = new byte[degree];
                result[degree - 1] = 1;
                int root = 1;
                for (int i = 0; i < degree; i++)
                {
                    for (int j = 0; j < degree; j++)
                    {
                        result[j] = (byte)RsMul(result[j], root);
                        if (j + 1 < degree) result[j] ^= result[j + 1];
                    }
                    root = RsMul(root, 0x02);
                }
                return result;
            }

            static byte[] RsRemainder(byte[] data, byte[] divisor)
            {
                byte[] result = new byte[divisor.Length];
                foreach (byte b in data)
                {
                    int factor = b ^ result[0];
                    Array.Copy(result, 1, result, 0, result.Length - 1);
                    result[result.Length - 1] = 0;
                    for (int i = 0; i < result.Length; i++) result[i] ^= (byte)RsMul(divisor[i], factor);
                }
                return result;
            }

            static int RsMul(int x, int y)
            {
                int z = 0;
                for (int i = 7; i >= 0; i--)
                {
                    z = (z << 1) ^ ((z >> 7) * 0x11D);
                    z ^= ((y >> i) & 1) * x;
                }
                return z;
            }

            static bool Bit(int x, int i) { return ((x >> i) & 1) != 0; }
        }
    }
}
