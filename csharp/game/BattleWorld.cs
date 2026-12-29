using System.Collections.Generic;
using ProjectProxy2D.Config;
using ProjectProxy2D.Net;
using ProjectProxy2D.Numerics;
using ProjectProxy2D.World;

using ProjectProxy2D.Game.Components;
using ProjectProxy2D.Game.Systems;
namespace ProjectProxy2D.Game
{
    internal enum BattleResult
    {
        None = 0,
        Victory = 1,
        Defeat = 2,
    }

    /// <summary>
    /// 一局战斗的状态容器与固定步调度器（取代模板 registry + 调度骨架）。
    /// 职责只有三件：持有全部实体与进度字段、承接命令落到世界、按固定顺序驱动各 System。
    /// 战斗规则在 CombatSystem/各 *System，快照读写在 SnapshotMapper，物理在 PhysicsSystem。
    /// 单机/联机都只调用 Step()，输入经 PlayerCommand 进入。
    /// </summary>
    internal sealed class BattleWorld
    {
        // ── 状态：实体与随机数 ──
        public readonly LevelMap Map;
        public readonly int Level;
        public readonly List<PlayerComponent> Players = new List<PlayerComponent>();
        public readonly List<EnemyComponent> Enemies = new List<EnemyComponent>();
        public readonly List<BulletComponent> Bullets = new List<BulletComponent>();
        /// <summary>治疗波表现事件出站队列：逻辑只发 Fp 数据，不保存特效状态。</summary>
        public readonly List<HealBurstEvent> OutgoingHealBursts = new List<HealBurstEvent>();
        public Lcg Rng;

        // ── 状态：进度与胜负（联机时随 loading 快照下发/重建）──
        public int RandomSeed;
        public int FrameId;
        public int NextEntityId = 1;
        public int EnemyQuotaRemaining;
        public int NextEnemySpawnIdx;
        public int Kills;
        public BattleResult Result = BattleResult.None;
        public bool Started { get; private set; }

        // ── 复用缓冲：避免 30Hz 内每帧分配临时 List ──
        internal readonly List<EnemyComponent> AliveEnemiesBuffer = new List<EnemyComponent>();

        public BattleWorld(int level, int seed)
        {
            Level = level;
            RandomSeed = seed;
            Map = LevelMap.Load(level);
            Rng = new Lcg((ulong)(uint)seed);
        }

        /// <summary>释放本局持有的随机数句柄。</summary>
        public void Dispose()
        {
            Rng?.Dispose();
            Rng = null;
        }

        // ============================================================
        // 实体增删查 + 命令落地
        // ============================================================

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

        // ============================================================
        // 生命周期（单机开局 / 客户端 loading 接管）
        // ============================================================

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

        // ============================================================
        // 固定步调度
        // ============================================================

        /// <summary>固定 30Hz 逻辑帧；顺序与模板一致，不可调换。</summary>
        public void Step()
        {
            FrameId++;

            // 1. 保留上一帧坐标供渲染插值
            for (int i = 0; i < Players.Count; i++) ActorSystem.BeginTick(Players[i]);
            for (int i = 0; i < Enemies.Count; i++) ActorSystem.BeginTick(Enemies[i]);
            for (int i = 0; i < Bullets.Count; i++) BulletSystem.BeginTick(Bullets[i]);

            // 2. 各实体推进（玩家技能结算经 CombatSystem 回调本世界）
            for (int i = 0; i < Players.Count; i++) PlayerSystem.Tick(Players[i], this);
            for (int i = 0; i < Enemies.Count; i++) EnemySystem.Tick(Enemies[i], this);
            for (int i = 0; i < Bullets.Count; i++) BulletSystem.Tick(Bullets[i], this);

            // 3. 模板 knockback_system：在伤害结算之后统一位移
            for (int i = 0; i < Enemies.Count; i++) ActorSystem.TickKnockback(Enemies[i], Map);

            // 4. 分离与清理
            PhysicsSystem.SeparateEnemies(this);
            PhysicsSystem.Cleanup(this);

            // 5. 开局后维持刷怪并判定胜负；未开局时只推进已有实体
            if (Started)
            {
                EnemySpawner.Maintain(this);
                EvaluateResult();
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
