using JoyGame.Config;

namespace JoyGame.Game
{
    /// <summary>
    /// 箭/子弹：按秒速度推进，扫掠检测敌人 AABB 与墙体。
    /// 与模板一致，命中/撞墙后先保留一个 tick 供渲染，再移除。
    /// </summary>
    internal sealed class Bullet
    {
        private static readonly long Two = Joy.Jmath.Fp.FromInt(2);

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

        public long CenterX => Joy.Jmath.Fp.Add(X, Joy.Jmath.Fp.Mul(Width, Joy.Jmath.Fp.FromFloat(0.5f)));
        public long CenterY => Joy.Jmath.Fp.Add(Y, Joy.Jmath.Fp.Mul(Height, Joy.Jmath.Fp.FromFloat(0.5f)));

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
            Width = Joy.Jmath.Fp.FromFloat(GameConfig.BulletHitWid);
            Height = Joy.Jmath.Fp.FromFloat(GameConfig.BulletHitLen);
            Damage = GameConfig.BulletDamage;
            LifeTicks = GameConfig.BulletLifeTicks;
        }

        public void BeginTick()
        {
            PrevX = X;
            PrevY = Y;
        }

        public void Tick(MatchState world)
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
            long dt = Joy.Jmath.Fp.FromFloat(GameConfig.FixedTimestep);
            X = Joy.Jmath.Fp.Add(X, Joy.Jmath.Fp.Mul(Vx, dt));
            Y = Joy.Jmath.Fp.Add(Y, Joy.Jmath.Fp.Mul(Vy, dt));
            long endCx = CenterX;
            long endCy = CenterY;

            long lenSq = Joy.Jmath.Fp.Add(Joy.Jmath.Fp.Mul(Vx, Vx), Joy.Jmath.Fp.Mul(Vy, Vy));
            if (lenSq <= 0)
            {
                RemoveAfterTick = true;
                return;
            }

            long len = Joy.Jmath.Fp.Sqrt(lenSq);
            long ux = Joy.Jmath.Fp.Div(Vx, len);
            long uy = Joy.Jmath.Fp.Div(Vy, len);

            if (TipBlocked(world, endCx, endCy, ux, uy))
            {
                // 二分逼近墙面，停在贴墙位置。
                long loX = startCx, loY = startCy;
                long hiX = endCx, hiY = endCy;
                for (int i = 0; i < 10; i++)
                {
                    long midX = Joy.Jmath.Fp.Div(Joy.Jmath.Fp.Add(loX, hiX), Two);
                    long midY = Joy.Jmath.Fp.Div(Joy.Jmath.Fp.Add(loY, hiY), Two);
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
                X = Joy.Jmath.Fp.Sub(loX, Joy.Jmath.Fp.Mul(Width, Joy.Jmath.Fp.FromFloat(0.5f)));
                Y = Joy.Jmath.Fp.Sub(loY, Joy.Jmath.Fp.Mul(Height, Joy.Jmath.Fp.FromFloat(0.5f)));
                RemoveAfterTick = true;
                return;
            }

            long pad = Joy.Jmath.Fp.Mul(Width, Joy.Jmath.Fp.FromFloat(0.5f));
            for (int i = 0; i < world.Enemies.Count; i++)
            {
                Enemy enemy = world.Enemies[i];
                if (enemy.Dead) continue;

                long rx = Joy.Jmath.Fp.Sub(enemy.X, pad);
                long ry = Joy.Jmath.Fp.Sub(enemy.Y, pad);
                long rw = Joy.Jmath.Fp.Add(enemy.Width, Joy.Jmath.Fp.Mul(pad, Two));
                long rh = Joy.Jmath.Fp.Add(enemy.Height, Joy.Jmath.Fp.Mul(pad, Two));

                if (!SegmentHitsRect(startCx, startCy, endCx, endCy, rx, ry, rw, rh)) continue;

                enemy.TakeDamage(Damage);
                enemy.ApplyKnockback(ux, uy,
                    Joy.Jmath.Fp.FromFloat(GameConfig.KnockbackSpeed), GameConfig.KnockbackTicks);
                RemoveAfterTick = true;
                break;
            }
        }

        private static bool TipBlocked(MatchState world, long cx, long cy, long ux, long uy)
        {
            long halfLen = Joy.Jmath.Fp.Mul(Joy.Jmath.Fp.FromFloat(GameConfig.BulletHitLen), Joy.Jmath.Fp.FromFloat(0.5f));
            long wx = Joy.Jmath.Fp.Add(cx, Joy.Jmath.Fp.Mul(ux, halfLen));
            long wy = Joy.Jmath.Fp.Add(cy, Joy.Jmath.Fp.Mul(uy, halfLen));
            return world.Map.Collidable(Joy.Jmath.Fp.FloorToInt(wx), Joy.Jmath.Fp.FloorToInt(wy));
        }

        /// <summary>Liang-Barsky 线段-AABB；全部定点，避免浮点误差。</summary>
        private static bool SegmentHitsRect(long ax, long ay, long bx, long by,
                                            long rx, long ry, long rw, long rh)
        {
            long t0 = 0;
            long t1 = Joy.Jmath.Fp.One();
            long dx = Joy.Jmath.Fp.Sub(bx, ax);
            long dy = Joy.Jmath.Fp.Sub(by, ay);

            if (!Clip(Joy.Jmath.Fp.Sub(0, dx), Joy.Jmath.Fp.Sub(ax, rx), ref t0, ref t1)) return false;
            if (!Clip(dx, Joy.Jmath.Fp.Sub(Joy.Jmath.Fp.Add(rx, rw), ax), ref t0, ref t1)) return false;
            if (!Clip(Joy.Jmath.Fp.Sub(0, dy), Joy.Jmath.Fp.Sub(ay, ry), ref t0, ref t1)) return false;
            if (!Clip(dy, Joy.Jmath.Fp.Sub(Joy.Jmath.Fp.Add(ry, rh), ay), ref t0, ref t1)) return false;
            return true;
        }

        private static bool Clip(long p, long q, ref long t0, ref long t1)
        {
            if (p == 0) return q >= 0;

            long r = Joy.Jmath.Fp.Div(q, p);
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
