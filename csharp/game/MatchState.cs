using System.Collections.Generic;
using ProjectProxy2D.Config;
using ProjectProxy2D.Net;
using ProjectProxy2D.World;
using ProjectProxy2D.Numerics;

namespace ProjectProxy2D.Game
{
    internal enum BattleResult
    {
        None = 0,
        Victory = 1,
        Defeat = 2,
    }

    /// <summary>
    /// 一局战斗的聚合根，取代模板 registry + 多个 System 的调度。
    /// 单机/联机都只调用 Step()，输入经 PlayerCommand 进入。
    /// </summary>
    internal sealed class MatchState
    {
        private static readonly Fp Two = Sloth.Math.Fixed.FromInt(2);

        public readonly LevelMap Map;
        public readonly int Level;
        public readonly List<PlayerComponent> Players = new List<PlayerComponent>();
        public readonly List<EnemyComponent> Enemies = new List<EnemyComponent>();
        public readonly List<BulletComponent> Bullets = new List<BulletComponent>();
        /// <summary>治疗波表现事件出站队列：逻辑只发 Fp 数据，不保存特效状态。</summary>
        public readonly List<HealBurstEvent> OutgoingHealBursts = new List<HealBurstEvent>();
        public Lcg Rng;

        public int RandomSeed;
        public int FrameId;
        public int NextEntityId = 1;
        public int EnemyQuotaRemaining;
        public int NextEnemySpawnIdx;
        public int Kills;
        public BattleResult Result = BattleResult.None;
        public bool Started { get; private set; }

        // 30Hz 逻辑内的复用缓冲，避免每帧分配临时 List。
        private readonly List<EnemyComponent> _aliveEnemies = new List<EnemyComponent>();

        public MatchState(int level, int seed)
        {
            Level = level;
            RandomSeed = seed;
            Map = LevelMap.Load(level);
            Rng = new Lcg((ulong)(uint)seed);
        }

        /// <summary>释放本局持有的 joy 随机数句柄。</summary>
        public void Dispose()
        {
            Rng?.Dispose();
            Rng = null;
        }

        public PlayerComponent AddLocalPlayer(CharacterDef def, string nickname = null)
        {
            Map.PlayerSpawn(out Fp x, out Fp y);
            var player = new PlayerComponent(NextEntityId++, def, x, y)
            {
                Nickname = nickname ?? string.Empty,
            };
            Players.Add(player);
            return player;
        }

        /// <summary>模板 input_consume_join_system：按加入帧创建玩家并分配实体 id。</summary>
        public PlayerComponent AddPlayerFromJoin(int slot, int charId, Fp x, Fp y, string nickname = null)
        {
            Map.PlayerSpawn(out Fp spawnX, out Fp spawnY);
            var player = new PlayerComponent(NextEntityId++, CharacterCatalog.Get(charId), spawnX, spawnY)
            {
                Slot = slot,
                Nickname = nickname ?? string.Empty,
            };
            PlayerSystem.RestorePosition(player, x, y);
            Players.Add(player);
            return player;
        }

        public PlayerComponent FindPlayer(int slot)
        {
            for (int i = 0; i < Players.Count; i++)
            {
                if (Players[i].Slot == slot) return Players[i];
            }
            return null;
        }

        /// <summary>模板 input_consume_leave_system。</summary>
        public void RemovePlayer(int slot)
        {
            for (int i = Players.Count - 1; i >= 0; i--)
            {
                if (Players[i].Slot == slot) Players.RemoveAt(i);
            }
        }

        /// <summary>
        /// 模板 input_consume_input_system：只覆盖本帧收到输入的槽位，
        /// 其余玩家保留上一帧输入（模板输入组件是持久状态）。
        /// </summary>
        public void ApplyNetworkInputs(IReadOnlyList<Protocol.PlayerInput> inputs)
        {
            if (inputs == null) return;
            for (int i = 0; i < inputs.Count; i++)
            {
                Protocol.PlayerInput input = inputs[i];
                PlayerComponent player = FindPlayer(input.Conv);
                if (player == null) continue;

                PlayerSystem.SetCommand(player, new PlayerCommand(
                    player.Id,
                    (uint)(input.Dir & Protocol.InputDirMask),
                    input.YawQ,
                    input.Attack == 1,
                    input.Attack == 2));
            }
        }

        /// <summary>模板 snapshot_system：把玩家/敌人/子弹打包成实体快照。</summary>
        public List<Protocol.Entity> CaptureSnapshot(List<Protocol.Entity> reuse = null)
        {
            List<Protocol.Entity> list = reuse ??
                new List<Protocol.Entity>(Players.Count + Enemies.Count + Bullets.Count);
            list.Clear();

            for (int i = 0; i < Players.Count; i++)
            {
                PlayerComponent p = Players[i];
                list.Add(new Protocol.Entity
                {
                    Id = p.Id,
                    Type = Protocol.S2CTypePlayer,
                    PositionX = p.X,
                    PositionY = p.Y,
                    Width = p.Width,
                    Height = p.Height,
                    Hp = p.Hp,
                    PlayerConv = p.Slot,
                    PlayerCharId = p.CharId,
                    Nickname = p.Nickname,
                    InvulnTicks = p.InvulnTicks,
                    KnockbackTicks = p.KnockbackTicks,
                    KnockbackVx = p.KnockbackVx,
                    KnockbackVy = p.KnockbackVy,
                });
            }

            for (int i = 0; i < Enemies.Count; i++)
            {
                EnemyComponent e = Enemies[i];
                list.Add(new Protocol.Entity
                {
                    Id = e.Id,
                    Type = Protocol.S2CTypeEnemy,
                    PositionX = e.X,
                    PositionY = e.Y,
                    Width = e.Width,
                    Height = e.Height,
                    Hp = e.Hp,
                    AiType = e.SpawnIdx,
                    InvulnTicks = e.InvulnTicks,
                    KnockbackTicks = e.KnockbackTicks,
                    KnockbackVx = e.KnockbackVx,
                    KnockbackVy = e.KnockbackVy,
                    AiTimer = e.AiTimer,
                    AiState = e.AiState,
                    AiTargetX = e.TargetX,
                    AiTargetY = e.TargetY,
                    AiAttackTimer = e.AttackTimer,
                    TargetGx = e.TargetGx,
                    TargetGy = e.TargetGy,
                    PathIndex = e.PathIndex,
                    PathDirty = e.PathDirty ? 1 : 0,
                    RepathCooldown = e.RepathCooldown,
                    Path = e.Path.ToArray(),
                });
            }

            for (int i = 0; i < Bullets.Count; i++)
            {
                BulletComponent b = Bullets[i];
                list.Add(new Protocol.Entity
                {
                    Id = b.Id,
                    Type = Protocol.S2CTypeNormal,
                    PositionX = b.X,
                    PositionY = b.Y,
                    Width = b.Width,
                    Height = b.Height,
                });
            }

            return list;
        }

        /// <summary>客户端 loading：清空本地世界，随后按快照重建。</summary>
        public void ResetForLoading()
        {
            Players.Clear();
            Enemies.Clear();
            Bullets.Clear();
            OutgoingHealBursts.Clear();
            Kills = 0;
            FrameId = 0;
            Result = BattleResult.None;
            Started = false;
        }

        /// <summary>客户端按快照接管生成/结算：从这一帧起与服务端跑同一套 Maintain。</summary>
        public void BeginNetworkSession()
        {
            Started = true;
        }

        public void Start()
        {
            if (Started) return;
            Started = true;
            EnemySpawner.SpawnInitial(this);
        }

        /// <summary>按单位方向生成一枚投射物；速度/伤害/弹种取自本次施放的技能档案。</summary>
        public void SpawnBullet(PlayerComponent owner, Fp dirX, Fp dirY, CombatProfile combat)
        {
            Fp halfW = Sloth.Math.Fixed.FromFloat(GameConfig.BulletHitWid * 0.5f);
            Fp halfH = Sloth.Math.Fixed.FromFloat(GameConfig.BulletHitLen * 0.5f);
            Fp offset = Sloth.Math.Fixed.FromFloat(GameConfig.BulletSpawnOffset);

            Fp cx = Sloth.Math.Fixed.Add(owner.CenterX, Sloth.Math.Fixed.Mul(dirX, offset));
            Fp cy = Sloth.Math.Fixed.Add(owner.CenterY, Sloth.Math.Fixed.Mul(dirY, offset));
            Fp speed = Sloth.Math.Fixed.FromFloat(combat.BulletSpeed);

            Bullets.Add(new BulletComponent(NextEntityId++, owner.Id,
                Sloth.Math.Fixed.Sub(cx, halfW), Sloth.Math.Fixed.Sub(cy, halfH),
                Sloth.Math.Fixed.Mul(dirX, speed), Sloth.Math.Fixed.Mul(dirY, speed), combat));
        }

        /// <summary>玩家近战：朝指定方向取一个攻击盒，命中第一个敌人。</summary>
        public void PlayerMeleeAttack(PlayerComponent player, int attackDir, CombatProfile combat)
        {
            EnemyComponent enemy = FirstEnemyInBox(player, attackDir,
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
        public void PlayerBash(PlayerComponent player, int attackDir, CombatProfile combat)
        {
            AttackBox(player, attackDir, Sloth.Math.Fixed.FromFloat(combat.Range),
                      out Fp left, out Fp top, out Fp width, out Fp height,
                      out Fp unitX, out Fp unitY);

            for (int i = 0; i < Enemies.Count; i++)
            {
                EnemyComponent enemy = Enemies[i];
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
        public void PlayerExecute(PlayerComponent player, int attackDir, CombatProfile combat)
        {
            EnemyComponent enemy = FirstEnemyInBox(player, attackDir,
                Sloth.Math.Fixed.FromFloat(combat.Range), out _, out _);
            if (enemy == null) return;
            ActorSystem.TakeDamage(enemy, enemy.MaxHp + 1);
        }

        /// <summary>治疗波：给自己和半径内的队友回血，并留下一圈绿色扩散特效。</summary>
        public void PlayerHeal(PlayerComponent caster, CombatProfile combat)
        {
            Fp radius = Sloth.Math.Fixed.FromFloat(combat.HealRadius);
            Fp radiusSq = Sloth.Math.Fixed.Mul(radius, radius);

            for (int i = 0; i < Players.Count; i++)
            {
                PlayerComponent p = Players[i];
                if (p.Dead) continue;

                Fp dx = Sloth.Math.Fixed.Sub(p.CenterX, caster.CenterX);
                Fp dy = Sloth.Math.Fixed.Sub(p.CenterY, caster.CenterY);
                Fp dSq = Sloth.Math.Fixed.Add(Sloth.Math.Fixed.Mul(dx, dx), Sloth.Math.Fixed.Mul(dy, dy));
                if (dSq > radiusSq) continue;

                p.Hp = System.Math.Min(p.MaxHp, p.Hp + combat.HealAmount);
            }

            OutgoingHealBursts.Add(new HealBurstEvent(
                caster.CenterX, caster.CenterY, radius, HealBurstLifeTicks));
        }

        /// <summary>周身范围伤害：以施法者为中心，半径内所有敌人受伤并被向外击退，
        /// 同时留下一圈橙红扩散特效（与治疗波共用特效队列，靠 Kind 区分颜色）。</summary>
        public void PlayerAoe(PlayerComponent caster, CombatProfile combat)
        {
            Fp radius = Sloth.Math.Fixed.FromFloat(combat.AoeRadius);
            Fp radiusSq = Sloth.Math.Fixed.Mul(radius, radius);

            for (int i = 0; i < Enemies.Count; i++)
            {
                EnemyComponent enemy = Enemies[i];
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

            OutgoingHealBursts.Add(new HealBurstEvent(
                caster.CenterX, caster.CenterY, radius, HealBurstLifeTicks, true));
        }

        private const int HealBurstLifeTicks = 15;

        /// <summary>朝 attackDir 取一个攻击盒，返回第一个进入盒内的存活敌人。</summary>
        private EnemyComponent FirstEnemyInBox(PlayerComponent player, int attackDir, Fp range,
                                      out Fp unitX, out Fp unitY)
        {
            AttackBox(player, attackDir, range, out Fp left, out Fp top,
                      out Fp width, out Fp height, out unitX, out unitY);

            for (int i = 0; i < Enemies.Count; i++)
            {
                EnemyComponent enemy = Enemies[i];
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

        public void ApplyCommand(PlayerCommand command)
        {
            for (int i = 0; i < Players.Count; i++)
            {
                if (Players[i].Id == command.PlayerId)
                {
                    PlayerSystem.SetCommand(Players[i], command);
                    return;
                }
            }
        }

        /// <summary>固定 30Hz 逻辑帧；顺序与模板一致。</summary>
        public void Step()
        {
            FrameId++;

            for (int i = 0; i < Players.Count; i++) ActorSystem.BeginTick(Players[i]);
            for (int i = 0; i < Enemies.Count; i++) ActorSystem.BeginTick(Enemies[i]);
            for (int i = 0; i < Bullets.Count; i++) BulletSystem.BeginTick(Bullets[i]);

            for (int i = 0; i < Players.Count; i++) PlayerSystem.Tick(Players[i], this);
            for (int i = 0; i < Enemies.Count; i++) EnemySystem.Tick(Enemies[i], this);
            for (int i = 0; i < Bullets.Count; i++) BulletSystem.Tick(Bullets[i], this);

            // 模板 knockback_system：在伤害结算之后统一位移。
            for (int i = 0; i < Enemies.Count; i++) ActorSystem.TickKnockback(Enemies[i], Map);

            SeparateEnemies();

            Cleanup();

            // 开局后维持刷怪并判定胜负；未开局时只推进已有实体，不刷怪也不结算。
            if (Started)
            {
                EnemySpawner.Maintain(this);
                EvaluateResult();
            }
        }

        /// <summary>模板 separation_system：两两 AABB，沿渗透更浅的轴对半推开。</summary>
        private void SeparateEnemies()
        {
            _aliveEnemies.Clear();
            for (int i = 0; i < Enemies.Count; i++)
            {
                if (!Enemies[i].Dead) _aliveEnemies.Add(Enemies[i]);
            }

            for (int i = 0; i < _aliveEnemies.Count; i++)
            {
                EnemyComponent a = _aliveEnemies[i];
                Fp ax0 = a.X, ay0 = a.Y;
                Fp ax1 = Sloth.Math.Fixed.Add(a.X, a.Width);
                Fp ay1 = Sloth.Math.Fixed.Add(a.Y, a.Height);

                for (int j = i + 1; j < _aliveEnemies.Count; j++)
                {
                    EnemyComponent b = _aliveEnemies[j];

                    Fp ox = Sloth.Math.Fixed.Sub(Sloth.Math.Fixed.Min(ax1, Sloth.Math.Fixed.Add(b.X, b.Width)), Sloth.Math.Fixed.Max(ax0, b.X));
                    if (ox <= 0) continue;
                    Fp oy = Sloth.Math.Fixed.Sub(Sloth.Math.Fixed.Min(ay1, Sloth.Math.Fixed.Add(b.Y, b.Height)), Sloth.Math.Fixed.Max(ay0, b.Y));
                    if (oy <= 0) continue;

                    if (ox < oy)
                    {
                        Fp half = Sloth.Math.Fixed.Div(ox, Two);
                        Fp acx = Sloth.Math.Fixed.Add(ax0, Sloth.Math.Fixed.Div(a.Width, Two));
                        Fp bcx = Sloth.Math.Fixed.Add(b.X, Sloth.Math.Fixed.Div(b.Width, Two));
                        if (bcx >= acx)
                        {
                            a.X = Sloth.Math.Fixed.Sub(a.X, half);
                            b.X = Sloth.Math.Fixed.Add(b.X, half);
                        }
                        else
                        {
                            a.X = Sloth.Math.Fixed.Add(a.X, half);
                            b.X = Sloth.Math.Fixed.Sub(b.X, half);
                        }
                        ax0 = a.X;
                        ax1 = Sloth.Math.Fixed.Add(a.X, a.Width);
                    }
                    else
                    {
                        Fp half = Sloth.Math.Fixed.Div(oy, Two);
                        Fp acy = Sloth.Math.Fixed.Add(ay0, Sloth.Math.Fixed.Div(a.Height, Two));
                        Fp bcy = Sloth.Math.Fixed.Add(b.Y, Sloth.Math.Fixed.Div(b.Height, Two));
                        if (bcy >= acy)
                        {
                            a.Y = Sloth.Math.Fixed.Sub(a.Y, half);
                            b.Y = Sloth.Math.Fixed.Add(b.Y, half);
                        }
                        else
                        {
                            a.Y = Sloth.Math.Fixed.Add(a.Y, half);
                            b.Y = Sloth.Math.Fixed.Sub(b.Y, half);
                        }
                        ay0 = a.Y;
                        ay1 = Sloth.Math.Fixed.Add(a.Y, a.Height);
                    }
                }
            }
        }

        private void Cleanup()
        {
            for (int i = Enemies.Count - 1; i >= 0; i--)
            {
                if (Enemies[i].Dead)
                {
                    Enemies.RemoveAt(i);
                    Kills++;
                }
            }

            for (int i = Bullets.Count - 1; i >= 0; i--)
            {
                if (Bullets[i].Removed) Bullets.RemoveAt(i);
            }

        }

        private void EvaluateResult()
        {
            if (Result != BattleResult.None) return;

            // 模板胜利条件：击杀配额刷完 + 场上清空。
            if (EnemyQuotaRemaining == 0 && Enemies.Count == 0)
                Result = BattleResult.Victory;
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
