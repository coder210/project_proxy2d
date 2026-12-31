using System;
using System.Collections.Generic;
using ProjectProxy2D.Config;
using ProjectProxy2D.Net;
using ProjectProxy2D.Numerics;
using ProjectProxy2D.World;
using ProjectProxy2D.Game.Components;
using ProjectProxy2D.Game.Rules;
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
    /// 逻辑帧阶段（对应模板 context.h 的 Phase）：
    /// OnStart=开局一次性、PreUpdate=帧首、OnUpdate=固定步玩法推进、PostUpdate=帧尾维护与判定。
    /// </summary>
    internal enum Phase
    {
        OnStart,
        PreUpdate,
        OnUpdate,
        PostUpdate,
    }

    /// <summary>
    /// 一条系统注册项：名字 + 所属阶段 + 统一入口（对应模板 SystemEntry）。
    /// 所有系统统一签名为 void(BattleWorld)，顺序即语义，集中写在 BattleWorld.RegisterSystems。
    /// </summary>
    internal readonly struct SystemEntry
    {
        public readonly string Name;
        public readonly Phase Phase;
        public readonly Action<BattleWorld> Fn;

        public SystemEntry(Phase phase, string name, Action<BattleWorld> fn)
        {
            Phase = phase;
            Name = name;
            Fn = fn;
        }
    }

    /// <summary>
    /// 一局战斗的状态容器与固定步调度器（取代模板 registry + 调度骨架）。
    /// 分层约定：
    /// - Components/ 纯数据（字段 + 只读派生属性，不引用任何 System/Rules）
    /// - Rules/      纯无状态规则函数（只读写入参组件/地图，不扫描实体列表）
    /// - Systems/    业务编排（每帧按注册顺序执行，系统之间互不调用，只调用 Rules）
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

        // ── 系统调度清单：与实体列表并列，随本局构造时装配一次，此后不变 ──
        internal readonly List<SystemEntry> Systems = new List<SystemEntry>();

        private void Add(Phase phase, string name, Action<BattleWorld> fn)
        {
            Systems.Add(new SystemEntry(phase, name, fn));
        }

        private void RunPhase(Phase phase)
        {
            for (int i = 0; i < Systems.Count; i++)
            {
                SystemEntry sys = Systems[i];
                if (sys.Phase == phase) sys.Fn(this);
            }
        }

        public BattleWorld(int level, int seed)
        {
            Level = level;
            RandomSeed = seed;
            Map = LevelMap.Load(level);
            Rng = new Lcg((ulong)(uint)seed);
            RegisterSystems();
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
            PlayerRules.RestorePosition(player, x, y);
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

                PlayerRules.SetCommand(player, new PlayerCommand(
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
                    PlayerRules.SetCommand(Players[i], command);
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
            RunPhase(Phase.OnStart);
        }

        // ============================================================
        // 系统装配清单（对应模板 GameScene::Load 的 add_system 列表）
        // 所有系统统一签名 void(BattleWorld)，按注册顺序执行；顺序即语义，不可调换。
        // ============================================================

        private void RegisterSystems()
        {
            // OnStart：开局一次性铺初始敌人。
            Add(Phase.OnStart, "spawn_initial", EnemySpawnSystem.SpawnInitial);

            // PreUpdate：保留上一帧坐标供渲染插值（模拟前）。
            Add(Phase.PreUpdate, "begin_tick", BeginTickSystem.BeginTickAll);

            // OnUpdate：固定步玩法推进；系统之间互不调用，只经 Rules 读写数据。
            Add(Phase.OnUpdate, "player_system", PlayerSystem.TickAll);
            // 消费玩家本帧攻击请求（PlayerSystem 只写 PendingAttack）。
            Add(Phase.OnUpdate, "combat_system", CombatSystem.TickAll);
            // 临时禁用敌人 AI/寻路（巡逻 RNG、A*、追击与近战攻击）：联机下敌人很快不同步。
            // 敌人仍由 spawn_initial / enemy_maintain 生成并静止在出生点，玩家照常可击杀。
            // 恢复时取消下一行注释即可（清单顺序即语义，位置不要移动）。
            // Add(Phase.OnUpdate, "enemy_system", EnemySystem.TickAll);
            Add(Phase.OnUpdate, "bullet_system", BulletSystem.TickAll);
            // 模板 knockback_system：在伤害结算之后统一位移。
            Add(Phase.OnUpdate, "knockback_system", KnockbackSystem.TickAll);
            // 敌人两两分离；必须在 knockback 之后、collision 之前，
            // 万一被推入墙格，随后的 collision_system 会按最小渗透方向推出。
            Add(Phase.OnUpdate, "separation_system", SeparationSystem.SeparateEnemies);
            Add(Phase.OnUpdate, "collision_system", CollisionSystem.ResolveWallCollisions);
            Add(Phase.OnUpdate, "cleanup_system", CleanupSystem.Cleanup);

            // PostUpdate：开局后维持刷怪并判定胜负；未开局时只推进已有实体。
            Add(Phase.PostUpdate, "enemy_maintain", EnemySpawnSystem.Maintain);
            Add(Phase.PostUpdate, "evaluate_result", EvaluateResult);
        }

        // ============================================================
        // 固定步调度：只驱动阶段，具体顺序见上方清单
        // ============================================================

        /// <summary>固定 30Hz 逻辑帧；阶段顺序与模板一致，系统顺序见 RegisterSystems。</summary>
        public void Step()
        {
            FrameId++;
            RunPhase(Phase.PreUpdate);
            RunPhase(Phase.OnUpdate);
            if (Started) RunPhase(Phase.PostUpdate);
        }

        private static void EvaluateResult(BattleWorld world)
        {
            if (world.Result != BattleResult.None) return;

            // 模板胜利条件：击杀配额刷完 + 场上清空。
            if (world.EnemyQuotaRemaining == 0 && world.Enemies.Count == 0)
                world.Result = BattleResult.Victory;
        }
    }
}
