using ProjectProxy2D.Config;

using ProjectProxy2D.Game.Components;
namespace ProjectProxy2D.Game.Systems
{
    /// <summary>
    /// 玩家技能结算与攻击盒几何（从 BattleWorld 拆出）。
    /// 只读写传入的 world（实体列表与出站特效队列），不持有战斗状态。
    /// </summary>
    internal static class CombatSystem
    {
        private const int HealBurstLifeTicks = 15;

        /// <summary>按单位方向生成一枚投射物；速度/伤害/弹种取自本次施放的技能档案。</summary>
        public static void SpawnBullet(BattleWorld world, PlayerComponent owner, Fp dirX, Fp dirY,
                                       CombatProfile combat)
        {
            Fp halfW = Sloth.Math.Fixed.FromFloat(GameConfig.BulletHitWid * 0.5f);
            Fp halfH = Sloth.Math.Fixed.FromFloat(GameConfig.BulletHitLen * 0.5f);
            Fp offset = Sloth.Math.Fixed.FromFloat(GameConfig.BulletSpawnOffset);

            Fp cx = Sloth.Math.Fixed.Add(owner.CenterX, Sloth.Math.Fixed.Mul(dirX, offset));
            Fp cy = Sloth.Math.Fixed.Add(owner.CenterY, Sloth.Math.Fixed.Mul(dirY, offset));
            Fp speed = Sloth.Math.Fixed.FromFloat(combat.BulletSpeed);

            world.Bullets.Add(new BulletComponent(world.NextEntityId++, owner.Id,
                Sloth.Math.Fixed.Sub(cx, halfW), Sloth.Math.Fixed.Sub(cy, halfH),
                Sloth.Math.Fixed.Mul(dirX, speed), Sloth.Math.Fixed.Mul(dirY, speed), combat));
        }

        /// <summary>玩家近战：朝指定方向取一个攻击盒，命中第一个敌人。</summary>
        public static void PlayerMeleeAttack(BattleWorld world, PlayerComponent player, int attackDir,
                                             CombatProfile combat)
        {
            EnemyComponent enemy = FirstEnemyInBox(world, player, attackDir,
                Sloth.Math.Fixed.FromFloat(combat.Range), out Fp unitX, out Fp unitY);
            if (enemy == null) return;

            ActorSystem.TakeDamage(enemy, combat.Damage);
            if (combat.Knockback > 0f && combat.KnockbackTicks > 0)
            {
                ActorSystem.ApplyKnockback(enemy, unitX, unitY,
                    Sloth.Math.Fixed.FromFloat(combat.Knockback), combat.KnockbackTicks);
            }
        }

        /// <summary>盾撞：前冲结束后朝同一方向横扫攻击盒内的所有敌人。</summary>
        public static void PlayerBash(BattleWorld world, PlayerComponent player, int attackDir,
                                      CombatProfile combat)
        {
            AttackBox(player, attackDir, Sloth.Math.Fixed.FromFloat(combat.Range),
                      out Fp left, out Fp top, out Fp width, out Fp height,
                      out Fp unitX, out Fp unitY);

            for (int i = 0; i < world.Enemies.Count; i++)
            {
                EnemyComponent enemy = world.Enemies[i];
                if (enemy.Dead || !OverlapsBox(enemy, left, top, width, height)) continue;

                ActorSystem.TakeDamage(enemy, combat.Damage);
                if (combat.Knockback > 0f && combat.KnockbackTicks > 0)
                {
                    ActorSystem.ApplyKnockback(enemy, unitX, unitY,
                        Sloth.Math.Fixed.FromFloat(combat.Knockback), combat.KnockbackTicks);
                }
            }
        }

        /// <summary>处决：命中攻击盒内第一个敌人并直接击杀。</summary>
        public static void PlayerExecute(BattleWorld world, PlayerComponent player, int attackDir,
                                         CombatProfile combat)
        {
            EnemyComponent enemy = FirstEnemyInBox(world, player, attackDir,
                Sloth.Math.Fixed.FromFloat(combat.Range), out _, out _);
            if (enemy == null) return;
            ActorSystem.TakeDamage(enemy, enemy.MaxHp + 1);
        }

        /// <summary>治疗波：给自己和半径内的队友回血，并留下一圈绿色扩散特效。</summary>
        public static void PlayerHeal(BattleWorld world, PlayerComponent caster, CombatProfile combat)
        {
            Fp radius = Sloth.Math.Fixed.FromFloat(combat.HealRadius);
            Fp radiusSq = Sloth.Math.Fixed.Mul(radius, radius);

            for (int i = 0; i < world.Players.Count; i++)
            {
                PlayerComponent p = world.Players[i];
                if (p.Dead) continue;

                Fp dx = Sloth.Math.Fixed.Sub(p.CenterX, caster.CenterX);
                Fp dy = Sloth.Math.Fixed.Sub(p.CenterY, caster.CenterY);
                Fp dSq = Sloth.Math.Fixed.Add(Sloth.Math.Fixed.Mul(dx, dx), Sloth.Math.Fixed.Mul(dy, dy));
                if (dSq > radiusSq) continue;

                p.Hp = System.Math.Min(p.MaxHp, p.Hp + combat.HealAmount);
            }

            world.OutgoingHealBursts.Add(new HealBurstEvent(
                caster.CenterX, caster.CenterY, radius, HealBurstLifeTicks));
        }

        /// <summary>周身范围伤害：以施法者为中心，半径内所有敌人受伤并被向外击退，
        /// 同时留下一圈橙红扩散特效（与治疗波共用特效队列，靠 Kind 区分颜色）。</summary>
        public static void PlayerAoe(BattleWorld world, PlayerComponent caster, CombatProfile combat)
        {
            Fp radius = Sloth.Math.Fixed.FromFloat(combat.AoeRadius);
            Fp radiusSq = Sloth.Math.Fixed.Mul(radius, radius);

            for (int i = 0; i < world.Enemies.Count; i++)
            {
                EnemyComponent enemy = world.Enemies[i];
                if (enemy.Dead || enemy.InvulnTicks > 0) continue;

                Fp dx = Sloth.Math.Fixed.Sub(enemy.CenterX, caster.CenterX);
                Fp dy = Sloth.Math.Fixed.Sub(enemy.CenterY, caster.CenterY);
                Fp dSq = Sloth.Math.Fixed.Add(Sloth.Math.Fixed.Mul(dx, dx), Sloth.Math.Fixed.Mul(dy, dy));
                if (dSq > radiusSq) continue;

                ActorSystem.TakeDamage(enemy, combat.Damage);
                if (combat.Knockback > 0f && combat.KnockbackTicks > 0 && dSq > 0)
                {
                    Fp dist = Sloth.Math.Fixed.Sqrt(dSq);
                    Fp ux = Sloth.Math.Fixed.Div(dx, dist);
                    Fp uy = Sloth.Math.Fixed.Div(dy, dist);
                    ActorSystem.ApplyKnockback(enemy, ux, uy,
                        Sloth.Math.Fixed.FromFloat(combat.Knockback), combat.KnockbackTicks);
                }
            }

            world.OutgoingHealBursts.Add(new HealBurstEvent(
                caster.CenterX, caster.CenterY, radius, HealBurstLifeTicks, true));
        }

        /// <summary>朝 attackDir 取一个攻击盒，返回第一个进入盒内的存活敌人。</summary>
        private static EnemyComponent FirstEnemyInBox(BattleWorld world, PlayerComponent player,
                                                      int attackDir, Fp range,
                                                      out Fp unitX, out Fp unitY)
        {
            AttackBox(player, attackDir, range, out Fp left, out Fp top,
                      out Fp width, out Fp height, out unitX, out unitY);

            for (int i = 0; i < world.Enemies.Count; i++)
            {
                EnemyComponent enemy = world.Enemies[i];
                if (!enemy.Dead && OverlapsBox(enemy, left, top, width, height)) return enemy;
            }
            return null;
        }

        /// <summary>攻击盒几何：起点贴住玩家碰撞盒，长度沿 attackDir。</summary>
        private static void AttackBox(PlayerComponent player, int attackDir, Fp range,
                                      out Fp left, out Fp top, out Fp width, out Fp height,
                                      out Fp unitX, out Fp unitY)
        {
            left = player.X;
            top = player.Y;
            width = player.Width;
            height = player.Height;

            unitX = 0;
            unitY = 0;
            switch (attackDir)
            {
                case 0: // 下
                    top = Sloth.Math.Fixed.Add(player.Y, player.Height);
                    height = range;
                    unitY = Sloth.Math.Fixed.One();
                    break;
                case 1: // 左
                    left = Sloth.Math.Fixed.Sub(player.X, range);
                    width = range;
                    unitX = Sloth.Math.Fixed.Sub(0, Sloth.Math.Fixed.One());
                    break;
                case 2: // 右
                    left = Sloth.Math.Fixed.Add(player.X, player.Width);
                    width = range;
                    unitX = Sloth.Math.Fixed.One();
                    break;
                default: // 上
                    top = Sloth.Math.Fixed.Sub(player.Y, range);
                    height = range;
                    unitY = Sloth.Math.Fixed.Sub(0, Sloth.Math.Fixed.One());
                    break;
            }
        }

        private static bool OverlapsBox(EnemyComponent enemy, Fp left, Fp top, Fp width, Fp height)
        {
            return left < Sloth.Math.Fixed.Add(enemy.X, enemy.Width) &&
                   Sloth.Math.Fixed.Add(left, width) > enemy.X &&
                   top < Sloth.Math.Fixed.Add(enemy.Y, enemy.Height) &&
                   Sloth.Math.Fixed.Add(top, height) > enemy.Y;
        }
    }

    /// <summary>
    /// 逻辑 → 渲染的治疗波表现事件。只携带 Fp 坐标/半径和逻辑期数，
    /// 生命周期与 float 进度由渲染侧的 RenderEffectQueue 管理。
    /// </summary>
    internal readonly struct HealBurstEvent
    {
        public readonly Fp X;
        public readonly Fp Y;
        public readonly Fp Radius;
        public readonly int LifeTicks;
        /// <summary>false=治疗波（绿），true=周身范围伤害（橙红）。</summary>
        public readonly bool IsAoe;

        public HealBurstEvent(Fp x, Fp y, Fp radius, int lifeTicks, bool isAoe = false)
        {
            X = x;
            Y = y;
            Radius = radius;
            LifeTicks = lifeTicks;
            IsAoe = isAoe;
        }
    }
}
