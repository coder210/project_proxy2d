using ProjectProxy2D.Config;
using ProjectProxy2D.World;
using ProjectProxy2D.Game.Components;

namespace ProjectProxy2D.Game.Rules
{
    /// <summary>
    /// 纯规则函数：逐轴移动、墙体碰撞、击退位移。
    /// 只读写传入的组件与地图，不扫描实体列表、不持有状态、不调用任何 System。
    /// </summary>
    internal static class MovementRules
    {
        private static readonly Fp Eps = Sloth.Math.Fixed.FromFloat(0.001f);
        private static readonly Fp KnockbackDt = Sloth.Math.Fixed.FromFloat(GameConfig.FixedTimestep);
        private static readonly Fp KnockbackDecay = Sloth.Math.Fixed.FromFloat(GameConfig.KnockbackDecay);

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

        /// <summary>击退位移一步：撞墙同样走 Move，速度按固定步长衰减。</summary>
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
