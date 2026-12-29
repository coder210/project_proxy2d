using ProjectProxy2D.Net;

namespace ProjectProxy2D.Input
{
    /// <summary>
    /// 本地瞄准角量化（对应模板 network_manager collect_aim_yaw_q）：
    /// 键盘/虚拟摇杆共用同一方向掩码，按 dx/dy 合成向量求 8 向角并锁存最后方向。
    /// 量化后的整数随命令进入逻辑，与模板 aim_yaw_quantize 口径一致。
    /// </summary>
    internal sealed class AimQuantize
    {
        private int _latch = Protocol.AimYawInvalid;

        /// <summary>关卡重载时重置锁存（返回 Protocol.AimYawInvalid 便于调用方顺手赋值）。</summary>
        public int Reset()
        {
            _latch = Protocol.AimYawInvalid;
            return _latch;
        }

        /// <summary>按当前输入掩码求量化角；无方向输入时沿用上次锁存方向。</summary>
        public int Resolve(GameplayInputState state)
        {
            if (state == null) return Protocol.AimYawInvalid;
            int dirs = state.Mask & Protocol.InputDirMask;
            if (dirs != 0) _latch = DirMaskToAimYaw(dirs);
            return _latch;
        }

        /// <summary>8 向组合 → 量化角（0..254）；整数运算。</summary>
        private static int DirMaskToAimYaw(int dirs)
        {
            int dx = 0;
            int dy = 0;
            if ((dirs & Protocol.InputRight) != 0) dx += 1;
            if ((dirs & Protocol.InputLeft) != 0) dx -= 1;
            if ((dirs & Protocol.InputDown) != 0) dy += 1;
            if ((dirs & Protocol.InputUp) != 0) dy -= 1;

            int deg;
            if (dx > 0) deg = dy > 0 ? 45 : (dy < 0 ? 315 : 0);
            else if (dx < 0) deg = dy > 0 ? 135 : (dy < 0 ? 225 : 180);
            else deg = dy > 0 ? 90 : 270;

            return (deg * 255) / 360;
        }
    }
}
