using System;
using ProjectProxy2D.Config;
using ProjectProxy2D.World;

namespace ProjectProxy2D.Game
{
    /// <summary>
    /// 取代模板的 LogicPosition + LogicRect + Health 三件套。
    /// 坐标约定与模板一致：X/Y 是碰撞盒左上角，全部用定点数。
    /// 定点运算统一用 Sloth.Math.Fixed：数学实现只在 C 层（jmath.h）有一份，
    /// 该域绑定为直连调用（见 api/tools/emit_cs.js 的 isDirectMath），不再按名查表。
    /// </summary>
    internal abstract class Actor
    {
        protected static readonly Fp Half = Sloth.Math.Fixed.FromFloat(0.5f);
        private static readonly Fp Eps = Sloth.Math.Fixed.FromFloat(0.001f);
        private static readonly Fp KnockbackDt = Sloth.Math.Fixed.FromFloat(GameConfig.FixedTimestep);
        private static readonly Fp KnockbackDecay = Sloth.Math.Fixed.FromFloat(GameConfig.KnockbackDecay);

        // ---- 身份与坐标 ----
        public int Id;                 // NextEntityId 分配的实体 ID；快照/校验和按它关联
        public Fp X;                   // 碰撞盒左上角，Q32.32 定点
        public Fp Y;
        public Fp PrevX;               // 上一逻辑帧坐标，供 30Hz → 渲染帧插值
        public Fp PrevY;
        public Fp Width;               // 碰撞盒尺寸
        public Fp Height;

        // ---- 生命与状态 ----
        public int Hp;
        public int MaxHp;
        public int FaceDir = 1;        // 0=下 1=左 2=右 3=上
        public int InvulnTicks;        // 出生/受击无敌剩余 tick

        // ---- 击退 ----
        public int KnockbackTicks;     // 剩余击退 tick；>0 时每帧按速度位移并衰减
        public Fp KnockbackVx;         // 击退速度，单位：格/秒
        public Fp KnockbackVy;

        public bool Dead => Hp <= 0;
        public Fp CenterX => Sloth.Math.Fixed.Add(X, Sloth.Math.Fixed.Mul(Width, Half));
        public Fp CenterY => Sloth.Math.Fixed.Add(Y, Sloth.Math.Fixed.Mul(Height, Half));

        /// <summary>逻辑帧开始：保留上一帧位置，供渲染插值。</summary>
        public void BeginTick()
        {
            PrevX = X;
            PrevY = Y;
        }

        /// <summary>逐轴移动并撞墙即停；先 Y 后 X，与模板 movement_system 一致。</summary>
        public void Move(LevelMap world, Fp dx, Fp dy)
        {
            if (dy != 0)
            {
                Fp cand = Sloth.Math.Fixed.Add(Y, dy);
                if (!Blocked(world, X, cand))
                    Y = cand;
                else
                    Y = SnapAxis(Height, cand, dy > 0 ? 1 : -1);
            }

            if (dx != 0)
            {
                Fp cand = Sloth.Math.Fixed.Add(X, dx);
                if (!Blocked(world, cand, Y))
                    X = cand;
                else
                    X = SnapAxis(Width, cand, dx > 0 ? 1 : -1);
            }
        }

        /// <summary>碰撞盒覆盖到的格子是否不可通行；越界视为墙。</summary>
        public bool Blocked(LevelMap world, Fp x, Fp y)
        {
            Fp x1 = Sloth.Math.Fixed.Add(x, Width);
            Fp y1 = Sloth.Math.Fixed.Add(y, Height);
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

        public bool Overlaps(Actor other)
        {
            return X < Sloth.Math.Fixed.Add(other.X, other.Width) &&
                   Sloth.Math.Fixed.Add(X, Width) > other.X &&
                   Y < Sloth.Math.Fixed.Add(other.Y, other.Height) &&
                   Sloth.Math.Fixed.Add(Y, Height) > other.Y;
        }

        /// <summary>模板 AI 用左上角坐标算距离，这里保持同一口径。</summary>
        public Fp DistanceSqTopLeftTo(Actor other)
        {
            Fp dx = Sloth.Math.Fixed.Sub(other.X, X);
            Fp dy = Sloth.Math.Fixed.Sub(other.Y, Y);
            return Sloth.Math.Fixed.Add(Sloth.Math.Fixed.Mul(dx, dx), Sloth.Math.Fixed.Mul(dy, dy));
        }

        public virtual void TakeDamage(int amount)
        {
            if (Dead || InvulnTicks > 0) return;
            Hp -= amount;
            if (Hp < 0) Hp = 0;
        }

        /// <summary>沿单位方向施加击退；速度按秒计，tick 内再乘固定步长。</summary>
        public void ApplyKnockback(Fp unitX, Fp unitY, Fp speed, int ticks)
        {
            KnockbackVx = Sloth.Math.Fixed.Mul(unitX, speed);
            KnockbackVy = Sloth.Math.Fixed.Mul(unitY, speed);
            KnockbackTicks = ticks;
        }

        public void TickKnockback(LevelMap world)
        {
            if (KnockbackTicks <= 0) return;

            Move(world, Sloth.Math.Fixed.Mul(KnockbackVx, KnockbackDt),
                      Sloth.Math.Fixed.Mul(KnockbackVy, KnockbackDt));

            KnockbackVx = Sloth.Math.Fixed.Mul(KnockbackVx, KnockbackDecay);
            KnockbackVy = Sloth.Math.Fixed.Mul(KnockbackVy, KnockbackDecay);
            KnockbackTicks--;
        }
    }
}
