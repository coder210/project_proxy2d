using ProjectProxy2D.Config;

using ProjectProxy2D.Game.Components;
namespace ProjectProxy2D.Game.Systems
{
    /// <summary>
    /// BulletComponent 的行为：按秒速度推进，扫掠检测敌人 AABB 与墙体。
    /// 命中/撞墙后先保留一个 tick 供渲染，再移除。
    /// </summary>
    internal static class BulletSystem
    {
        private static readonly Fp Two = Sloth.Math.Fixed.FromInt(2);
        private static readonly Fp Half = Sloth.Math.Fixed.FromFloat(0.5f);
        private static readonly Fp Dt = Sloth.Math.Fixed.FromFloat(GameConfig.FixedTimestep);

        public static void BeginTick(BulletComponent b)
        {
            b.PrevX = b.X;
            b.PrevY = b.Y;
        }

        public static void Tick(BulletComponent b, BattleWorld world)
        {
            if (b.Removed) return;

            if (b.RemoveAfterTick)
            {
                b.Removed = true;
                return;
            }

            if (b.LifeTicks > 0) b.LifeTicks--;
            if (b.LifeTicks <= 0)
            {
                b.RemoveAfterTick = true;
                return;
            }

            Fp startCx = b.CenterX;
            Fp startCy = b.CenterY;
            b.X = Sloth.Math.Fixed.Add(b.X, Sloth.Math.Fixed.Mul(b.Vx, Dt));
            b.Y = Sloth.Math.Fixed.Add(b.Y, Sloth.Math.Fixed.Mul(b.Vy, Dt));
            Fp endCx = b.CenterX;
            Fp endCy = b.CenterY;

            Fp lenSq = Sloth.Math.Fixed.Add(Sloth.Math.Fixed.Mul(b.Vx, b.Vx), Sloth.Math.Fixed.Mul(b.Vy, b.Vy));
            if (lenSq <= 0)
            {
                b.RemoveAfterTick = true;
                return;
            }

            Fp len = Sloth.Math.Fixed.Sqrt(lenSq);
            Fp ux = Sloth.Math.Fixed.Div(b.Vx, len);
            Fp uy = Sloth.Math.Fixed.Div(b.Vy, len);

            if (TipBlocked(world, b, endCx, endCy, ux, uy))
            {
                // 二分逼近墙面，停在贴墙位置。
                Fp loX = startCx, loY = startCy;
                Fp hiX = endCx, hiY = endCy;
                for (int i = 0; i < 10; i++)
                {
                    Fp midX = Sloth.Math.Fixed.Div(Sloth.Math.Fixed.Add(loX, hiX), Two);
                    Fp midY = Sloth.Math.Fixed.Div(Sloth.Math.Fixed.Add(loY, hiY), Two);
                    if (TipBlocked(world, b, midX, midY, ux, uy))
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
                b.X = Sloth.Math.Fixed.Sub(loX, Sloth.Math.Fixed.Mul(b.Width, Half));
                b.Y = Sloth.Math.Fixed.Sub(loY, Sloth.Math.Fixed.Mul(b.Height, Half));
                b.RemoveAfterTick = true;
                return;
            }

            Fp pad = Sloth.Math.Fixed.Mul(b.Width, Half);
            for (int i = 0; i < world.Enemies.Count; i++)
            {
                EnemyComponent enemy = world.Enemies[i];
                if (enemy.Dead) continue;
                if (b.Pierce && b.HitIds.Contains(enemy.Id)) continue;

                Fp rx = Sloth.Math.Fixed.Sub(enemy.X, pad);
                Fp ry = Sloth.Math.Fixed.Sub(enemy.Y, pad);
                Fp rw = Sloth.Math.Fixed.Add(enemy.Width, Sloth.Math.Fixed.Mul(pad, Two));
                Fp rh = Sloth.Math.Fixed.Add(enemy.Height, Sloth.Math.Fixed.Mul(pad, Two));

                if (!SegmentHitsRect(startCx, startCy, endCx, endCy, rx, ry, rw, rh)) continue;

                ActorSystem.TakeDamage(enemy, b.Damage);
                if (b.Knockback > 0 && b.KnockbackTicks > 0)
                {
                    ActorSystem.ApplyKnockback(enemy, ux, uy, b.Knockback, b.KnockbackTicks);
                }

                if (!b.Pierce)
                {
                    b.RemoveAfterTick = true;
                    break;
                }
                // 穿透弹：记下已命中的敌人，本帧继续检查同一条弹道上的其它目标。
                b.HitIds.Add(enemy.Id);
            }
        }

        private static bool TipBlocked(BattleWorld world, BulletComponent b, Fp cx, Fp cy, Fp ux, Fp uy)
        {
            Fp halfLen = Sloth.Math.Fixed.Mul(b.Height, Half);
            Fp wx = Sloth.Math.Fixed.Add(cx, Sloth.Math.Fixed.Mul(ux, halfLen));
            Fp wy = Sloth.Math.Fixed.Add(cy, Sloth.Math.Fixed.Mul(uy, halfLen));
            return world.Map.Collidable(Sloth.Math.Fixed.FloorToInt(wx), Sloth.Math.Fixed.FloorToInt(wy));
        }

        /// <summary>Liang-Barsky 线段-AABB；全部定点，避免浮点误差。</summary>
        private static bool SegmentHitsRect(Fp ax, Fp ay, Fp bx, Fp by,
                                            Fp rx, Fp ry, Fp rw, Fp rh)
        {
            Fp t0 = 0;
            Fp t1 = Sloth.Math.Fixed.One();
            Fp dx = Sloth.Math.Fixed.Sub(bx, ax);
            Fp dy = Sloth.Math.Fixed.Sub(by, ay);

            if (!Clip(Sloth.Math.Fixed.Sub(0, dx), Sloth.Math.Fixed.Sub(ax, rx), ref t0, ref t1)) return false;
            if (!Clip(dx, Sloth.Math.Fixed.Sub(Sloth.Math.Fixed.Add(rx, rw), ax), ref t0, ref t1)) return false;
            if (!Clip(Sloth.Math.Fixed.Sub(0, dy), Sloth.Math.Fixed.Sub(ay, ry), ref t0, ref t1)) return false;
            if (!Clip(dy, Sloth.Math.Fixed.Sub(Sloth.Math.Fixed.Add(ry, rh), ay), ref t0, ref t1)) return false;
            return true;
        }

        private static bool Clip(Fp p, Fp q, ref Fp t0, ref Fp t1)
        {
            if (p == 0) return q >= 0;

            Fp r = Sloth.Math.Fixed.Div(q, p);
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
