using System;

namespace JoyGame.Runtime
{
    /// <summary>
    /// 定点数（移植自 joy/include/joy/jmath.h 的 joy_fp_t：int64 + 32 位小数）。
    /// 帧同步逻辑一律用 fp 运算，跨端逐位一致；浮点只出现在渲染。
    /// 公式与 jmath.h 一一对应，不做任何"优化"。
    /// </summary>
    internal static class Fixed
    {
        public const int FractionalPlaces = 32;          // JOY_FP_FRACTIONAL_PLACES
        public const long One = 1L << FractionalPlaces;  // JOY_FP_ONE
        public const long MaxValue = long.MaxValue;
        public const long MinValue = long.MinValue;
        public const long Pi = 0x3243F6A88;
        public const long PiOver2 = 0x1921FB544;

        public static long FromFloat(float a) => (long)(One * a);         // fp_from_float
        public static float ToFloat(long a) => a * 1.0f / One;            // fp_to_float
        public static long FromInt(int a) => (long)a << FractionalPlaces; // fp_from_int
        public static long FromFraction(uint a) => a;                     // fp_from_fraction
        public static long Add(long a, long b) => a + b;
        public static long Sub(long a, long b) => a - b;

        public static long Mul(long a, long b)
        {
            unchecked
            {
                long xl = a, yl = b;
                ulong xlo = (ulong)(xl & 0x00000000FFFFFFFF);
                long xhi = xl >> FractionalPlaces;
                ulong ylo = (ulong)(yl & 0x00000000FFFFFFFF);
                long yhi = yl >> FractionalPlaces;
                ulong lolo = xlo * ylo;
                long lohi = (long)xlo * yhi;
                long hilo = xhi * (long)ylo;
                long hihi = xhi * yhi;
                ulong loResult = lolo >> FractionalPlaces;
                long hiResult = hihi << FractionalPlaces;
                return (long)loResult + lohi + hilo + hiResult;
            }
        }

        private static int CountLeadingZeroes(ulong x)
        {
            int result = 0;
            while ((x & 0xF000000000000000UL) == 0) { result += 4; x <<= 4; }
            while ((x & 0x8000000000000000UL) == 0) { result += 1; x <<= 1; }
            return result;
        }

        public static long Div(long a, long b)
        {
            unchecked
            {
                long xl = a, yl = b;
                if (yl == 0) return 0;

                ulong remainder = (ulong)(xl >= 0 ? xl : -xl);
                ulong divider = (ulong)(yl >= 0 ? yl : -yl);
                ulong quotient = 0;
                int bitPos = 64 / 2 + 1;

                while ((divider & 0xF) == 0 && bitPos >= 4) { divider >>= 4; bitPos -= 4; }

                while (remainder != 0 && bitPos >= 0)
                {
                    int shift = CountLeadingZeroes(remainder);
                    if (shift > bitPos) shift = bitPos;

                    remainder <<= shift;
                    bitPos -= shift;

                    ulong div = remainder / divider;
                    remainder = remainder % divider;
                    quotient += div << bitPos;

                    if ((div & ~(0xFFFFFFFFFFFFFFFFUL >> bitPos)) != 0)
                        return ((xl ^ yl) & long.MinValue) == 0 ? MaxValue : MinValue;

                    remainder <<= 1;
                    --bitPos;
                }

                ++quotient;
                long result = (long)(quotient >> 1);
                if (((xl ^ yl) & long.MinValue) != 0) result = -result;
                return result;
            }
        }

        public static long Sqrt(long x)
        {
            unchecked
            {
                if (x < 0) return 0;

                ulong num = (ulong)x;
                ulong result = 0;
                ulong bit = (ulong)1 << (64 - 2);

                while (bit > num) bit >>= 2;

                for (int i = 0; i < 2; ++i)
                {
                    while (bit != 0)
                    {
                        if (num >= result + bit)
                        {
                            num -= result + bit;
                            result = (result >> 1) + bit;
                        }
                        else
                        {
                            result >>= 1;
                        }
                        bit >>= 2;
                    }

                    if (i == 0)
                    {
                        if (num > ((ulong)1 << (64 / 2)) - 1)
                        {
                            num -= result;
                            num = (num << (64 / 2)) - 0x80000000;
                            result = (result << (64 / 2)) + 0x80000000;
                        }
                        else
                        {
                            num <<= (64 / 2);
                            result <<= (64 / 2);
                        }

                        bit = (ulong)1 << (64 / 2 - 2);
                    }
                }
                return (long)result;
            }
        }

        public static long Min(long a, long b) => a < b ? a : b;
        public static long Max(long a, long b) => a > b ? a : b;

        public static long Abs(long x)
        {
            long mask = x >> 63;
            return (x + mask) ^ mask;
        }

        /// <summary>定点数向下取整转 int（算术右移即 floor，与模板 movement_fp_floor_to_int 一致）。</summary>
        public static int FloorToInt(long x) => (int)(x >> FractionalPlaces);
    }
}
