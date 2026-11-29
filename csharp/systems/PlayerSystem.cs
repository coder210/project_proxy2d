using JoyGame.Components;
using JoyGame.Config;
using JoyGame.Runtime;

namespace JoyGame.Systems
{
    /// <summary>
    /// 玩家移动与开火：输入位掩码 → fp 位移 → 边界钳制 → 生成子弹。
    /// 移植 systems/movement_system.h 的公式（fp_mul(speed, tick)、斜向 * 1/√2、先 Y 后 X）
    /// 与 player_shoot_system 的"冷却按逻辑帧计"。
    /// </summary>
    internal static class PlayerSystem
    {
        public static void Update(PlayState s, Player player, float dt)
        {
            long tick = Fixed.FromFloat(dt);
            int bits = player.DirMask & 0x0F;   // bit0 上, bit1 下, bit2 左, bit3 右

            if (bits != 0)
            {
                long step = Fixed.Mul(player.Speed, tick);
                bool diagonal = ((bits & 0x3) != 0) && ((bits & 0xC) != 0);
                long axisStep = diagonal ? Fixed.Mul(step, Fixed.FromFloat(0.70710678f)) : step;

                if ((bits & 0x1) != 0) player.Pos.Y = Fixed.Sub(player.Pos.Y, axisStep);
                if ((bits & 0x2) != 0) player.Pos.Y = Fixed.Add(player.Pos.Y, axisStep);
                if ((bits & 0x4) != 0) player.Pos.X = Fixed.Sub(player.Pos.X, axisStep);
                if ((bits & 0x8) != 0) player.Pos.X = Fixed.Add(player.Pos.X, axisStep);

                UpdateFacing(player, bits);
            }

            ClampToArena(s, player);

            if (player.FireCooldownTicks > 0) player.FireCooldownTicks--;

            if (player.Attack && player.FireCooldownTicks <= 0)
            {
                player.FireCooldownTicks = player.FireIntervalTicks;

                long muzzle = Fixed.FromFloat(GameConfig.PlayerRadius + GameConfig.PlayerMuzzleOffset);
                long speed = Fixed.FromFloat(GameConfig.BulletSpeed);

                var bullet = new Bullet(
                    Fixed.Add(player.Pos.X, Fixed.Mul(player.FacingX, muzzle)),
                    Fixed.Add(player.Pos.Y, Fixed.Mul(player.FacingY, muzzle)))
                {
                    Id = s.Global.NextEntityId++,
                    OwnerConv = player.Conv,
                };
                bullet.Vx = Fixed.Mul(player.FacingX, speed);
                bullet.Vy = Fixed.Mul(player.FacingY, speed);

                s.Bullets.Add(bullet);
                s.BulletsFired++;
            }
        }

        private static void UpdateFacing(Player player, int bits)
        {
            int dx = 0;
            int dy = 0;
            if ((bits & 0x4) != 0) dx -= 1;
            if ((bits & 0x8) != 0) dx += 1;
            if ((bits & 0x1) != 0) dy -= 1;
            if ((bits & 0x2) != 0) dy += 1;
            if (dx == 0 && dy == 0) return;

            if (dx != 0 && dy != 0)
            {
                long diag = Fixed.FromFloat(0.70710678f);
                player.FacingX = dx > 0 ? diag : -diag;
                player.FacingY = dy > 0 ? diag : -diag;
            }
            else
            {
                player.FacingX = Fixed.FromInt(dx);
                player.FacingY = Fixed.FromInt(dy);
            }
        }

        private static void ClampToArena(PlayState s, Player player)
        {
            long margin = Fixed.FromFloat(GameConfig.ArenaMargin + GameConfig.PlayerRadius);
            long maxX = Fixed.FromFloat(s.App.Width - GameConfig.ArenaMargin - GameConfig.PlayerRadius);
            long maxY = Fixed.FromFloat(s.App.Height - GameConfig.ArenaMargin - GameConfig.PlayerRadius);

            if (player.Pos.X < margin) player.Pos.X = margin;
            if (player.Pos.X > maxX) player.Pos.X = maxX;
            if (player.Pos.Y < margin) player.Pos.Y = margin;
            if (player.Pos.Y > maxY) player.Pos.Y = maxY;
        }
    }
}
