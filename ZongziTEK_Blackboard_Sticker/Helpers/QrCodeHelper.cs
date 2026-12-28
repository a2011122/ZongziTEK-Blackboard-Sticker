using System;
using System.Collections.Generic;
using System.Text;

namespace ZongziTEK_Blackboard_Sticker.Helpers
{
    public static class QrCodeHelper
    {
        private const int Size = 21;
        private const int DataCodewords = 19;
        private const int EccCodewords = 7;

        public static bool[,] Encode(string text)
        {
            byte[] payload = Encoding.UTF8.GetBytes(text ?? "");
            if (payload.Length > 17) throw new ArgumentException("QR payload too long");
            byte[] data = BuildDataCodewords(payload);
            byte[] ecc = ComputeRemainder(data, EccCodewords);
            byte[] codewords = new byte[data.Length + ecc.Length];
            Array.Copy(data, 0, codewords, 0, data.Length);
            Array.Copy(ecc, 0, codewords, data.Length, ecc.Length);

            bool[,] modules = new bool[Size, Size];
            bool[,] isFunction = new bool[Size, Size];

            for (int i = 0; i < Size; i++)
            {
                SetFunctionModule(modules, isFunction, 6, i, i % 2 == 0);
                SetFunctionModule(modules, isFunction, i, 6, i % 2 == 0);
            }

            int[] centers = { 3, 3, Size - 4, 3, 3, Size - 4 };
            for (int c = 0; c < centers.Length; c += 2)
            {
                int cx = centers[c];
                int cy = centers[c + 1];
                for (int dy = -4; dy <= 4; dy++)
                {
                    for (int dx = -4; dx <= 4; dx++)
                    {
                        int xx = cx + dx;
                        int yy = cy + dy;
                        if (xx < 0 || xx >= Size || yy < 0 || yy >= Size) continue;
                        int dist = Math.Max(Math.Abs(dx), Math.Abs(dy));
                        SetFunctionModule(modules, isFunction, xx, yy, dist != 2 && dist != 4);
                    }
                }
            }

            DrawFormatBits(modules, isFunction, 0);
            SetFunctionModule(modules, isFunction, 8, Size - 8, true);

            int bitIndex = 0;
            for (int right = Size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int vert = 0; vert < Size; vert++)
                {
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j;
                        bool upward = ((right + 1) & 2) == 0;
                        int y = upward ? Size - 1 - vert : vert;
                        if (!isFunction[y, x] && bitIndex < codewords.Length * 8)
                        {
                            bool bit = ((codewords[bitIndex >> 3] >> (7 - (bitIndex & 7))) & 1) != 0;
                            modules[y, x] = bit;
                            bitIndex++;
                        }
                    }
                }
            }

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    if (!isFunction[y, x] && ((x + y) & 1) == 0) modules[y, x] = !modules[y, x];
                }
            }
            return modules;
        }

        private static void SetFunctionModule(bool[,] modules, bool[,] isFunction, int x, int y, bool dark)
        {
            if (x < 0 || x >= Size || y < 0 || y >= Size) return;
            modules[y, x] = dark;
            isFunction[y, x] = true;
        }

        private static void DrawFormatBits(bool[,] modules, bool[,] isFunction, int mask)
        {
            int data = (1 << 3) | mask;
            int rem = data;
            for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
            int bits = ((data << 10) | rem) ^ 0x5412;

            for (int i = 0; i <= 5; i++) SetFunctionModule(modules, isFunction, 8, i, GetBit(bits, i));
            SetFunctionModule(modules, isFunction, 8, 7, GetBit(bits, 6));
            SetFunctionModule(modules, isFunction, 8, 8, GetBit(bits, 7));
            SetFunctionModule(modules, isFunction, 7, 8, GetBit(bits, 8));
            for (int i = 9; i < 15; i++) SetFunctionModule(modules, isFunction, 14 - i, 8, GetBit(bits, i));

            for (int i = 0; i < 8; i++) SetFunctionModule(modules, isFunction, Size - 1 - i, 8, GetBit(bits, i));
            for (int i = 8; i < 15; i++) SetFunctionModule(modules, isFunction, 8, Size - 15 + i, GetBit(bits, i));
        }

        private static bool GetBit(int value, int index)
        {
            return ((value >> index) & 1) != 0;
        }

        private static byte[] BuildDataCodewords(byte[] payload)
        {
            List<bool> bits = new List<bool>();
            AppendBits(bits, 0x4, 4);
            AppendBits(bits, payload.Length, 8);
            foreach (byte b in payload) AppendBits(bits, b, 8);
            int capacity = DataCodewords * 8;
            for (int i = 0; i < 4 && bits.Count < capacity; i++) bits.Add(false);
            while (bits.Count % 8 != 0) bits.Add(false);

            byte[] data = new byte[DataCodewords];
            int pos = 0;
            for (int i = 0; i < bits.Count; i += 8)
            {
                int value = 0;
                for (int j = 0; j < 8; j++) value = (value << 1) | (bits[i + j] ? 1 : 0);
                data[pos++] = (byte)value;
            }
            byte pad = 0xEC;
            while (pos < DataCodewords)
            {
                data[pos++] = pad;
                pad = pad == 0xEC ? (byte)0x11 : (byte)0xEC;
            }
            return data;
        }

        private static void AppendBits(List<bool> bits, int value, int length)
        {
            for (int i = length - 1; i >= 0; i--) bits.Add(((value >> i) & 1) != 0);
        }

        private static byte[] ComputeRemainder(byte[] data, int degree)
        {
            byte[] divisor = ComputeDivisor(degree);
            byte[] result = new byte[degree];
            foreach (byte b in data)
            {
                byte factor = (byte)(b ^ result[0]);
                Array.Copy(result, 1, result, 0, degree - 1);
                result[degree - 1] = 0;
                for (int i = 0; i < degree; i++) result[i] ^= GfMultiply(divisor[i], factor);
            }
            return result;
        }

        private static byte[] ComputeDivisor(int degree)
        {
            byte[] result = new byte[degree];
            result[degree - 1] = 1;
            byte root = 1;
            for (int i = 0; i < degree; i++)
            {
                for (int j = 0; j < result.Length; j++)
                {
                    result[j] = GfMultiply(result[j], root);
                    if (j + 1 < result.Length) result[j] ^= result[j + 1];
                }
                root = GfMultiply(root, 0x02);
            }
            return result;
        }

        private static byte GfMultiply(byte x, byte y)
        {
            int z = 0;
            for (int i = 7; i >= 0; i--)
            {
                z = (z << 1) ^ ((z >> 7) * 0x11D);
                z ^= ((y >> i) & 1) * x;
            }
            return (byte)z;
        }
    }
}