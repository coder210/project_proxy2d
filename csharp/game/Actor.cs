using System;
using JoyGame.Config;
using JoyGame.Runtime;
using JoyGame.Systems;

namespace JoyGame.Game
{
    /// <summary>
    /// 取代模板的 LogicPosition + LogicRect + Health 三件套。
    /// 坐标约定与模板一致：X/Y 是碰撞盒左上角，全部用定点数。
    /// </summary>
    internal abstract class Actor
    {
        protected static readonly long Half = Fixed.FromFloat(0.5f);
        private static readonly long Eps = Fixed.FromFloat(0.001f);

        public int Id;
        public long X;
        public long Y;
        public long PrevX;
        public long PrevY;
        public long Width;
        public long Height;
        public int Hp;
        public int MaxHp;
        public int FaceDir = 1;      // 0=下 1=左 2=右 3=上
        public int InvulnTicks;
        public int KnockbackTicks;
        public long KnockbackVx;
        public long KnockbackVy;

        public bool Dead => Hp <= 0;
        public long CenterX => Fixed.Add(X, Fixed.Mul(Width, Half));
        public long CenterY => Fixed.Add(Y, Fixed.Mul(Height, Half));

        /// <summary>逻辑帧开始：保留上一帧位置，供渲染插值。</summary>
        public void BeginTick()
        {
            PrevX = X;
            PrevY = Y;
        }

        /// <summary>逐轴移动并撞墙即停；先 Y 后 X，与模板 movement_system 一致。</summary>
        public void Move(GameWorld world, long dx, long dy)
        {
            if (dy != 0)
            {
                long cand = Fixed.Add(Y, dy);
                if (!Blocked(world, X, cand))
                    Y = cand;
                else
                    Y = SnapAxis(Y, Height, cand, dy > 0 ? 1 : -1);
            }

            if (dx != 0)
            {
                long cand = Fixed.Add(X, dx);
                if (!Blocked(world, cand, Y))
                    X = cand;
                else
                    X = SnapAxis(X, Width, cand, dx > 0 ? 1 : -1);
            }
        }

        /// <summary>碰撞盒覆盖到的格子是否不可通行；越界视为墙。</summary>
        public bool Blocked(GameWorld world, long x, long y)
        {
            long x1 = Fixed.Add(x, Width);
            long y1 = Fixed.Add(y, Height);
            int gx0 = Fixed.FloorToInt(x);
            int gx1 = Fixed.FloorToInt(Fixed.Sub(x1, Eps));
            int gy0 = Fixed.FloorToInt(y);
            int gy1 = Fixed.FloorToInt(Fixed.Sub(y1, Eps));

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

        private static long SnapAxis(long pos, long size, long cand, int dir)
        {
            if (dir < 0)
            {
                int g = Fixed.FloorToInt(cand);
                return Fixed.FromInt(g + 1);
            }
            else
            {
                int g = Fixed.FloorToInt(Fixed.Sub(Fixed.Add(cand, size), Eps));
                return Fixed.Sub(Fixed.FromInt(g), size);
            }
        }

        public bool Overlaps(Actor other)
        {
            return X < Fixed.Add(other.X, other.Width) &&
                   Fixed.Add(X, Width) > other.X &&
                   Y < Fixed.Add(other.Y, other.Height) &&
                   Fixed.Add(Y, Height) > other.Y;
        }

        /// <summary>模板 AI 用左上角坐标算距离，这里保持同一口径。</summary>
        public long DistanceSqTopLeftTo(Actor other)
        {
            long dx = Fixed.Sub(other.X, X);
            long dy = Fixed.Sub(other.Y, Y);
            return Fixed.Add(Fixed.Mul(dx, dx), Fixed.Mul(dy, dy));
        }

        public virtual void TakeDamage(int amount)
        {
            if (Dead || InvulnTicks > 0) return;
            Hp -= amount;
            if (Hp < 0) Hp = 0;
        }

        /// <summary>沿单位方向施加击退；速度按秒计，tick 内再乘固定步长。</summary>
        public void ApplyKnockback(long unitX, long unitY, long speed, int ticks)
        {
            KnockbackVx = Fixed.Mul(unitX, speed);
            KnockbackVy = Fixed.Mul(unitY, speed);
            KnockbackTicks = ticks;
        }

        public void TickKnockback(GameWorld world)
        {
            if (KnockbackTicks <= 0) return;

            long dt = Fixed.FromFloat(GameConfig.FixedTimestep);
            Move(world, Fixed.Mul(KnockbackVx, dt), Fixed.Mul(KnockbackVy, dt));

            long decay = Fixed.FromFloat(GameConfig.KnockbackDecay);
            KnockbackVx = Fixed.Mul(KnockbackVx, decay);
            KnockbackVy = Fixed.Mul(KnockbackVy, decay);
            KnockbackTicks--;
        }
    }
}
