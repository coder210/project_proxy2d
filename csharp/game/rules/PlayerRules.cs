using ProjectProxy2D.Game.Components;
using ProjectProxy2D.Net;

namespace ProjectProxy2D.Game.Rules
{
    /// <summary>
    /// 玩家纯数据变换：命令写入、位置恢复、朝向向量。
    /// 不依赖世界状态与任何 System。
    /// </summary>
    internal static class PlayerRules
    {
        /// <summary>快照/加入帧恢复：直接落到指定左上角。</summary>
        public static void RestorePosition(PlayerComponent p, Fp x, Fp y)
        {
            p.X = x;
            p.Y = y;
            p.PrevX = x;
            p.PrevY = y;
        }

        public static void SetCommand(PlayerComponent p, PlayerCommand command)
        {
            p.MoveBits = command.MoveBits & 0x0Fu;
            p.AimYaw = command.AimYaw;
            p.AttackPressed = command.AttackPressed;
            p.SkillPressed = command.SkillPressed;
        }

        /// <summary>模板 protocol.h 的 input_to_dir：0=下 1=左 2=右 3=上。</summary>
        public static int InputToDir(uint bits)
        {
            if ((bits & (uint)Protocol.InputDown) != 0) return 0;
            if ((bits & (uint)Protocol.InputLeft) != 0) return 1;
            if ((bits & (uint)Protocol.InputRight) != 0) return 2;
            if ((bits & (uint)Protocol.InputUp) != 0) return 3;
            return 0;
        }

        public static void FaceVector(int faceDir, out Fp dx, out Fp dy)
        {
            dx = 0;
            dy = 0;
            switch (faceDir)
            {
                case 0: dy = Sloth.Math.Fixed.One(); break;                              // 下
                case 1: dx = Sloth.Math.Fixed.Sub(0, Sloth.Math.Fixed.One()); break;      // 左
                case 2: dx = Sloth.Math.Fixed.One(); break;                              // 右
                default: dy = Sloth.Math.Fixed.Sub(0, Sloth.Math.Fixed.One()); break;     // 上
            }
        }
    }
}
