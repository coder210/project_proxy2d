using System.Numerics;

namespace JoyGame.Numerics
{
    /// <summary>
    /// 定点数（joy_fp_t：int64 + 32 位小数）的脚本侧别名。
    ///
    /// jmath.h 的 fp_* 已通过 api/generated/jmath_wrappers.c 全量导出，并生成
    /// Joy.Jmath.Fp / JmathFp* 强类型包装，因此这里只做转发，
    /// 不再重复实现算法——两端与引擎共用同一份实现，天然逐位一致。
    ///
    /// 未导出的仅 FloorToInt（模板 movement_fp_floor_to_int 为静态内联，
    /// jmath_wrap.js 未生成包装），用算术右移实现。
    /// </summary>
    internal static class Fixed
    {
        // JOY_FP_ONE（1.0 的定点表示）直接取引擎导出值，不再手抄。
        public static readonly long One = Joy.Jmath.Fp.One();

        // JOY_FP_FRACTIONAL_PLACES 没有导出访问器，由 One 的尾零位数推导，
        // 仅供下面的算术右移使用。
        private static readonly int FracBits = BitOperations.TrailingZeroCount((ulong)One);

        public static long FromFloat(float a) => Joy.Jmath.Fp.FromFloat(a);       // fp_from_float
        public static float ToFloat(long a) => Joy.Jmath.Fp.ToFloat(a);           // fp_to_float
        public static long FromInt(int a) => Joy.Jmath.Fp.FromInt(a);             // fp_from_int
        public static long FromFraction(uint a) => Joy.Jmath.Fp.FromFraction(a);  // fp_from_fraction

        public static long Add(long a, long b) => Joy.Jmath.Fp.Add(a, b);         // fp_add
        public static long Sub(long a, long b) => Joy.Jmath.Fp.Sub(a, b);         // fp_sub
        public static long Mul(long a, long b) => Joy.Jmath.Fp.Mul(a, b);       // fp_mul
        public static long Div(long a, long b) => Joy.Jmath.Fp.Div(a, b);       // fp_div
        public static long Sqrt(long x) => Joy.Jmath.Fp.Sqrt(x);                // fp_sqrt
        public static long Abs(long x) => Joy.Jmath.Fp.Abs(x);                  // fp_abs
        public static long Min(long a, long b) => Joy.Jmath.Fp.Min(a, b);         // fp_min
        public static long Max(long a, long b) => Joy.Jmath.Fp.Max(a, b);         // fp_max

        /// <summary>定点数向下取整转 int（算术右移即 floor，与模板 movement_fp_floor_to_int 一致）。</summary>
        public static int FloorToInt(long x) => (int)(x >> FracBits);
    }
}
