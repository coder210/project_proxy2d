using Joy.Api;
using JoyGame.Runtime;

namespace JoyGame.Game
{
    /// <summary>
    /// 模板 aim_yaw_dir 的 C# 版本：255 个离散朝向，用引擎定点 sin/cos 建表，
    /// 保证两端取到完全相同的方向向量。
    /// </summary>
    internal static class AimTable
    {
        private const int MaxYaw = 254;
        private const long TwoPi = 0x6487ED511L;

        private static readonly long[] CosTable = new long[MaxYaw + 1];
        private static readonly long[] SinTable = new long[MaxYaw + 1];

        static AimTable()
        {
            for (int i = 0; i <= MaxYaw; i++)
            {
                long rad = Fixed.Div(Fixed.Mul(Fixed.FromInt(i), TwoPi), Fixed.FromInt(MaxYaw + 1));
                CosTable[i] = Bindings.JoyMathFpCos(rad);
                SinTable[i] = Bindings.JoyMathFpSin(rad);
            }
        }

        public static void Direction(int yawQ, out long dx, out long dy)
        {
            if (yawQ < 0 || yawQ > MaxYaw) yawQ = 0;
            dx = CosTable[yawQ];
            dy = SinTable[yawQ];
        }

        /// <summary>把连续朝向吸到 4 向：0=下 1=左 2=右 3=上；无效朝向回退到 faceDir。</summary>
        public static int SnapDirection(int yawQ, int faceDir)
        {
            if (yawQ < 0 || yawQ > MaxYaw) return faceDir;

            // 与模板 melee_attack_system 的阈值保持一致。
            int deg = (yawQ * 360) / (MaxYaw + 1);
            if (deg <= 45 || deg > 315) return 2; // 右
            if (deg <= 135) return 0;             // 下
            if (deg <= 225) return 1;             // 左
            return 3;                             // 上
        }
    }
}
