using System;
using JoyGame.Config;
using JoyGame.World;

namespace JoyGame.Game
{
    /// <summary>
    /// 取代模板的 LogicPosition + LogicRect + Health 三件套。
    /// 坐标约定与模板一致：X/Y 是碰撞盒左上角，全部用定点数。
    /// </summary>
    internal abstract class Actor
    {
        protected static readonly long Half = Joy.Jmath.Fp.FromFloat(0.5f);
        private static readonly long Eps = Joy.Jmath.Fp.FromFloat(0.001f);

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
        public long CenterX => Joy.Jmath.Fp.Add(X, Joy.Jmath.Fp.Mul(Width, Half));
        public long CenterY => Joy.Jmath.Fp.Add(Y, Joy.Jmath.Fp.Mul(Height, Half));

        /// <summary>逻辑帧开始：保留上一帧位置，供渲染插值。</summary>
        public void BeginTick()
        {
            PrevX = X;
            PrevY = Y;
        }

        /// <summary>逐轴移动并撞墙即停；先 Y 后 X，与模板 movement_system 一致。</summary>
        public void Move(LevelMap world, long dx, long dy)
        {
            if (dy != 0)
            {
                long cand = Joy.Jmath.Fp.Add(Y, dy);
                if (!Blocked(world, X, cand))
                    Y = cand;
                else
                    Y = SnapAxis(Y, Height, cand, dy > 0 ? 1 : -1);
            }

            if (dx != 0)
            {
                long cand = Joy.Jmath.Fp.Add(X, dx);
                if (!Blocked(world, cand, Y))
                    X = cand;
                else
                    X = SnapAxis(X, Width, cand, dx > 0 ? 1 : -1);
            }
        }

        /// <summary>碰撞盒覆盖到的格子是否不可通行；越界视为墙。</summary>
        public bool Blocked(LevelMap world, long x, long y)
        {
            long x1 = Joy.Jmath.Fp.Add(x, Width);
            long y1 = Joy.Jmath.Fp.Add(y, Height);
            int gx0 = Joy.Jmath.Fp.FloorToInt(x);
            int gx1 = Joy.Jmath.Fp.FloorToInt(Joy.Jmath.Fp.Sub(x1, Eps));
            int gy0 = Joy.Jmath.Fp.FloorToInt(y);
            int gy1 = Joy.Jmath.Fp.FloorToInt(Joy.Jmath.Fp.Sub(y1, Eps));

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
                int g = Joy.Jmath.Fp.FloorToInt(cand);
                return Joy.Jmath.Fp.FromInt(g + 1);
            }
            else
            {
                int g = Joy.Jmath.Fp.FloorToInt(Joy.Jmath.Fp.Sub(Joy.Jmath.Fp.Add(cand, size), Eps));
                return Joy.Jmath.Fp.Sub(Joy.Jmath.Fp.FromInt(g), size);
            }
        }

        public bool Overlaps(Actor other)
        {
            return X < Joy.Jmath.Fp.Add(other.X, other.Width) &&
                   Joy.Jmath.Fp.Add(X, Width) > other.X &&
                   Y < Joy.Jmath.Fp.Add(other.Y, other.Height) &&
                   Joy.Jmath.Fp.Add(Y, Height) > other.Y;
        }

        /// <summary>模板 AI 用左上角坐标算距离，这里保持同一口径。</summary>
        public long DistanceSqTopLeftTo(Actor other)
        {
            long dx = Joy.Jmath.Fp.Sub(other.X, X);
            long dy = Joy.Jmath.Fp.Sub(other.Y, Y);
            return Joy.Jmath.Fp.Add(Joy.Jmath.Fp.Mul(dx, dx), Joy.Jmath.Fp.Mul(dy, dy));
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
            KnockbackVx = Joy.Jmath.Fp.Mul(unitX, speed);
            KnockbackVy = Joy.Jmath.Fp.Mul(unitY, speed);
            KnockbackTicks = ticks;
        }

        public void TickKnockback(LevelMap world)
        {
            if (KnockbackTicks <= 0) return;

            long dt = Joy.Jmath.Fp.FromFloat(GameConfig.FixedTimestep);
            Move(world, Joy.Jmath.Fp.Mul(KnockbackVx, dt), Joy.Jmath.Fp.Mul(KnockbackVy, dt));

            long decay = Joy.Jmath.Fp.FromFloat(GameConfig.KnockbackDecay);
            KnockbackVx = Joy.Jmath.Fp.Mul(KnockbackVx, decay);
            KnockbackVy = Joy.Jmath.Fp.Mul(KnockbackVy, decay);
            KnockbackTicks--;
        }
    }
}
