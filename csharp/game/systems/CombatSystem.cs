using ProjectProxy2D.Config;
using ProjectProxy2D.Game.Components;
using ProjectProxy2D.Game.Rules;

namespace ProjectProxy2D.Game.Systems
{
    /// <summary>
    /// 玩家攻击结算系统（对应模板 melee_attack_system + player_shoot_system）：
    /// 消费 PlayerSystem 写入的 PendingAttack，按当前技能档案结算近战/技能/远程攻击，
    /// 直接写敌人血量/击退、生成子弹与表现事件。只调用纯规则，不调用其它 System。
    /// </summary>
    internal static class CombatSystem
    {
        private const int HealBurstLifeTicks = 15;

        public static void TickAll(BattleWorld world)
        {
            for (int i = 0; i < world.Players.Count; i++)
            {
                PlayerComponent p = world.Players[i];
                if (!p.PendingAttack) continue;
                p.PendingAttack = false;
                Resolve(world, p);
            }
        }

        private static void Resolve(BattleWorld world, PlayerComponent p)
        {
            CombatProfile combat = p.AttackSkill != 0 ? p.Secondary : p.Primary;
            switch (combat.Mode)
            {
                case CombatMode.Heal:
                    PlayerHeal(world, p, combat);
                    break;

                case CombatMode.Aoe:
                    PlayerAoe(world, p, combat);
                    break;

                case CombatMode.Execute:
                    PlayerExecute(world, p, p.AttackDir, combat);
                    break;

                case CombatMode.Bash:
                    PlayerBash(world, p, p.AttackDir, combat);
                    break;

                case CombatMode.Ranged:
                    FireBullet(p, world, combat);
                    break;

                default:
                    PlayerMeleeAttack(world, p, AimTable.SnapDirection(p.AimYaw, p.FaceDir), combat);
                    break;
            }
        }

        private static void FireBullet(PlayerComponent p, BattleWorld world, CombatProfile combat)
        {
            Fp dirX;
            Fp dirY;
            if (p.AimYaw >= 0 && p.AimYaw <= 254)
            {
                AimTable.Direction(p.AimYaw, out dirX, out dirY);
            }
            else
            {
                // 键盘玩家没有摇杆瞄准数据，退回最后一次移动朝向。
                PlayerRules.FaceVector(p.FaceDir, out dirX, out dirY);
            }

            SpawnBullet(world, p, dirX, dirY, combat);
            p.ArrowGoneTicks = GameConfig.ArrowGoneTicks;
            // 与模板一致：只有真正生成箭才播弓弦声，被冷却吞掉的连点不响。
            p.FiredKind = combat.BulletKind;
        }

        /// <summary>按单位方向生成一枚投射物；速度/伤害/弹种取自本次施放的技能档案。</summary>
        private static void SpawnBullet(BattleWorld world, PlayerComponent owner, Fp dirX, Fp dirY,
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
        private static void PlayerMeleeAttack(BattleWorld world, PlayerComponent player, int attackDir,
                                              CombatProfile combat)
        {
            EnemyComponent enemy = FirstEnemyInBox(world, player, attackDir,
                Sloth.Math.Fixed.FromFloat(combat.Range), out Fp unitX, out Fp unitY);
            if (enemy == null) return;

            CombatRules.TakeDamage(enemy, combat.Damage);
            if (combat.Knockback > 0f && combat.KnockbackTicks > 0)
            {
                CombatRules.ApplyKnockback(enemy, unitX, unitY,
                    Sloth.Math.Fixed.FromFloat(combat.Knockback), combat.KnockbackTicks);
            }
        }

        /// <summary>盾撞：前冲结束后朝同一方向横扫攻击盒内的所有敌人。</summary>
        private static void PlayerBash(BattleWorld world, PlayerComponent player, int attackDir,
                                       CombatProfile combat)
        {
            GeometryRules.AttackBox(player, attackDir, Sloth.Math.Fixed.FromFloat(combat.Range),
                      out Fp left, out Fp top, out Fp width, out Fp height,
                      out Fp unitX, out Fp unitY);

            for (int i = 0; i < world.Enemies.Count; i++)
            {
                EnemyComponent enemy = world.Enemies[i];
                if (enemy.Dead || !GeometryRules.OverlapsBox(enemy, left, top, width, height)) continue;

                CombatRules.TakeDamage(enemy, combat.Damage);
                if (combat.Knockback > 0f && combat.KnockbackTicks > 0)
                {
                    CombatRules.ApplyKnockback(enemy, unitX, unitY,
                        Sloth.Math.Fixed.FromFloat(combat.Knockback), combat.KnockbackTicks);
                }
            }
        }

        /// <summary>处决：命中攻击盒内第一个敌人并直接击杀。</summary>
        private static void PlayerExecute(BattleWorld world, PlayerComponent player, int attackDir,
                                          CombatProfile combat)
        {
            EnemyComponent enemy = FirstEnemyInBox(world, player, attackDir,
                Sloth.Math.Fixed.FromFloat(combat.Range), out _, out _);
            if (enemy == null) return;
            CombatRules.TakeDamage(enemy, enemy.MaxHp + 1);
        }

        /// <summary>治疗波：给自己和半径内的队友回血，并留下一圈绿色扩散特效。</summary>
        private static void PlayerHeal(BattleWorld world, PlayerComponent caster, CombatProfile combat)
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
        private static void PlayerAoe(BattleWorld world, PlayerComponent caster, CombatProfile combat)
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

                CombatRules.TakeDamage(enemy, combat.Damage);
                if (combat.Knockback > 0f && combat.KnockbackTicks > 0 && dSq > 0)
                {
                    Fp dist = Sloth.Math.Fixed.Sqrt(dSq);
                    Fp ux = Sloth.Math.Fixed.Div(dx, dist);
                    Fp uy = Sloth.Math.Fixed.Div(dy, dist);
                    CombatRules.ApplyKnockback(enemy, ux, uy,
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
            GeometryRules.AttackBox(player, attackDir, range, out Fp left, out Fp top,
                      out Fp width, out Fp height, out unitX, out unitY);

            for (int i = 0; i < world.Enemies.Count; i++)
            {
                EnemyComponent enemy = world.Enemies[i];
                if (!enemy.Dead && GeometryRules.OverlapsBox(enemy, left, top, width, height)) return enemy;
            }
            return null;
        }
    }
}
