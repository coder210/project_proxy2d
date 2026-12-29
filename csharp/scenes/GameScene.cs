using ProjectProxy2D.Components;
using ProjectProxy2D.Config;
using ProjectProxy2D.Game;
using ProjectProxy2D.Game.Components;
using ProjectProxy2D.Game.Session;
using ProjectProxy2D.Input;
using ProjectProxy2D.Layers;
using ProjectProxy2D.Net;
using ProjectProxy2D.Render;
using ProjectProxy2D.Render.Passes;
using ProjectProxy2D.World;

namespace ProjectProxy2D.Scenes
{
    /// <summary>
    /// 游戏场景的调度层：把输入、网络、固定步长模拟、渲染和结算按固定顺序串起来。
    /// 具体战斗规则在 BattleWorld 与各 *System，网络收发在 FrameSyncSession，画面在 BattleRenderer，
    /// 结算观察在 GameResultTracker；本类只负责驱动它们，并处理模式差异分支。
    /// </summary>
    internal sealed class GameScene : Scene
    {
        /// <summary>
        /// 模板 events.h：VICTORY_EVENT = 0x8。本项目把它泛化成通用结算事件，
        /// 保留旧常量名作为兼容别名；事件码不变。
        /// </summary>
        public const int GameResultEvent = 0x8;
        public const int GameResultTriggered = 1;
        public const int VictoryEvent = GameResultEvent;
        public const int VictoryTriggered = GameResultTriggered;

        // 模式配置是唯一事实来源；分支直接读 _cfg，不再复制派生字段。
        private readonly NetModeConfig _cfg;
        private BattleWorld _battle;
        private PlayerComponent _player;
        private FrameSyncSession _net;

        // 固定步长时钟与渲染插值
        private float _accumulator;
        // 渲染插值系数：0 = 上一逻辑帧，1 = 当前逻辑帧（= 累加器余量 / 固定步长）。
        private float _renderAlpha = 1f;
        private int _logicTicks;
        private int _logicFps;
        private int _logicFpsSteps;
        private float _logicFpsTimer;

        // 协作者
        private BattleRenderer _renderer;
        private GameResultTracker _results;
        private LanBeaconHost _beacon;
        private GameplayInputState _inputState;
        private PauseLayer _pauseLayer;
        private TouchControls _gcl;
        private readonly AimQuantize _aim = new AimQuantize();
        private readonly RenderView _view = new RenderView();
        private readonly RenderEffectQueue _effects = new RenderEffectQueue();

        public GameScene(GameApp app) : base(app, "game")
        {
            _cfg = NetModeConfig.ForMode((int)App.Mode);
        }

        public override void Load()
        {
            Sloth.Host.log("[game scene] start level=" + App.SelectedLevel +
                         " mode=" + App.Mode + " cfg=" + _cfg.LogTag);
            _battle = new BattleWorld(App.SelectedLevel, SeedForLevel(App.SelectedLevel));
            _accumulator = 0f;
            _logicTicks = 0;
            _logicFps = 0;
            _logicFpsSteps = 0;
            _logicFpsTimer = 0f;
            _renderAlpha = 1f;
            _renderer = new BattleRenderer(App);
            _renderer.Reset();
            _results = new GameResultTracker(App, _cfg.LocalPlayer, _cfg.EndOnLocalDeath);
            _beacon = new LanBeaconHost();

            // 权威端先铺初始敌人；单机直接建本地玩家，房主/专用服通过 join 命令
            // 在第一个逻辑帧创建；客户端不 spawn，等 loading 快照重建世界后再回 join。
            BeginMatch();
            _net.Start();

            // 进关卡创建循环 BGM（离开时在 Destroy 停止）
            App.Audio.StartBgm();
            // 房主/专用服启动局域网广播，让大厅能发现本房间。
            _beacon.Start(_cfg, App.SelectedNickname, App.Settings.ServerPort, App.SelectedLevel);

            // 只有本地玩家才建输入、暂停与触屏操作层。
            CreateLocalUi();
            _aim.Reset();
            // 首帧直接对齐到当前逻辑帧，避免从上一帧位置滑入。
            _effects.Clear();
            SyncRenderView(0f, true);

            // 冒烟夹具：跳过战斗直接验证事件 → GameOverScene → 按钮路由。
            GameResultKind forced = ReadForcedResult();
            if (forced != GameResultKind.None)
            {
                if (forced == GameResultKind.Victory)
                    _battle.Kills = LevelMap.EnemyTotal(App.SelectedLevel);
                _results.PostImmediate(forced, _battle, 0);
            }
        }

        /// <summary>
        /// 模式差异①：谁建世界、本地玩家怎么进入。
        /// 单机/房主/专用服是权威端，先铺初始敌人；客户端不 spawn，
        /// 等 loading 快照重建世界后再回 join。
        /// </summary>
        private void BeginMatch()
        {
            _net = new FrameSyncSession(App, _battle, _cfg);
            if (!_cfg.Authoritative) return;

            _battle.Start();
            if (!_cfg.LocalPlayer) return;

            if (_cfg.Transport == NetTransport.None)
            {
                _player = _battle.AddLocalPlayer(CharacterCatalog.Get(App.SelectedCharId),
                                                 App.SelectedNickname);
                _player.Slot = _net.LocalSlot;
            }
            else
            {
                _battle.Map.PlayerSpawn(out Fp joinX, out Fp joinY);
                _net.InjectLocalJoin(joinX, joinY, App.SelectedCharId, App.SelectedNickname);
            }
        }

        /// <summary>模式差异②：只有本地玩家才建输入、暂停与触屏操作层。</summary>
        private void CreateLocalUi()
        {
            if (!_cfg.LocalPlayer) return;

            _inputState = new GameplayInputState();
            // 联机暂停不能冻结模拟，否则双端帧号发散；只有单机停表。
            _pauseLayer = new PauseLayer(App, _inputState,
                                         _cfg.Transport == NetTransport.None, _renderer);
            _gcl = new TouchControls(App, _inputState, () => _pauseLayer.Open());
        }

        // ---------------- 输入 ----------------

        public override void HandleEvent(InputFrame input)
        {
            // F1：全局切换调试 HUD，不受暂停菜单影响。
            if (input.GetKeyWasPressed(Scancodes.F1)) _renderer.ShowDebugHud = !_renderer.ShowDebugHud;
            if (_pauseLayer != null && _pauseLayer.HandleEvent(input)) return;
            HandleGameplayBindings(input);
        }

        public override void HandleUiEvent(InputFrame input)
        {
            // 暂停层打开时吞掉全部 UI 输入；关闭时交给操作层。
            if (_pauseLayer != null && _pauseLayer.IsOpen)
            {
                _pauseLayer.HandleUiEvent(input);
                return;
            }
            if (_gcl != null) _gcl.HandleUiEvent(input);
        }

        /// <summary>
        /// 键盘/手柄统一走 App.Bindings 的动作解析；暂停时清空输入快照，
        /// 避免恢复后残留上一帧的方向/攻击。
        /// </summary>
        private void HandleGameplayBindings(InputFrame input)
        {
            if (_inputState == null) return;
            if (_pauseLayer != null && _pauseLayer.IsOpen)
            {
                _inputState.SetKeyboard(0);
                _inputState.SetGamepadStick(0f, 0f, 0f);
                _inputState.SetGamepadAttack(false);
                _inputState.SetGamepadSkill(false);
                return;
            }
            App.Bindings.Apply(_inputState, input);
        }

        // ---------------- 固定步长循环 ----------------

        public override void Update(float dt)
        {
            _renderer.AdvanceTime(dt);
            // 第一步：network_update()（收包/建房列表更新）。
            _net.NetworkUpdate(dt);
            // 暂停时也继续广播，房间不会从大厅里消失。
            _beacon.Update(dt, _net.VisiblePlayerCount);

            // 仅单机暂停时跳过固定步模拟；联机暂停会让双端帧号发散。
            bool simPaused = _pauseLayer != null && _pauseLayer.ShouldPauseSim;
            if (simPaused) _accumulator = 0f;
            else _accumulator += dt;

            int guard = 0;
            while (_accumulator >= GameConfig.FixedTimestep && guard++ < 8)
            {
                _accumulator -= GameConfig.FixedTimestep;
                LogicTick();
            }

            // 每秒刷新一次实测逻辑帧率（暂停时为 0）。
            _logicFpsTimer += dt;
            if (_logicFpsTimer >= 1f)
            {
                _logicFps = (int)(_logicFpsSteps / _logicFpsTimer + 0.5f);
                _logicFpsSteps = 0;
                _logicFpsTimer = 0f;
            }

            // 按累加器余量算插值系数，同步只读渲染视图。
            _renderAlpha = simPaused ? 1f
                : Clamp(_accumulator / GameConfig.FixedTimestep, 0f, 1f);
            SyncRenderView(dt, simPaused);
        }

        /// <summary>
        /// 单个逻辑步（30Hz）。五步顺序是帧同步的硬约束，不可调换：
        /// 1. Tick             权威端采集输入并打包/广播命令帧；客户端上报输入
        /// 2. ConsumeCommandFrame  取下一帧命令（权威端同步推进本地队列）
        /// 3. ApplyFrame       joins/leaves/inputs 落到世界
        /// 4. Step             确定性模拟
        /// 5. AfterStep        权威端存快照供后加入者回放（客户端空操作）
        /// 顺序错了通常不会报错，而是表现为双端位置/状态逐渐发散。
        /// </summary>
        private void LogicTick()
        {
            int mask = _inputState != null ? _inputState.Mask : 0;
            int yaw = _inputState != null ? _aim.Resolve(_inputState) : Protocol.AimYawInvalid;

            _net.Tick(mask, yaw);
            if (!AdvanceLogicFrame()) return;

            _logicTicks++;
            _logicFpsSteps++;
            _battle.Step();
            _net.AfterStep();

            // 客户端/房主的本地玩家要在 join 帧消费后才拿得到引用。
            _player = _battle.FindPlayer(_net.LocalSlot);

            // 确实生成箭的那个逻辑帧才播弓弦声；法杖魔弹静默发射。
            if (_player != null && _player.FiredKind == 0) App.Audio.PlayBow();

            _results.Update(GameConfig.FixedTimestep, _battle, _player, _logicTicks);
        }

        /// <summary>模式差异③：权威端每帧都模拟；客户端只有收到命令帧才模拟。</summary>
        private bool AdvanceLogicFrame()
        {
            bool simulated = _cfg.Authoritative;
            if (!_net.ConsumeCommandFrame()) return simulated;

            _net.ApplyFrame();
            return true;
        }

        /// <summary>
        /// 逻辑 → 渲染视图同步：推进特效、构建只读 RenderView、更新动画与相机。
        /// 特效生命周期属于渲染侧；单机暂停时冻结在 _renderAlpha=1 的当前逻辑帧。
        /// </summary>
        private void SyncRenderView(float dt, bool simPaused)
        {
            if (!simPaused) _effects.Advance(dt);
            if (_battle != null) _effects.Consume(_battle.OutgoingHealBursts);
            InterpolatePass.Build(_view, _battle, _player, _renderAlpha, _logicTicks, _logicFps,
                              App.SelectedLevel, _effects);
            if (!simPaused)
            {
                _renderer.UpdateAnimation(dt, _view,
                                          _inputState != null ? _inputState.Mask : 0);
            }
            _renderer.UpdateCamera(_view);
        }

        // ---------------- 工具 ----------------

        // 本地/权威端的关卡派生种子；联机客户端在 loading 快照里由服务端 seed 覆盖。
        private static int SeedForLevel(int level)
        {
            return unchecked((int)(0x9E3779B1u + (uint)level * 2654435761u));
        }

        private static GameResultKind ReadForcedResult()
        {
            string value = GameEnv.Get("PROXY2D_FORCE_GAME_RESULT");
            if (string.IsNullOrEmpty(value)) return GameResultKind.None;
            if (!int.TryParse(value, out int code)) return GameResultKind.None;
            switch (code)
            {
                case 1: return GameResultKind.Victory;
                case 2: return GameResultKind.Defeat;
                case 3: return GameResultKind.Timeout;
                case 4: return GameResultKind.Aborted;
                default: return GameResultKind.None;
            }
        }

        private static float Clamp(float v, float lo, float hi)
        {
            return v < lo ? lo : (v > hi ? hi : v);
        }

        // ---------------- 渲染与销毁 ----------------

        public override void Render()
        {
            if (_view != null) _renderer.Render(_view);
            // 暂停菜单打开时不再画右上角「||」，避免和模板一样在菜单后残留一个暂停按钮。
            if (_gcl != null) _gcl.Render(_pauseLayer == null || !_pauseLayer.IsOpen);
            if (_pauseLayer != null) _pauseLayer.Render();   // 暂停菜单在最上层
        }

        public override void Destroy()
        {
            _beacon?.Stop();
            _beacon = null;
            App.Audio.StopGame();
            // 顺序：pause → gcl → renderer → net → battle。
            if (_pauseLayer != null) { _pauseLayer.Destroy(); _pauseLayer = null; }
            if (_gcl != null) { _gcl.Destroy(); _gcl = null; }
            _inputState = null;
            _player = null;
            if (_renderer != null) { _renderer.Destroy(); _renderer = null; }
            _results = null;
            _net?.Dispose();
            _net = null;
            _battle?.Dispose();
            _battle = null;
        }
    }
}
