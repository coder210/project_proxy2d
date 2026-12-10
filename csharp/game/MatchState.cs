using System.Collections.Generic;
using JoyGame.Config;
using JoyGame.Net;
using JoyGame.World;
using JoyGame.Numerics;

namespace JoyGame.Game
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
        public readonly LevelMap Map;
        public readonly int Level;
        public readonly List<Player> Players = new List<Player>();
        public readonly List<Enemy> Enemies = new List<Enemy>();
        public readonly List<Bullet> Bullets = new List<Bullet>();
        public Lcg Rng;

        public int RandomSeed;
        public int FrameId;
        public int NextEntityId = 1;
        public int EnemyQuotaRemaining;
        public int NextEnemySpawnIdx;
        public int Kills;
        public BattleResult Result = BattleResult.None;
        public bool Started { get; private set; }

        // 20Hz 逻辑内的复用缓冲，避免每帧分配临时 List。
        private readonly List<Enemy> _aliveEnemies = new List<Enemy>();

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

        public Player AddLocalPlayer(CharacterDef def)
        {
            Map.PlayerSpawn(out long x, out long y);
            var player = new Player(NextEntityId++, def, x, y);
            Players.Add(player);
            return player;
        }

        /// <summary>模板 input_consume_join_system：按加入帧创建玩家并分配实体 id。</summary>
        public Player AddPlayerFromJoin(int slot, int charId, long x, long y)
        {
            Map.PlayerSpawn(out long spawnX, out long spawnY);
            var player = new Player(NextEntityId++, CharacterCatalog.Get(charId), spawnX, spawnY)
            {
                Slot = slot,
            };
            player.RestorePosition(x, y);
            Players.Add(player);
            return player;
        }

        public Player FindPlayer(int slot)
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
                Player player = FindPlayer(input.Conv);
                if (player == null) continue;

                player.SetCommand(new PlayerCommand(
                    player.Id,
                    (uint)(input.Dir & Protocol.InputDirMask),
                    input.YawQ,
                    input.Attack != 0));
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
                Player p = Players[i];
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
                });
            }

            for (int i = 0; i < Enemies.Count; i++)
            {
                Enemy e = Enemies[i];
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
                Bullet b = Bullets[i];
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

        /// <summary>按单位方向生成一支箭；速度按秒存，Tick 内乘固定步长。</summary>
        public void SpawnBullet(Player owner, long dirX, long dirY)
        {
            long halfW = Joy.JMath.Fp.FromFloat(GameConfig.BulletHitWid * 0.5f);
            long halfH = Joy.JMath.Fp.FromFloat(GameConfig.BulletHitLen * 0.5f);
            long offset = Joy.JMath.Fp.FromFloat(GameConfig.BulletSpawnOffset);

            long cx = Joy.JMath.Fp.Add(owner.CenterX, Joy.JMath.Fp.Mul(dirX, offset));
            long cy = Joy.JMath.Fp.Add(owner.CenterY, Joy.JMath.Fp.Mul(dirY, offset));
            long speed = Joy.JMath.Fp.FromFloat(GameConfig.BulletSpeed);

            Bullets.Add(new Bullet(NextEntityId++, owner.Id,
                Joy.JMath.Fp.Sub(cx, halfW), Joy.JMath.Fp.Sub(cy, halfH),
                Joy.JMath.Fp.Mul(dirX, speed), Joy.JMath.Fp.Mul(dirY, speed)));
        }

        /// <summary>玩家近战：朝指定方向取一个攻击盒，命中第一个敌人。</summary>
        public void PlayerMeleeAttack(Player player, int attackDir)
        {
            long range = Joy.JMath.Fp.FromFloat(GameConfig.PlayerMeleeRange);
            long left = player.X;
            long top = player.Y;
            long width = player.Width;
            long height = player.Height;

            long unitX = 0;
            long unitY = 0;
            switch (attackDir)
            {
                case 0: // 下
                    top = Joy.JMath.Fp.Add(player.Y, player.Height);
                    height = range;
                    unitY = Joy.JMath.Fp.One();
                    break;
                case 1: // 左
                    left = Joy.JMath.Fp.Sub(player.X, range);
                    width = range;
                    unitX = Joy.JMath.Fp.Sub(0, Joy.JMath.Fp.One());
                    break;
                case 2: // 右
                    left = Joy.JMath.Fp.Add(player.X, player.Width);
                    width = range;
                    unitX = Joy.JMath.Fp.One();
                    break;
                default: // 上
                    top = Joy.JMath.Fp.Sub(player.Y, range);
                    height = range;
                    unitY = Joy.JMath.Fp.Sub(0, Joy.JMath.Fp.One());
                    break;
            }

            for (int i = 0; i < Enemies.Count; i++)
            {
                Enemy enemy = Enemies[i];
                if (enemy.Dead) continue;

                bool hit = left < Joy.JMath.Fp.Add(enemy.X, enemy.Width) &&
                           Joy.JMath.Fp.Add(left, width) > enemy.X &&
                           top < Joy.JMath.Fp.Add(enemy.Y, enemy.Height) &&
                           Joy.JMath.Fp.Add(top, height) > enemy.Y;
                if (!hit) continue;

                enemy.TakeDamage(GameConfig.PlayerMeleeDamage);
                enemy.ApplyKnockback(unitX, unitY,
                    Joy.JMath.Fp.FromFloat(GameConfig.KnockbackSpeed), GameConfig.KnockbackTicks);
                break;
            }
        }

        public void ApplyCommand(PlayerCommand command)
        {
            for (int i = 0; i < Players.Count; i++)
            {
                if (Players[i].Id == command.PlayerId)
                {
                    Players[i].SetCommand(command);
                    return;
                }
            }
        }

        /// <summary>固定 20Hz 逻辑帧；顺序与模板一致。</summary>
        public void Step()
        {
            FrameId++;

            for (int i = 0; i < Players.Count; i++) Players[i].BeginTick();
            for (int i = 0; i < Enemies.Count; i++) Enemies[i].BeginTick();
            for (int i = 0; i < Bullets.Count; i++) Bullets[i].BeginTick();

            for (int i = 0; i < Players.Count; i++) Players[i].Tick(this);
            for (int i = 0; i < Enemies.Count; i++) Enemies[i].Tick(this);
            for (int i = 0; i < Bullets.Count; i++) Bullets[i].Tick(this);

            // 模板 knockback_system：在伤害结算之后统一位移。
            for (int i = 0; i < Enemies.Count; i++) Enemies[i].TickKnockback(Map);

            SeparateEnemies();
            Cleanup();

            // P1 只跑玩家；敌人生成/AI 在 P2 通过 Start() 打开。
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

            long two = Joy.JMath.Fp.FromInt(2);
            for (int i = 0; i < _aliveEnemies.Count; i++)
            {
                for (int j = i + 1; j < _aliveEnemies.Count; j++)
                {
                    Enemy a = _aliveEnemies[i];
                    Enemy b = _aliveEnemies[j];

                    long ox = Joy.JMath.Fp.Sub(
                        Joy.JMath.Fp.Min(Joy.JMath.Fp.Add(a.X, a.Width), Joy.JMath.Fp.Add(b.X, b.Width)),
                        Joy.JMath.Fp.Max(a.X, b.X));
                    long oy = Joy.JMath.Fp.Sub(
                        Joy.JMath.Fp.Min(Joy.JMath.Fp.Add(a.Y, a.Height), Joy.JMath.Fp.Add(b.Y, b.Height)),
                        Joy.JMath.Fp.Max(a.Y, b.Y));
                    if (ox <= 0 || oy <= 0) continue;

                    if (ox < oy)
                    {
                        long half = Joy.JMath.Fp.Div(ox, two);
                        long acx = Joy.JMath.Fp.Add(a.X, Joy.JMath.Fp.Div(a.Width, two));
                        long bcx = Joy.JMath.Fp.Add(b.X, Joy.JMath.Fp.Div(b.Width, two));
                        if (bcx >= acx)
                        {
                            a.X = Joy.JMath.Fp.Sub(a.X, half);
                            b.X = Joy.JMath.Fp.Add(b.X, half);
                        }
                        else
                        {
                            a.X = Joy.JMath.Fp.Add(a.X, half);
                            b.X = Joy.JMath.Fp.Sub(b.X, half);
                        }
                    }
                    else
                    {
                        long half = Joy.JMath.Fp.Div(oy, two);
                        long acy = Joy.JMath.Fp.Add(a.Y, Joy.JMath.Fp.Div(a.Height, two));
                        long bcy = Joy.JMath.Fp.Add(b.Y, Joy.JMath.Fp.Div(b.Height, two));
                        if (bcy >= acy)
                        {
                            a.Y = Joy.JMath.Fp.Sub(a.Y, half);
                            b.Y = Joy.JMath.Fp.Add(b.Y, half);
                        }
                        else
                        {
                            a.Y = Joy.JMath.Fp.Add(a.Y, half);
                            b.Y = Joy.JMath.Fp.Sub(b.Y, half);
                        }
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
}
