using System.Collections.Generic;
using ProjectProxy2D.Config;
using ProjectProxy2D.World;

using ProjectProxy2D.Game.Systems;
namespace ProjectProxy2D.Game.Components
{
    /// <summary>
    /// 敌人的纯数据组件（碰撞盒尺寸沿用模板 spawn_enemy_system.h 的可见贴图 bbox）。
    /// 三段划分决定同步边界：配置段不传、Sim 段进快照/校验和、表现段不传。
    /// 行为在 EnemySystem，快照打包/还原在 BattleWorld / FrameSyncSession。
    /// </summary>
    internal sealed class EnemyComponent : ActorComponent
    {
        private const float HitW = 0.65625f;
        private const float HitH = 0.46875f;
        private const float HitOffY = -0.078125f;

        // ── 配置段：构造期只读，由 SpawnDef / GameConfig 决定，两端一致，不进快照 ──
        public readonly int SpawnIdx;      // 对应 LevelMap 的出生点下标，快照用 AiType 字段携带
        public readonly Fp SpawnCenterX;   // 出生点中心；碰撞盒左上角由它减去半宽/半高得到
        public readonly Fp SpawnCenterY;
        public readonly Fp PatrolRadius;   // 巡逻半径
        public readonly Fp DetectRadius;   // 发现玩家半径
        public readonly Fp AttackRadius;   // 进入近战半径
        /// <summary>半径平方在构造时算好：Tick 每帧都要比较距离，省掉两次乘法。</summary>
        public readonly Fp DetectRadiusSq;
        public readonly Fp AttackRadiusSq;
        public readonly Fp MoveStep;       // 每逻辑帧移动距离，格/帧

        // ── Sim 段：确定性状态，必须随快照恢复，否则客户端 loading 后会永久偏移 ──
        // 0=巡逻 1=追击 2=攻击
        public int AiState;
        public int AiTimer;                // 巡逻点切换计时
        public int AttackTimer;            // 近战攻击冷却剩余 tick
        public Fp TargetX;                 // 当前目标点（定点坐标）
        public Fp TargetY;
        public int TargetGx;               // 当前目标格坐标，供 A* 使用
        public int TargetGy;
        public readonly List<int> Path = new List<int>();  // A* 路径格索引
        public int PathIndex;              // 当前走到路径的第几个点
        public bool PathDirty;             // 需要重新寻路
        public int RepathCooldown;         // 重新寻路冷却，避免每帧重算

        public EnemyComponent(int id, LevelMap.SpawnDef def, int spawnIdx)
        {
            Fp half = ActorSystem.Half;
            Id = id;
            SpawnIdx = spawnIdx;
            Width = Sloth.Math.Fixed.FromFloat(HitW);
            Height = Sloth.Math.Fixed.FromFloat(HitH);
            SpawnCenterX = def.X;
            SpawnCenterY = def.Y;

            X = Sloth.Math.Fixed.Sub(def.X, Sloth.Math.Fixed.Mul(Width, half));
            Y = Sloth.Math.Fixed.Sub(Sloth.Math.Fixed.Add(def.Y, Sloth.Math.Fixed.FromFloat(HitOffY)),
                                    Sloth.Math.Fixed.Mul(Height, half));
            PrevX = X;
            PrevY = Y;

            MaxHp = GameConfig.EnemyMaxHp;
            Hp = MaxHp;
            PatrolRadius = def.PatrolRadius;
            DetectRadius = def.DetectRadius;
            AttackRadius = def.AttackRadius;
            DetectRadiusSq = Sloth.Math.Fixed.Mul(def.DetectRadius, def.DetectRadius);
            AttackRadiusSq = Sloth.Math.Fixed.Mul(def.AttackRadius, def.AttackRadius);
            TargetX = def.X;
            TargetY = def.Y;
            AiTimer = GameConfig.AiPatrolTimer;
            MoveStep = Sloth.Math.Fixed.Mul(Sloth.Math.Fixed.FromFloat(GameConfig.PfStep),
                                           Sloth.Math.Fixed.FromFloat(GameConfig.FixedTimestep));
        }
    }
}
