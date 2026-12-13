using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text;

namespace KidGuard
{
    /// <summary>
    /// Автономный генератор QR-кодов (ISO/IEC 18004, Byte mode, ECC Level M, версии 1–16).
    /// Не требует внешних библиотек; сгенерированные QR-коды читаются любой камерой Android и iOS.
    /// </summary>
    public static class QrCode
    {
        // Таблица для ECC Level M (версии 1..16): { totalCodewords, ecPerBlock, numBlocksGroup1, dataPerBlockG1, numBlocksGroup2, dataPerBlockG2 }
        static readonly int[,] EccM =
        {
            { 0, 0, 0, 0, 0, 0 }, // unused 0
            { 26, 10, 1, 16, 0, 0 },   // v1
            { 44, 16, 1, 28, 0, 0 },   // v2
            { 70, 26, 1, 44, 0, 0 },   // v3
            { 100, 18, 2, 32, 0, 0 },  // v4
            { 134, 24, 2, 43, 0, 0 },  // v5
            { 172, 16, 4, 27, 0, 0 },  // v6
            { 196, 18, 4, 31, 0, 0 },  // v7
            { 242, 22, 2, 38, 2, 39 }, // v8
            { 292, 22, 3, 36, 2, 37 }, // v9
            { 346, 26, 4, 43, 1, 44 }, // v10
            { 404, 30, 1, 50, 4, 51 }, // v11
            { 466, 22, 6, 36, 2, 37 }, // v12
            { 532, 22, 8, 37, 1, 38 }, // v13
            { 581, 24, 4, 40, 5, 41 }, // v14
            { 655, 24, 5, 41, 5, 42 }, // v15
            { 733, 28, 7, 45, 3, 46 }, // v16
        };

        static readonly int[][] AlignPos =
        {
            new int[0],
            new int[0],
            new[] { 6, 18 },
            new[] { 6, 22 },
            new[] { 6, 26 },
            new[] { 6, 30 },
            new[] { 6, 34 },
            new[] { 6, 22, 38 },
            new[] { 6, 24, 42 },
            new[] { 6, 26, 46 },
            new[] { 6, 28, 50 },
            new[] { 6, 30, 54 },
            new[] { 6, 32, 58 },
            new[] { 6, 34, 62 },
            new[] { 6, 26, 46, 66 },
            new[] { 6, 26, 48, 70 },
            new[] { 6, 26, 50, 74 },
        };

        // Поле Галуа GF(256) с полиномом 0x11D
        static readonly byte[] GfExp = new byte[512];
        static readonly byte[] GfLog = new byte[256];

        static QrCode()
        {
            int x = 1;
            for (int i = 0; i < 255; i++)
            {
                GfExp[i] = (byte)x;
                GfLog[x] = (byte)i;
                x <<= 1;
                if ((x & 0x100) != 0) x ^= 0x11D;
            }
            for (int i = 255; i < 512; i++) GfExp[i] = GfExp[i - 255];
        }

        static byte GfMul(byte a, byte b)
        {
            if (a == 0 || b == 0) return 0;
            return GfExp[GfLog[a] + GfLog[b]];
        }

        static byte[] RsGenerator(int degree)
        {
            byte[] poly = { 1 };
            for (int i = 0; i < degree; i++)
            {
                byte[] next = new byte[poly.Length + 1];
                byte root = GfExp[i];
                for (int j = 0; j < poly.Length; j++)
                {
                    next[j] ^= poly[j];
                    next[j + 1] ^= GfMul(poly[j], root);
                }
                poly = next;
            }
            return poly;
        }

        static byte[] RsCompute(byte[] data, int ecLen)
        {
            byte[] gen = RsGenerator(ecLen);
            byte[] rem = new byte[ecLen];
            foreach (byte b in data)
            {
                byte factor = (byte)(b ^ rem[0]);
                Array.Copy(rem, 1, rem, 0, ecLen - 1);
                rem[ecLen - 1] = 0;
                for (int i = 0; i < ecLen; i++)
                    rem[i] ^= GfMul(gen[i + 1], factor);
            }
            return rem;
        }

        public static bool[,] Encode(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text ?? "");
            int ver = -1;
            for (int v = 1; v <= 16; v++)
            {
                int dataCap = EccM[v, 2] * EccM[v, 3] + EccM[v, 4] * EccM[v, 5];
                int headerBits = 4 + (v < 10 ? 8 : 16);
                if (headerBits + bytes.Length * 8 <= dataCap * 8) { ver = v; break; }
            }
            if (ver < 0) throw new ArgumentException("Слишком длинные данные для QR-кода (" + bytes.Length + " байт).");

            int ecPerBlock = EccM[ver, 1];
            int nb1 = EccM[ver, 2], dc1 = EccM[ver, 3];
            int nb2 = EccM[ver, 4], dc2 = EccM[ver, 5];
            int totalData = nb1 * dc1 + nb2 * dc2;

            // Поток битов: режим Byte (0100), длина, данные, терминатор, выравнивание, pad bytes
            var bits = new List<int>();
            AddBits(bits, 0x4, 4);
            AddBits(bits, bytes.Length, ver < 10 ? 8 : 16);
            foreach (byte b in bytes) AddBits(bits, b, 8);
            int maxBits = totalData * 8;
            for (int i = 0; i < 4 && bits.Count < maxBits; i++) bits.Add(0);
            while (bits.Count % 8 != 0) bits.Add(0);
            int padIdx = 0;
            byte[] pads = { 0xEC, 0x11 };
            while (bits.Count < maxBits) { AddBits(bits, pads[padIdx++ & 1], 8); }

            byte[] dataCw = new byte[totalData];
            for (int i = 0; i < totalData; i++)
            {
                int val = 0;
                for (int b = 0; b < 8; b++) val = (val << 1) | bits[i * 8 + b];
                dataCw[i] = (byte)val;
            }

            // Разбиваем на блоки и считаем RS ECC
            int totalBlocks = nb1 + nb2;
            byte[][] dBlocks = new byte[totalBlocks][];
            byte[][] eBlocks = new byte[totalBlocks][];
            int pos = 0;
            for (int b = 0; b < totalBlocks; b++)
            {
                int len = b < nb1 ? dc1 : dc2;
                dBlocks[b] = new byte[len];
                Array.Copy(dataCw, pos, dBlocks[b], 0, len);
                pos += len;
                eBlocks[b] = RsCompute(dBlocks[b], ecPerBlock);
            }

            // Чередуем (interleave)
            var finalCw = new List<byte>();
            int maxDc = Math.Max(dc1, dc2);
            for (int i = 0; i < maxDc; i++)
                for (int b = 0; b < totalBlocks; b++)
                    if (i < dBlocks[b].Length) finalCw.Add(dBlocks[b][i]);
            for (int i = 0; i < ecPerBlock; i++)
                for (int b = 0; b < totalBlocks; b++)
                    finalCw.Add(eBlocks[b][i]);

            // Строим матрицу
            int size = 17 + ver * 4;
            bool[,] mod = new bool[size, size];
            bool[,] isFunc = new bool[size, size];
            DrawFunctionPatterns(mod, isFunc, ver, size);
            PlaceData(mod, isFunc, finalCw, size);

            // Подбираем лучшую маску (0..7)
            int bestMask = 0;
            int bestPenalty = int.MaxValue;
            for (int m = 0; m < 8; m++)
            {
                ApplyMask(mod, isFunc, size, m);
                DrawFormatBits(mod, isFunc, size, m);
                int p = Penalty(mod, size);
                if (p < bestPenalty) { bestPenalty = p; bestMask = m; }
                ApplyMask(mod, isFunc, size, m); // отмена
            }
            ApplyMask(mod, isFunc, size, bestMask);
            DrawFormatBits(mod, isFunc, size, bestMask);
            return mod;
        }

        static void AddBits(List<int> bits, int val, int len)
        {
            for (int i = len - 1; i >= 0; i--) bits.Add((val >> i) & 1);
        }

        static void SetFunc(bool[,] mod, bool[,] isFunc, int x, int y, bool dark)
        {
            mod[y, x] = dark;
            isFunc[y, x] = true;
        }

        static void DrawFinder(bool[,] mod, bool[,] isFunc, int cx, int cy, int size)
        {
            for (int dy = -4; dy <= 4; dy++)
                for (int dx = -4; dx <= 4; dx++)
                {
                    int x = cx + dx, y = cy + dy;
                    if (x < 0 || y < 0 || x >= size || y >= size) continue;
                    int d = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    SetFunc(mod, isFunc, x, y, d != 2 && d != 4);
                }
        }

        static void DrawAlignment(bool[,] mod, bool[,] isFunc, int cx, int cy)
        {
            for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                    SetFunc(mod, isFunc, cx + dx, cy + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
        }

        static void DrawFunctionPatterns(bool[,] mod, bool[,] isFunc, int ver, int size)
        {
            // Timing patterns
            for (int i = 0; i < size; i++)
            {
                SetFunc(mod, isFunc, 6, i, i % 2 == 0);
                SetFunc(mod, isFunc, i, 6, i % 2 == 0);
            }
            // Finder patterns
            DrawFinder(mod, isFunc, 3, 3, size);
            DrawFinder(mod, isFunc, size - 4, 3, size);
            DrawFinder(mod, isFunc, 3, size - 4, size);
            // Alignment patterns
            int[] ap = AlignPos[ver];
            for (int i = 0; i < ap.Length; i++)
                for (int j = 0; j < ap.Length; j++)
                {
                    if ((i == 0 && j == 0) || (i == 0 && j == ap.Length - 1) || (i == ap.Length - 1 && j == 0)) continue;
                    DrawAlignment(mod, isFunc, ap[i], ap[j]);
                }
            // Reserve format info
            DrawFormatBits(mod, isFunc, size, 0);
            // Version info (ver >= 7)
            if (ver >= 7)
            {
                int rem = ver;
                for (int i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
                int vbits = (ver << 12) | rem;
                for (int i = 0; i < 18; i++)
                {
                    bool bit = ((vbits >> i) & 1) != 0;
                    int a = size - 11 + (i % 3);
                    int b = i / 3;
                    SetFunc(mod, isFunc, a, b, bit);
                    SetFunc(mod, isFunc, b, a, bit);
                }
            }
        }

        static void DrawFormatBits(bool[,] mod, bool[,] isFunc, int size, int mask)
        {
            // ECC Level M = 00
            int data = (0 << 3) | mask;
            int rem = data;
            for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
            int bits = ((data << 10) | rem) ^ 0x5412;

            for (int i = 0; i <= 5; i++) SetFunc(mod, isFunc, 8, i, ((bits >> i) & 1) != 0);
            SetFunc(mod, isFunc, 8, 7, ((bits >> 6) & 1) != 0);
            SetFunc(mod, isFunc, 8, 8, ((bits >> 7) & 1) != 0);
            SetFunc(mod, isFunc, 7, 8, ((bits >> 8) & 1) != 0);
            for (int i = 9; i < 15; i++) SetFunc(mod, isFunc, 14 - i, 8, ((bits >> i) & 1) != 0);

            for (int i = 0; i < 8; i++) SetFunc(mod, isFunc, size - 1 - i, 8, ((bits >> i) & 1) != 0);
            for (int i = 8; i < 15; i++) SetFunc(mod, isFunc, 8, size - 15 + i, ((bits >> i) & 1) != 0);
            SetFunc(mod, isFunc, 8, size - 8, true); // dark module
        }

        static void PlaceData(bool[,] mod, bool[,] isFunc, List<byte> cw, int size)
        {
            int bitIdx = 0;
            int totalBits = cw.Count * 8;
            for (int right = size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int vert = 0; vert < size; vert++)
                {
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j;
                        bool upward = ((right + 1) & 2) == 0;
                        int y = upward ? size - 1 - vert : vert;
                        if (!isFunc[y, x])
                        {
                            bool dark = false;
                            if (bitIdx < totalBits)
                                dark = ((cw[bitIdx >> 3] >> (7 - (bitIdx & 7))) & 1) != 0;
                            mod[y, x] = dark;
                            bitIdx++;
                        }
                    }
                }
            }
        }

        static void ApplyMask(bool[,] mod, bool[,] isFunc, int size, int mask)
        {
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    if (isFunc[y, x]) continue;
                    bool inv;
                    switch (mask)
                    {
                        case 0: inv = (x + y) % 2 == 0; break;
                        case 1: inv = y % 2 == 0; break;
                        case 2: inv = x % 3 == 0; break;
                        case 3: inv = (x + y) % 3 == 0; break;
                        case 4: inv = (x / 3 + y / 2) % 2 == 0; break;
                        case 5: inv = (x * y) % 2 + (x * y) % 3 == 0; break;
                        case 6: inv = ((x * y) % 2 + (x * y) % 3) % 2 == 0; break;
                        default: inv = ((x + y) % 2 + (x * y) % 3) % 2 == 0; break;
                    }
                    if (inv) mod[y, x] = !mod[y, x];
                }
        }

        static int Penalty(bool[,] mod, int size)
        {
            int pen = 0;
            // Runs in rows and cols
            for (int y = 0; y < size; y++)
            {
                int run = 1;
                for (int x = 1; x < size; x++)
                {
                    if (mod[y, x] == mod[y, x - 1]) { run++; if (run == 5) pen += 3; else if (run > 5) pen += 1; }
                    else run = 1;
                }
            }
            for (int x = 0; x < size; x++)
            {
                int run = 1;
                for (int y = 1; y < size; y++)
                {
                    if (mod[y, x] == mod[y - 1, x]) { run++; if (run == 5) pen += 3; else if (run > 5) pen += 1; }
                    else run = 1;
                }
            }
            // 2x2 blocks
            for (int y = 0; y < size - 1; y++)
                for (int x = 0; x < size - 1; x++)
                    if (mod[y, x] == mod[y, x + 1] && mod[y, x] == mod[y + 1, x] && mod[y, x] == mod[y + 1, x + 1]) pen += 3;
            return pen;
        }

        public static Bitmap Render(string text, int pixelsPerModule = 5, int quietZone = 4)
        {
            bool[,] mod = Encode(text);
            int n = mod.GetLength(0);
            int dim = (n + quietZone * 2) * pixelsPerModule;
            var bmp = new Bitmap(dim, dim, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                using (var br = new SolidBrush(Color.Black))
                {
                    for (int y = 0; y < n; y++)
                        for (int x = 0; x < n; x++)
                            if (mod[y, x])
                                g.FillRectangle(br, (x + quietZone) * pixelsPerModule, (y + quietZone) * pixelsPerModule, pixelsPerModule, pixelsPerModule);
                }
            }
            return bmp;
        }
    }
}
