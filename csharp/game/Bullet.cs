using JoyGame.Config;
using JoyGame.Numerics;

namespace JoyGame.Game
{
    /// <summary>
    /// 箭/子弹：按秒速度推进，扫掠检测敌人 AABB 与墙体。
    /// 与模板一致，命中/撞墙后先保留一个 tick 供渲染，再移除。
    /// </summary>
    internal sealed class Bullet
    {
        private static readonly long Two = Fixed.FromInt(2);

        public int Id;
        public int OwnerId;
        public long X;
        public long Y;
        public long PrevX;
        public long PrevY;
        public long Vx;
        public long Vy;
        public long Width;
        public long Height;
        public int Damage;
        public int LifeTicks;
        public bool RemoveAfterTick;
        public bool Removed;

        public long CenterX => Fixed.Add(X, Fixed.Mul(Width, Fixed.FromFloat(0.5f)));
        public long CenterY => Fixed.Add(Y, Fixed.Mul(Height, Fixed.FromFloat(0.5f)));

        public Bullet(int id, int ownerId, long x, long y, long vx, long vy)
        {
            Id = id;
            OwnerId = ownerId;
            X = x;
            Y = y;
            PrevX = x;
            PrevY = y;
            Vx = vx;
            Vy = vy;
            Width = Fixed.FromFloat(GameConfig.BulletHitWid);
            Height = Fixed.FromFloat(GameConfig.BulletHitLen);
            Damage = GameConfig.BulletDamage;
            LifeTicks = GameConfig.BulletLifeTicks;
        }

        public void BeginTick()
        {
            PrevX = X;
            PrevY = Y;
        }

        public void Tick(BattleWorld world)
        {
            if (Removed) return;

            if (RemoveAfterTick)
            {
                Removed = true;
                return;
            }

            if (LifeTicks > 0) LifeTicks--;
            if (LifeTicks <= 0)
            {
                RemoveAfterTick = true;
                return;
            }

            long startCx = CenterX;
            long startCy = CenterY;
            long dt = Fixed.FromFloat(GameConfig.FixedTimestep);
            X = Fixed.Add(X, Fixed.Mul(Vx, dt));
            Y = Fixed.Add(Y, Fixed.Mul(Vy, dt));
            long endCx = CenterX;
            long endCy = CenterY;

            long lenSq = Fixed.Add(Fixed.Mul(Vx, Vx), Fixed.Mul(Vy, Vy));
            if (lenSq <= 0)
            {
                RemoveAfterTick = true;
                return;
            }

            long len = Fixed.Sqrt(lenSq);
            long ux = Fixed.Div(Vx, len);
            long uy = Fixed.Div(Vy, len);

            if (TipBlocked(world, endCx, endCy, ux, uy))
            {
                // 二分逼近墙面，停在贴墙位置。
                long loX = startCx, loY = startCy;
                long hiX = endCx, hiY = endCy;
                for (int i = 0; i < 10; i++)
                {
                    long midX = Fixed.Div(Fixed.Add(loX, hiX), Two);
                    long midY = Fixed.Div(Fixed.Add(loY, hiY), Two);
                    if (TipBlocked(world, midX, midY, ux, uy))
                    {
                        hiX = midX;
                        hiY = midY;
                    }
                    else
                    {
                        loX = midX;
                        loY = midY;
                    }
                }
                X = Fixed.Sub(loX, Fixed.Mul(Width, Fixed.FromFloat(0.5f)));
                Y = Fixed.Sub(loY, Fixed.Mul(Height, Fixed.FromFloat(0.5f)));
                RemoveAfterTick = true;
                return;
            }

            long pad = Fixed.Mul(Width, Fixed.FromFloat(0.5f));
            for (int i = 0; i < world.Enemies.Count; i++)
            {
                Enemy enemy = world.Enemies[i];
                if (enemy.Dead) continue;

                long rx = Fixed.Sub(enemy.X, pad);
                long ry = Fixed.Sub(enemy.Y, pad);
                long rw = Fixed.Add(enemy.Width, Fixed.Mul(pad, Two));
                long rh = Fixed.Add(enemy.Height, Fixed.Mul(pad, Two));

                if (!SegmentHitsRect(startCx, startCy, endCx, endCy, rx, ry, rw, rh)) continue;

                enemy.TakeDamage(Damage);
                enemy.ApplyKnockback(ux, uy,
                    Fixed.FromFloat(GameConfig.KnockbackSpeed), GameConfig.KnockbackTicks);
                RemoveAfterTick = true;
                break;
            }
        }

        private static bool TipBlocked(BattleWorld world, long cx, long cy, long ux, long uy)
        {
            long halfLen = Fixed.Mul(Fixed.FromFloat(GameConfig.BulletHitLen), Fixed.FromFloat(0.5f));
            long wx = Fixed.Add(cx, Fixed.Mul(ux, halfLen));
            long wy = Fixed.Add(cy, Fixed.Mul(uy, halfLen));
            return world.Map.Collidable(Fixed.FloorToInt(wx), Fixed.FloorToInt(wy));
        }

        /// <summary>Liang-Barsky 线段-AABB；全部定点，避免浮点误差。</summary>
        private static bool SegmentHitsRect(long ax, long ay, long bx, long by,
                                            long rx, long ry, long rw, long rh)
        {
            long t0 = 0;
            long t1 = Fixed.One;
            long dx = Fixed.Sub(bx, ax);
            long dy = Fixed.Sub(by, ay);

            if (!Clip(Fixed.Sub(0, dx), Fixed.Sub(ax, rx), ref t0, ref t1)) return false;
            if (!Clip(dx, Fixed.Sub(Fixed.Add(rx, rw), ax), ref t0, ref t1)) return false;
            if (!Clip(Fixed.Sub(0, dy), Fixed.Sub(ay, ry), ref t0, ref t1)) return false;
            if (!Clip(dy, Fixed.Sub(Fixed.Add(ry, rh), ay), ref t0, ref t1)) return false;
            return true;
        }

        private static bool Clip(long p, long q, ref long t0, ref long t1)
        {
            if (p == 0) return q >= 0;

            long r = Fixed.Div(q, p);
            if (p < 0)
            {
                if (r > t1) return false;
                if (r > t0) t0 = r;
            }
            else
            {
                if (r < t0) return false;
                if (r < t1) t1 = r;
            }
            return true;
        }
    }
}
