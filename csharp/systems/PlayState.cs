using System.Collections.Generic;
using JoyGame.Components;
using JoyGame.Config;
using JoyGame.Net;
using JoyGame.Runtime;

namespace JoyGame.Systems
{
    /// <summary>游戏场景共享玩法运行态（照抄 components/game_runtime_component.h 的字段）。</summary>
    internal sealed class GameRuntime
    {
        public const float FixedTimestep = 1.0f / 20.0f;

        public float VisualTime;
        public int NumEntities;

        public int LocalDir;
        public int CurrentInputMask;
        public bool AttackTriggered;
        public int LastAimYawSent = -1;

        public bool Ready;
        public int ServerFrameId;

        /// <summary>网络命令帧缓冲（网络推入，场景弹出模拟）。</summary>
        public readonly Queue<byte[]> CommandQueue = new Queue<byte[]>();
    }

    /// <summary>全局帧同步状态（照抄 components/global_state_component.h 的相关字段）。</summary>
    internal sealed class GlobalState
    {
        public int NextEntityId = 1;
        public int NextFrameId = 1;          // 模板从 1 开始
        public int LogicFps;
        public float FixedTimestep = 1.0f / 20.0f;

        public int RandomSeed;
        public bool LevelCleared;
        public int EnemyQuotaRemaining;
        public int NextEnemySpawnIdx;
    }

    /// <summary>当前 tick 待处理的帧同步命令（照抄 components/net_component.h：定长数组 + 计数）。</summary>
    internal sealed class NetComponent
    {
        public int FrameId;
        public int NumJoins;
        public int NumLeaves;
        public int NumInputs;
        public readonly Protocol.PlayerJoin[] Joins = new Protocol.PlayerJoin[32];
        public readonly Protocol.PlayerLeave[] Leaves = new Protocol.PlayerLeave[32];
        public readonly Protocol.PlayerInput[] Inputs = new Protocol.PlayerInput[64];

        public void Clear()
        {
            NumJoins = 0;
            NumLeaves = 0;
            NumInputs = 0;
        }
    }

    /// <summary>
    /// 一局战斗的全部状态。对应模板 Context 里挂在 ECS ctx 上的几个上下文组件
    /// （GlobalState / GameRuntime / NetComponent）+ 实体视图，这里用一个对象聚合。
    /// </summary>
    internal sealed class PlayState
    {
        public GameHost App;
        public CharacterDef Character;
        public int CharacterId;
        public LevelDef Level;

        /// <summary>本地玩家（HUD / 冒烟断言）；Client 端在 join 到达前为 null。</summary>
        public Player Player;

        public readonly List<Player> Players = new List<Player>();
        public readonly List<Enemy> Enemies = new List<Enemy>();
        public readonly List<Bullet> Bullets = new List<Bullet>();

        public readonly GameRuntime Runtime = new GameRuntime();
        public readonly GlobalState Global = new GlobalState();
        public readonly NetComponent Net = new NetComponent();
        public readonly NetSession Session = new NetSession();

        public NetworkManager Network;

        public int LocalConv = 1;
        public int Kills;
        public int BulletsFired;
        public bool Finished;

        /// <summary>HUD 用的游戏时间：由逻辑帧号推导，不需要额外同步。</summary>
        public float Elapsed => Net.FrameId * GameConfig.FixedTimestep;

        /// <summary>模板 GlobalState.random：单状态 LCG，seed 由服务端下发。</summary>
        public Lcg Rng;
        /// <summary>本关地图（模板 g_map_info / level_enemy_defs）。</summary>
        public GameWorld World;
        public NetModeConfig ModeConfig => App.ModeConfig;

        public Player FindPlayer(int conv)
        {
            for (int i = 0; i < Players.Count; i++)
            {
                if (Players[i].Conv == conv) return Players[i];
            }
            return null;
        }
    }
}
