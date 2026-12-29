using ProjectProxy2D.Config;
using ProjectProxy2D.World;

using ProjectProxy2D.Game.Components;
namespace ProjectProxy2D.Game.Systems
{
    /// <summary>
    /// ActorComponent 的公共行为：移动、碰撞、伤害、击退（对应原 Actor 的方法）。
    /// 全部只读写传入的组件，不持有实体状态。
    /// 定点运算统一用 Sloth.Math.Fixed（C 层唯一实现，直连调用）。
    /// </summary>
    internal static class ActorSystem
    {
        public static readonly Fp Half = Sloth.Math.Fixed.FromFloat(0.5f);
        private static readonly Fp Eps = Sloth.Math.Fixed.FromFloat(0.001f);
        private static readonly Fp KnockbackDt = Sloth.Math.Fixed.FromFloat(GameConfig.FixedTimestep);
        private static readonly Fp KnockbackDecay = Sloth.Math.Fixed.FromFloat(GameConfig.KnockbackDecay);

        /// <summary>逻辑帧开始：保留上一帧位置，供渲染插值。</summary>
        public static void BeginTick(ActorComponent a)
        {
            a.PrevX = a.X;
            a.PrevY = a.Y;
        }

        /// <summary>快照恢复公共段：位置/血量/无敌/击退按服务端下发。</summary>
        public static void RestoreState(ActorComponent a, Fp x, Fp y, int hp,
                                        int invulnTicks, int knockbackTicks,
                                        Fp knockbackVx, Fp knockbackVy)
        {
            a.X = x;
            a.Y = y;
            a.PrevX = x;
            a.PrevY = y;
            if (hp > 0) a.Hp = hp;
            a.InvulnTicks = invulnTicks;
            a.KnockbackTicks = knockbackTicks;
            a.KnockbackVx = knockbackVx;
            a.KnockbackVy = knockbackVy;
        }

        /// <summary>逐轴移动并撞墙即停；先 Y 后 X，与模板 movement_system 一致。</summary>
        public static void Move(ActorComponent a, LevelMap world, Fp dx, Fp dy)
        {
            if (dy != 0)
            {
                Fp cand = Sloth.Math.Fixed.Add(a.Y, dy);
                if (!Blocked(a, world, a.X, cand))
                    a.Y = cand;
                else
                    a.Y = SnapAxis(a.Height, cand, dy > 0 ? 1 : -1);
            }

            if (dx != 0)
            {
                Fp cand = Sloth.Math.Fixed.Add(a.X, dx);
                if (!Blocked(a, world, cand, a.Y))
                    a.X = cand;
                else
                    a.X = SnapAxis(a.Width, cand, dx > 0 ? 1 : -1);
            }
        }

        /// <summary>碰撞盒覆盖到的格子是否不可通行；越界视为墙。</summary>
        public static bool Blocked(ActorComponent a, LevelMap world, Fp x, Fp y)
        {
            Fp x1 = Sloth.Math.Fixed.Add(x, a.Width);
            Fp y1 = Sloth.Math.Fixed.Add(y, a.Height);
            int gx0 = Sloth.Math.Fixed.FloorToInt(x);
            int gx1 = Sloth.Math.Fixed.FloorToInt(Sloth.Math.Fixed.Sub(x1, Eps));
            int gy0 = Sloth.Math.Fixed.FloorToInt(y);
            int gy1 = Sloth.Math.Fixed.FloorToInt(Sloth.Math.Fixed.Sub(y1, Eps));

            for (int gy = gy0; gy <= gy1; gy++)
            {
                for (int gx = gx0; gx <= gx1; gx++)
                {
                    if (gx < 0 || gy < 0 || gx >= world.Width || gy >= world.Height)
                        return true;
                    if (world.Collidable(gx, gy))
                        return true;
                }
            }
            return false;
        }

        private static Fp SnapAxis(Fp size, Fp cand, int dir)
        {
            if (dir < 0)
            {
                int g = Sloth.Math.Fixed.FloorToInt(cand);
                return Sloth.Math.Fixed.FromInt(g + 1);
            }
            else
            {
                int g = Sloth.Math.Fixed.FloorToInt(Sloth.Math.Fixed.Sub(Sloth.Math.Fixed.Add(cand, size), Eps));
                return Sloth.Math.Fixed.Sub(Sloth.Math.Fixed.FromInt(g), size);
            }
        }

        public static bool Overlaps(ActorComponent a, ActorComponent other)
        {
            return a.X < Sloth.Math.Fixed.Add(other.X, other.Width) &&
                   Sloth.Math.Fixed.Add(a.X, a.Width) > other.X &&
                   a.Y < Sloth.Math.Fixed.Add(other.Y, other.Height) &&
                   Sloth.Math.Fixed.Add(a.Y, a.Height) > other.Y;
        }

        /// <summary>模板 AI 用左上角坐标算距离，这里保持同一口径。</summary>
        public static Fp DistanceSqTopLeftTo(ActorComponent a, ActorComponent other)
        {
            Fp dx = Sloth.Math.Fixed.Sub(other.X, a.X);
            Fp dy = Sloth.Math.Fixed.Sub(other.Y, a.Y);
            return Sloth.Math.Fixed.Add(Sloth.Math.Fixed.Mul(dx, dx), Sloth.Math.Fixed.Mul(dy, dy));
        }

        public static void TakeDamage(ActorComponent a, int amount)
        {
            if (a.Dead || a.InvulnTicks > 0) return;
            a.Hp -= amount;
            if (a.Hp < 0) a.Hp = 0;
        }

        /// <summary>沿单位方向施加击退；速度按秒计，tick 内再乘固定步长。</summary>
        public static void ApplyKnockback(ActorComponent a, Fp unitX, Fp unitY, Fp speed, int ticks)
        {
            a.KnockbackVx = Sloth.Math.Fixed.Mul(unitX, speed);
            a.KnockbackVy = Sloth.Math.Fixed.Mul(unitY, speed);
            a.KnockbackTicks = ticks;
        }

        public static void TickKnockback(ActorComponent a, LevelMap world)
        {
            if (a.KnockbackTicks <= 0) return;

            Move(a, world, Sloth.Math.Fixed.Mul(a.KnockbackVx, KnockbackDt),
                          Sloth.Math.Fixed.Mul(a.KnockbackVy, KnockbackDt));

            a.KnockbackVx = Sloth.Math.Fixed.Mul(a.KnockbackVx, KnockbackDecay);
            a.KnockbackVy = Sloth.Math.Fixed.Mul(a.KnockbackVy, KnockbackDecay);
            a.KnockbackTicks--;
        }
    }
}
