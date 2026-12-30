
namespace ProjectProxy2D.Game.Rules
{
    /// <summary>
    /// 模板 aim_yaw_dir 的 C# 版本：255 个离散朝向，用引擎定点 sin/cos 建表，
    /// 保证两端取到完全相同的方向向量。
    /// </summary>
    internal static class AimTable
    {
        private const int MaxYaw = 254;
        private const Fp TwoPi = 0x6487ED511L;

        private static readonly Fp[] CosTable = new Fp[MaxYaw + 1];
        private static readonly Fp[] SinTable = new Fp[MaxYaw + 1];

        static AimTable()
        {
            for (int i = 0; i <= MaxYaw; i++)
            {
                Fp rad = Sloth.Math.Fixed.Div(Sloth.Math.Fixed.Mul(Sloth.Math.Fixed.FromInt(i), TwoPi), Sloth.Math.Fixed.FromInt(MaxYaw + 1));
                CosTable[i] = Sloth.Math.Fixed.Cos(rad);
                SinTable[i] = Sloth.Math.Fixed.Sin(rad);
            }
        }

        public static void Direction(int yawQ, out Fp dx, out Fp dy)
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
