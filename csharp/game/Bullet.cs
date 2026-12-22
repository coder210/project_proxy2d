using System.Collections.Generic;
using ProjectProxy2D.Config;

namespace ProjectProxy2D.Game
{
    /// <summary>
    /// 箭/子弹：按秒速度推进，扫掠检测敌人 AABB 与墙体。
    /// 与模板一致，命中/撞墙后先保留一个 tick 供渲染，再移除。
    /// </summary>
    internal sealed class Bullet
    {
        private static readonly Fp Two = Sloth.Math.Fixed.FromInt(2);
        private static readonly Fp Half = Sloth.Math.Fixed.FromFloat(0.5f);
        private static readonly Fp Dt = Sloth.Math.Fixed.FromFloat(GameConfig.FixedTimestep);

        // ---- 身份与坐标 ----
        public int Id;                 // NextEntityId 分配的实体 ID
        public int OwnerId;            // 发射者 Player.Id
        public Fp X;                   // 碰撞盒左上角，Q32.32 定点
        public Fp Y;
        public Fp PrevX;               // 上一逻辑帧坐标，供渲染插值
        public Fp PrevY;

        // ---- 运动与碰撞 ----
        public Fp Vx;                  // 速度，格/秒
        public Fp Vy;
        public Fp Width;               // 碰撞盒尺寸
        public Fp Height;
        public int LifeTicks;          // 剩余存活 tick，归零后标记 RemoveAfterTick

        // ---- 伤害与表现 ----
        public int Damage;
        public int Kind;               // 0=箭 1=魔法弹（纯表现，不参与校验和）
        public bool Pierce;            // 命中后继续飞行（法师魔弹）
        public readonly List<int> HitIds = new List<int>();   // 已穿透过的敌人，避免同一发重复结算
        public Fp Knockback;           // 击退速度，格/秒；0 表示不击退
        public int KnockbackTicks;     // 击退持续 tick

        // ---- 生命周期 ----
        public bool RemoveAfterTick;   // 本帧命中/撞墙/超时，下一帧清理（保留一帧供渲染）
        public bool Removed;           // 已清理，Cleanup 会移出列表

        public Fp CenterX => Sloth.Math.Fixed.Add(X, Sloth.Math.Fixed.Mul(Width, Half));
        public Fp CenterY => Sloth.Math.Fixed.Add(Y, Sloth.Math.Fixed.Mul(Height, Half));

        public Bullet(int id, int ownerId, Fp x, Fp y, Fp vx, Fp vy, CombatProfile combat)
        {
            Id = id;
            OwnerId = ownerId;
            X = x;
            Y = y;
            PrevX = x;
            PrevY = y;
            Vx = vx;
            Vy = vy;
            Kind = combat.BulletKind;
            if (Kind == 1)
            {
                // 魔法弹：短粗方形弹体，贴图不用箭。
                Width = Sloth.Math.Fixed.FromFloat(GameConfig.BulletHitWid * 2f);
                Height = Width;
            }
            else
            {
                Width = Sloth.Math.Fixed.FromFloat(GameConfig.BulletHitWid);
                Height = Sloth.Math.Fixed.FromFloat(GameConfig.BulletHitLen);
            }
            Damage = combat.Damage;
            Pierce = combat.Pierce;
            Knockback = Sloth.Math.Fixed.FromFloat(combat.Knockback);
            KnockbackTicks = combat.KnockbackTicks;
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

            Fp startCx = CenterX;
            Fp startCy = CenterY;
            X = Sloth.Math.Fixed.Add(X, Sloth.Math.Fixed.Mul(Vx, Dt));
            Y = Sloth.Math.Fixed.Add(Y, Sloth.Math.Fixed.Mul(Vy, Dt));
            Fp endCx = CenterX;
            Fp endCy = CenterY;

            Fp lenSq = Sloth.Math.Fixed.Add(Sloth.Math.Fixed.Mul(Vx, Vx), Sloth.Math.Fixed.Mul(Vy, Vy));
            if (lenSq <= 0)
            {
                RemoveAfterTick = true;
                return;
            }

            Fp len = Sloth.Math.Fixed.Sqrt(lenSq);
            Fp ux = Sloth.Math.Fixed.Div(Vx, len);
            Fp uy = Sloth.Math.Fixed.Div(Vy, len);

            if (TipBlocked(world, endCx, endCy, ux, uy))
            {
                // 二分逼近墙面，停在贴墙位置。
                Fp loX = startCx, loY = startCy;
                Fp hiX = endCx, hiY = endCy;
                for (int i = 0; i < 10; i++)
                {
                    Fp midX = Sloth.Math.Fixed.Div(Sloth.Math.Fixed.Add(loX, hiX), Two);
                    Fp midY = Sloth.Math.Fixed.Div(Sloth.Math.Fixed.Add(loY, hiY), Two);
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
                X = Sloth.Math.Fixed.Sub(loX, Sloth.Math.Fixed.Mul(Width, Half));
                Y = Sloth.Math.Fixed.Sub(loY, Sloth.Math.Fixed.Mul(Height, Half));
                RemoveAfterTick = true;
                return;
            }

            Fp pad = Sloth.Math.Fixed.Mul(Width, Half);
            for (int i = 0; i < world.Enemies.Count; i++)
            {
                Enemy enemy = world.Enemies[i];
                if (enemy.Dead) continue;
                if (Pierce && HitIds.Contains(enemy.Id)) continue;

                Fp rx = Sloth.Math.Fixed.Sub(enemy.X, pad);
                Fp ry = Sloth.Math.Fixed.Sub(enemy.Y, pad);
                Fp rw = Sloth.Math.Fixed.Add(enemy.Width, Sloth.Math.Fixed.Mul(pad, Two));
                Fp rh = Sloth.Math.Fixed.Add(enemy.Height, Sloth.Math.Fixed.Mul(pad, Two));

                if (!SegmentHitsRect(startCx, startCy, endCx, endCy, rx, ry, rw, rh)) continue;

                enemy.TakeDamage(Damage);
                if (Knockback > 0 && KnockbackTicks > 0)
                {
                    enemy.ApplyKnockback(ux, uy, Knockback, KnockbackTicks);
                }

                if (!Pierce)
                {
                    RemoveAfterTick = true;
                    break;
                }
                // 穿透弹：记下已命中的敌人，本帧继续检查同一条弹道上的其它目标。
                HitIds.Add(enemy.Id);
            }
        }

        private bool TipBlocked(MatchState world, Fp cx, Fp cy, Fp ux, Fp uy)
        {
            Fp halfLen = Sloth.Math.Fixed.Mul(Height, Half);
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
