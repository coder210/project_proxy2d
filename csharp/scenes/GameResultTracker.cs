using ProjectProxy2D.Config;
using ProjectProxy2D.Game;
using ProjectProxy2D.Game.Components;
using ProjectProxy2D.World;

namespace ProjectProxy2D.Scenes
{
    /// <summary>
    /// 一局结算的观察与延迟上报（从 GameScene 拆出）：
    /// 清空敌人必判胜利；单机本地玩家死亡判负（由模式能力 EndOnLocalDeath 决定）。
    /// 只读 BattleWorld / 本地玩家状态，不写任何逻辑；Dedicated Server 不登记结算。
    /// </summary>
    internal sealed class GameResultTracker
    {
        private readonly GameApp _app;
        // 由场景按模式注入，避免结算层直接读模式配置。
        private readonly bool _hasLocalPlayer;
        private readonly bool _endOnLocalDeath;

        private GameResultKind _observed = GameResultKind.None;
        private float _delay;

        public bool Posted { get; private set; }

        public GameResultTracker(GameApp app, bool hasLocalPlayer, bool endOnLocalDeath)
        {
            _app = app;
            _hasLocalPlayer = hasLocalPlayer;
            _endOnLocalDeath = endOnLocalDeath;
        }

        public void Reset()
        {
            _observed = GameResultKind.None;
            _delay = 0f;
            Posted = false;
        }

        /// <summary>每个真正模拟过的逻辑帧调用一次。</summary>
        public void Update(float dt, BattleWorld battle, PlayerComponent localPlayer, int logicTicks)
        {
            if (Posted || !_hasLocalPlayer) return;

            GameResultKind observed = GameResultKind.None;
            if (_endOnLocalDeath && localPlayer != null && localPlayer.Dead)
                observed = GameResultKind.Defeat;
            else if (battle != null && battle.Result == BattleResult.Victory)
                observed = GameResultKind.Victory;

            if (observed != _observed)
            {
                _observed = observed;
                _delay = 0f;
            }
            if (observed == GameResultKind.None) return;

            float delay = observed == GameResultKind.Victory
                ? GameConfig.VictoryDelaySeconds
                : GameConfig.DefeatDelaySeconds;
            _delay += dt;
            if (_delay >= delay) Post(observed, battle, logicTicks);
        }

        /// <summary>冒烟夹具：跳过观察延迟直接上报。</summary>
        public void PostImmediate(GameResultKind kind, BattleWorld battle, int logicTicks)
        {
            Post(kind, battle, logicTicks);
        }

        private void Post(GameResultKind kind, BattleWorld battle, int logicTicks)
        {
            if (Posted) return;
            Posted = true;

            int total = LevelMap.EnemyTotal(_app.SelectedLevel);
            int kills = battle != null ? battle.Kills : 0;
            int remaining = total - kills;

            string reason;
            switch (kind)
            {
                case GameResultKind.Victory: reason = "第 " + _app.SelectedLevel + " 关的所有敌人已被肃清"; break;
                case GameResultKind.Defeat: reason = "玩家生命耗尽"; break;
                case GameResultKind.Timeout: reason = "已到达本关时限"; break;
                case GameResultKind.Aborted: reason = "本局已中断"; break;
                default: reason = ""; break;
            }

            _app.PostGameResult(new GameResult
            {
                Kind = kind,
                LevelId = _app.SelectedLevel,
                Mode = _app.Mode,
                Kills = kills,
                RemainingEnemies = remaining,
                EnemyTotal = total,
                ElapsedTicks = logicTicks,
                Reason = reason,
            });
            Sloth.Host.log("[play scene] game result kind=" + kind + " kills=" + kills +
                         "/" + total + " ticks=" + logicTicks);
        }
    }
}
