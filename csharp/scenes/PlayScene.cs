using System;
using JoyGame.Config;
using JoyGame.Game;
using JoyGame.Layers;
using JoyGame.Net;
using JoyGame.World;
using JoyGame.Input;
using Scene = Joy.Scene.Scene;

namespace JoyGame.Scenes
{
    /// <summary>
    /// 模板 scenes/game_scene.cpp 的 C# 骨架移植（阶段 A + 层结构 + 最小移动）：
    /// - 固定步长 20Hz 逻辑循环
    /// - 静态地图 + 相机跟随玩家
    /// - 玩家定点移动（键盘/摇杆共用输入位）+ 分轴墙体碰撞
    /// - 敌人计数 HUD + FPS/Frame
    /// - PauseMenuLayer / GameplayControlsLayer 按模板顺序挂载（仅本地玩家）
    /// 后续阶段 C/D 会在此挂完整实体玩法与帧同步网络。
    /// </summary>
    internal sealed class PlayScene : Scene
    {
        /// <summary>
        /// 模板 events.h：VICTORY_EVENT = 0x8。本项目把它泛化成通用结算事件，
        /// 保留旧常量名作为兼容别名；事件码不变。
        /// </summary>
        public const int GameResultEvent = 0x8;
        public const int GameResultTriggered = 1;
        public const int VictoryEvent = GameResultEvent;
        public const int VictoryTriggered = GameResultTriggered;

        private readonly NetModeConfig _cfg;
        private LevelMap _map;
        private MatchState _battle;
        private Player _player;
        // 本地双人 P2：仅 Single 模式启用；未连接第二只手柄时输入恒为空闲。
        private Player _secondPlayer;
        private int _localPlayers = 1;
        private float _accumulator;
        // 渲染插值系数：0 = 上一逻辑帧，1 = 当前逻辑帧（= 累加器余量 / 固定步长）。
        private float _renderAlpha = 1f;
        private int _logicTicks;
        // 模板 GlobalState.logic_fps：每秒统计真正跑过的逻辑步数，供调试 HUD 显示。
        private int _logicFps;
        private int _logicFpsSteps;
        private float _logicFpsTimer;

        // 联机：权威端每逻辑帧采集命令并广播，客户端按命令帧锁步模拟。
        private BattleNetwork _net;

        // 纯渲染：战场、玩家/敌人/箭、HUD、相机与 20Hz→渲染帧插值。
        private BattleRenderer _renderer;
        // 结算：观察胜负条件、延迟上报；只读运行时状态。
        private GameResultTracker _results;

        // 模板 GameScene::Update：房主/专用服每 200ms 驱动一次局域网广播（内部 1s 才真正发包）。
        private float _lanBeaconTimer;

        private int _aimYawLatch = Protocol.AimYawInvalid;
        private int _secondAimYawLatch = Protocol.AimYawInvalid;

        private GameplayInputState _inputState;
        private GameplayInputState _secondInput;
        private PauseMenuLayer _pauseLayer;
        private GameplayControlsLayer _gcl;

        public PlayScene(GameApp app) : base(app, "game")
        {
            _cfg = NetModeConfig.ForMode((int)App.Mode);
        }

        public override void Load()
        {
            Joy.Host.log("[play scene] start level=" + App.SelectedLevel +
                         " mode=" + App.Mode + " cfg=" + _cfg.LogTag);
            _battle = new MatchState(App.SelectedLevel, SeedForLevel(App.SelectedLevel));
            _map = _battle.Map;
            _accumulator = 0f;
            _logicTicks = 0;
            _logicFps = 0;
            _logicFpsSteps = 0;
            _logicFpsTimer = 0f;
            _renderAlpha = 1f;
            _renderer = new BattleRenderer(App);
            _renderer.Reset();
            _results = new GameResultTracker(App, _cfg);

            // 模板 OnStart/initAuthoritative 的顺序：
            // 权威端先铺初始敌人；本地玩家通过 join 命令在第一个逻辑帧创建；
            // 客户端不 spawn，等 loading 快照重建世界后再回 join。
            // 本地双人只在无传输的 Single 模式生效；联机仍保持一人一 Conv。
            _localPlayers = App.Mode == GameModeKind.Single
                ? Math.Max(1, Math.Min(2, App.LocalPlayers)) : 1;

            _net = new BattleNetwork(App, _battle, _cfg);
            _net.LocalPlayerCount = _localPlayers;
            if (_cfg.Authoritative)
            {
                _battle.Start();
                if (_cfg.LocalPlayer)
                {
                    if (_cfg.Transport == NetTransport.None)
                    {
                        _player = _battle.AddLocalPlayer(CharacterCatalog.Get(App.SelectedCharId));
                        _player.Slot = _net.LocalSlot;
                        if (_localPlayers >= 2)
                        {
                            SecondPlayerSpawn(_map, out long p2x, out long p2y);
                            _secondPlayer = _battle.AddLocalPlayer(CharacterCatalog.Get(SecondPlayerCharacterId(App)));
                            _secondPlayer.Slot = BattleNetwork.SecondSlot;
                            _secondPlayer.RestorePosition(p2x, p2y);
                            Joy.Host.log("[play scene] local co-op P2 char=" + SecondPlayerCharacterId(App) +
                                         " conv=" + BattleNetwork.SecondSlot);
                        }
                    }
                    else
                    {
                        _battle.Map.PlayerSpawn(out long joinX, out long joinY);
                        _net.InjectLocalJoin(joinX, joinY, App.SelectedCharId);
                    }
                }
            }
            _net.Start();

            // 模板 initControlsAndAudio：进关卡创建循环 BGM（离开时在 Destroy 停止）
            App.Audio.StartBgm();

            // 模板 GameScene::init：房主/专用服启动局域网广播，让大厅能发现本房间。
            // 模板在进入游戏场景时才广播，因此房间要等房主选完角色/关卡后才会出现在列表里。
            if (_cfg.Transport == NetTransport.Server)
            {
                string roomName = (App.SelectedNickname ?? "玩家") + "的房间";
                bool ok = LanDiscovery.Get().StartBeacon(
                    roomName, App.Settings.ServerPort, App.SelectedLevel, LanDiscovery.RoomMaxPlayers);
                _lanBeaconTimer = 0f;
                Joy.Host.log("[lobby] beacon " + (ok ? "start" : "FAILED") +
                             " name=" + roomName + " port=" + App.Settings.ServerPort +
                             " map=" + App.SelectedLevel);
            }

            // 纯渲染状态由 BattleRenderer 自己持有，这里只重置交互相关的锁存。
            _aimYawLatch = Protocol.AimYawInvalid;

            // 模板 init()：只有 cfg.localPlayer 才建暂停层与操作层。
            if (_cfg.LocalPlayer)
            {
                _inputState = new GameplayInputState();
                _pauseLayer = new PauseMenuLayer(App, _inputState);
                _gcl = new GameplayControlsLayer(App, _inputState, () => _pauseLayer.Open());
                if (_localPlayers >= 2) _secondInput = new GameplayInputState();
            }
            // 首帧直接对齐到当前逻辑帧，避免从上一帧位置滑入。
            _renderer.UpdateCamera(_map, _battle, _player, _renderAlpha, _secondPlayer);

            // 冒烟夹具：跳过战斗直接验证事件 → GameOverScene → 按钮路由。
            GameResultKind forced = ReadForcedResult();
            if (forced != GameResultKind.None)
            {
                if (forced == GameResultKind.Victory)
                    _battle.Kills = LevelMap.EnemyTotal(App.SelectedLevel);
                _results.PostImmediate(forced, _battle, 0);
            }
        }

        // ---------------- 输入 ----------------

        /// <summary>
        /// 模板 GameScene::HandleEvent 顺序：
        /// pause_layer->handle_event（模态优先）→ 场景键盘玩法 → 操作层。
        /// 本移植的操作层是鼠标/触摸快照驱动，走 HandleUiEvent 转发。
        /// </summary>
        public override void HandleEvent(InputFrame input)
        {
            PollSecondPlayer();
            // 模板 main.cpp 的 F1：全局切换调试 HUD，不受暂停菜单影响。
            if (input.GetKeyWasPressed(Scancodes.F1)) _renderer.ShowDebugHud = !_renderer.ShowDebugHud;
            if (_pauseLayer != null && _pauseLayer.HandleEvent(input)) return;
            HandleGameplayKeyboard(input);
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
        /// P2 只接第二只手柄；没有连接时快照为空闲，不会复用 P1 的键盘/手柄输入。
        /// </summary>
        private void PollSecondPlayer()
        {
            if (_secondInput == null) return;
            GamepadInputMapper.Apply(_secondInput, GamepadInput.Read(1));
        }

        private void HandleGameplayKeyboard(InputFrame input)
        {
            if (_inputState == null) return;
            if (_pauseLayer != null && _pauseLayer.IsOpen)
            {
                _inputState.SetKeyboard(0);
                _inputState.SetGamepadStick(0f, 0f, 0f);
                _inputState.SetGamepadAttack(false);
                if (_secondInput != null) _secondInput.ClearAll();
                return;
            }

            int mask = 0;
            if (input.GetKey(Scancodes.W) || input.GetKey(Scancodes.Up)) mask |= Protocol.InputUp;
            if (input.GetKey(Scancodes.S) || input.GetKey(Scancodes.Down)) mask |= Protocol.InputDown;
            if (input.GetKey(Scancodes.A) || input.GetKey(Scancodes.Left)) mask |= Protocol.InputLeft;
            if (input.GetKey(Scancodes.D) || input.GetKey(Scancodes.Right)) mask |= Protocol.InputRight;
            if (input.GetKey(Scancodes.Space)) mask |= Protocol.InputAttack;
            _inputState.SetKeyboard(mask);
        }

        // ---------------- 固定步长循环 ----------------

        public override void Update(float dt)
        {
            _renderer.AdvanceTime(dt);

            // 模板 GameScene::Update 的第一步：network_update()（收包/建房列表更新）。
            _net.NetworkUpdate(dt);

            // 模板 GameScene::Update：暂停时也继续广播，房间不会从大厅里消失。
            UpdateLanBeacon(dt);

            // 模板：仅单机暂停时跳过固定步模拟；联机暂停会让双端帧号发散。
            bool simPaused = _pauseLayer != null && _pauseLayer.ShouldPauseSim;
            if (simPaused) _accumulator = 0f;
            else _accumulator += dt;

            if (!simPaused)
                _renderer.UpdateAnimation(dt, _battle, _player,
                                          _inputState != null ? _inputState.Mask : 0);

            int guard = 0;
            while (_accumulator >= GameConfig.FixedTimestep && guard++ < 8)
            {
                _accumulator -= GameConfig.FixedTimestep;
                LogicTick();
            }

            // 模板 GlobalState.logic_fps：每秒刷新一次实测逻辑帧率（暂停时为 0）。
            _logicFpsTimer += dt;
            if (_logicFpsTimer >= 1f)
            {
                _logicFps = (int)(_logicFpsSteps / _logicFpsTimer + 0.5f);
                _logicFpsSteps = 0;
                _logicFpsTimer = 0f;
            }

            // 逻辑跑完后按累加器余量算插值系数，再让相机跟随插值后的玩家。
            // 暂停时余量被清零，强制取 1 冻结在当前逻辑帧，避免画面回退一帧。
            _renderAlpha = simPaused ? 1f
                : Clamp(_accumulator / GameConfig.FixedTimestep, 0f, 1f);
            _renderer.UpdateCamera(_map, _battle, _player, _renderAlpha, _secondPlayer);
        }

        /// <summary>
        /// 单个逻辑步（20Hz）。五步顺序是帧同步的硬约束，不可调换：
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
            int yaw = _inputState != null ? ResolveAimYaw() : Protocol.AimYawInvalid;
            int mask2 = _secondInput != null ? _secondInput.Mask : 0;
            int yaw2 = _secondInput != null
                ? ResolveAimYaw(_secondInput, ref _secondAimYawLatch) : Protocol.AimYawInvalid;

            // 模板 tick()：权威端采集并广播命令帧；客户端上报输入。
            _net.Tick(mask, yaw, mask2, yaw2);

            // 客户端只有收到命令帧才模拟；权威端每帧都模拟。
            bool simulated = _cfg.Authoritative;
            if (_net.ConsumeCommandFrame())
            {
                _net.ApplyFrame();
                simulated = true;
            }
            if (!simulated) return;

            _logicTicks++;
            _logicFpsSteps++;
            _battle.Step();
            _net.AfterStep();

            // 客户端/房主的本地玩家要在 join 帧消费后才拿得到引用。
            _player = _battle.FindPlayer(_net.LocalSlot);
            if (_localPlayers >= 2)
                _secondPlayer = _battle.FindPlayer(BattleNetwork.SecondSlot);

            // 模板 player_shoot_system：确实生成箭的那个逻辑帧才播弓弦声。
            if ((_player != null && _player.FiredThisTick) ||
                (_secondPlayer != null && _secondPlayer.FiredThisTick)) App.Audio.PlayBow();

            _results.Update(GameConfig.FixedTimestep, _battle, _player, _logicTicks, _secondPlayer);
        }

        /// <summary>
        /// 模板 network_manager collect_aim_yaw_q 的本地版：键盘/虚拟摇杆共用同一方向掩码，
        /// 按 dx/dy 合成向量求 8 向角并锁存最后方向。量化后的整数随命令进入逻辑。
        /// </summary>
        private int ResolveAimYaw()
        {
            return ResolveAimYaw(_inputState, ref _aimYawLatch);
        }

        private static int ResolveAimYaw(GameplayInputState state, ref int latch)
        {
            if (state == null) return Protocol.AimYawInvalid;
            int dirs = state.Mask & Protocol.InputDirMask;
            if (dirs != 0) latch = DirMaskToAimYaw(dirs);
            return latch;
        }

        /// <summary>8 向组合 → 量化角（0..254）；整数运算，结果与 aim_yaw_quantize 一致。</summary>
        private static int DirMaskToAimYaw(int dirs)
        {
            int dx = 0;
            int dy = 0;
            if ((dirs & Protocol.InputRight) != 0) dx += 1;
            if ((dirs & Protocol.InputLeft) != 0) dx -= 1;
            if ((dirs & Protocol.InputDown) != 0) dy += 1;
            if ((dirs & Protocol.InputUp) != 0) dy -= 1;

            int deg;
            if (dx > 0) deg = dy > 0 ? 45 : (dy < 0 ? 315 : 0);
            else if (dx < 0) deg = dy > 0 ? 135 : (dy < 0 ? 225 : 180);
            else deg = dy > 0 ? 90 : 270;

            return (deg * 255) / 360;
        }

        // 单机临时种子；P3 联机时改由服务端 loading 快照下发。
        private static int SeedForLevel(int level)
        {
            return unchecked((int)(0x9E3779B1u + (uint)level * 2654435761u));
        }

        /// <summary>
        /// P2 出生点：优先取出生格右/左/下/上等相邻空格，避免两人完全重叠；
        /// 四周都堵死时退回出生格并沿 x 轻推 0.1 格（仍在格内，不会卡进墙）。
        /// Player 坐标是左上角，碰撞盒 0.8 格，所以格内边距取 0.1。
        /// </summary>
        internal static void SecondPlayerSpawn(LevelMap map, out long x, out long y)
        {
            map.PlayerSpawn(out long sx, out long sy);
            int cell = map.PlayerCell;
            if (cell >= 0)
            {
                int cx = cell % map.Width;
                int cy = cell / map.Width;
                int[] dxs = { 1, -1, 0, 0, 1, 1, -1, -1 };
                int[] dys = { 0, 0, 1, -1, 1, -1, 1, -1 };
                for (int i = 0; i < dxs.Length; i++)
                {
                    int nx = cx + dxs[i];
                    int ny = cy + dys[i];
                    if (nx < 0 || ny < 0 || nx >= map.Width || ny >= map.Height) continue;
                    if (map.Collidable(nx, ny)) continue;
                    x = Joy.Jmath.Fp.FromFloat(nx + 0.1f);
                    y = Joy.Jmath.Fp.FromFloat(ny + 0.1f);
                    return;
                }
            }
            long half = Joy.Jmath.Fp.FromFloat(0.4f);
            x = Joy.Jmath.Fp.Add(Joy.Jmath.Fp.Sub(sx, half), Joy.Jmath.Fp.FromFloat(0.1f));
            y = Joy.Jmath.Fp.Sub(sy, half);
        }

        /// <summary>本地双人的 P2 角色：未显式选择时取 P1 的相邻角色，避免两人同模。</summary>
        internal static int SecondPlayerCharacterId(GameApp app)
        {
            int count = CharacterCatalog.All.Count;
            if (count <= 1 || app == null) return 0;
            int first = app.SelectedCharId;
            int second = app.SecondCharacterId;
            if (second < 0 || second >= count || second == first)
                second = (first + 1) % count;
            return second;
        }

        private static GameResultKind ReadForcedResult()
        {
            string value = Environment.GetEnvironmentVariable("PROXY2D_FORCE_GAME_RESULT");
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

        // ---------------- 渲染 ----------------

        public override void Render()
        {
            _renderer.Render(_map, _battle, _player, _renderAlpha, _logicTicks, _logicFps);
            // 暂停菜单打开时不再画右上角「||」，避免和模板一样在菜单后残留一个暂停按钮。
            if (_gcl != null) _gcl.Render(_pauseLayer == null || !_pauseLayer.IsOpen);
            if (_pauseLayer != null) _pauseLayer.Render();   // 暂停菜单在最上层
        }

        /// <summary>
        /// 模板 GameScene::Update 的广播节流：每 200ms 刷新一次人数并驱动 LanDiscovery，
        /// 真正发包仍由 LanDiscovery 内部的 1s 间隔控制。
        /// </summary>
        private void UpdateLanBeacon(float dt)
        {
            if (!LanDiscovery.Get().BeaconActive) return;
            _lanBeaconTimer -= dt;
            if (_lanBeaconTimer > 0f) return;
            _lanBeaconTimer = 0.2f;
            // 模板：服务端连接数 + 本地玩家。
            LanDiscovery.Get().SetBeaconPlayers(_net != null ? _net.VisiblePlayerCount : 1);
            LanDiscovery.Get().Update();
        }

        public override void Destroy()
        {
            // 模板：停止局域网广播（房主/专用服）。
            LanDiscovery.Get().StopBeacon();
            _lanBeaconTimer = 0f;
            // 模板 destroyPlayerAudio：停止 BGM 并释放游戏内音频设备。
            App.Audio.StopGame();
            // 模板顺序：pause → debug → gcl（本阶段无独立 DebugLayer）。
            if (_pauseLayer != null) { _pauseLayer.Destroy(); _pauseLayer = null; }
            if (_gcl != null) { _gcl.Destroy(); _gcl = null; }
            _inputState = null;
            _secondInput = null;
            _player = null;
            _secondPlayer = null;
            if (_renderer != null) { _renderer.Destroy(); _renderer = null; }
            _results = null;
            _net?.Dispose();
            _net = null;
            _battle?.Dispose();
            _battle = null;
            _map = null;
        }
    }
}
