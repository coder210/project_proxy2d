using System;
using System.Collections.Generic;
using System.Text;
using Joy.Api;
using JoyGame.Config;
using JoyGame.Game;
using JoyGame.Layers;
using JoyGame.Net;
using JoyGame.Runtime;
using JoyGame.Systems;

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
        private GameWorld _world;
        private BattleWorld _battle;
        private Player _player;
        private float _accumulator;
        // 渲染插值系数：0 = 上一逻辑帧，1 = 当前逻辑帧（= 累加器余量 / 固定步长）。
        private float _renderAlpha = 1f;
        private int _logicTicks;
        private float _camX;
        private float _camY;

        // joy tilemap 瓦片层渲染器（懒建）：模板 draw_map_pass 一次性画完整张地图，
        // Background/Foreground 都在角色之下，实体永远盖住草、栅栏等点缀。
        private JtilemapRender _tileRender;
        private bool _tileRenderFailed;
        private float _elapsedSeconds;   // 传给渲染器，用于动画瓦片取帧

        // 语义：1 格 = 1 米。玩家可见本体与碰撞盒都取 0.8 格，
        // 避免以后只改视觉或只改碰撞导致两者错位。
        private const float PlayerSizeCells = 0.8f;

        // 玩家序列帧动画（模板 passes/draw_player_pass.h 的移植）：纯渲染，不进逻辑/快照。
        // 每个玩家（本地 + 远端）各一份，按实体 Id 缓存。
        private sealed class PlayerVisual
        {
            public PlayerAnimator Anim;
            public HeldWeaponRenderer Weapon;
            public bool PrevAttack;
        }

        private readonly Dictionary<int, PlayerVisual> _visuals =
            new Dictionary<int, PlayerVisual>();
        private int _faceDir = 1;
        private int _aimYawLatch = Protocol.AimYawInvalid;
        private bool _prevAttack;
        private const float EnemyDrawCells = 1.0f;

        // 联机：权威端每逻辑帧采集命令并广播，客户端按命令帧锁步模拟。
        private BattleNetwork _net;

        // 模板 ctx->show_debug_hud：默认关闭，F1 切换；关闭时只保留右上角剩余敌人纸片。
        private bool _showDebugHud;

        // 模板 GameScene::Update：房主/专用服每 200ms 驱动一次局域网广播（内部 1s 才真正发包）。
        private float _lanBeaconTimer;

        // 飞行中的箭贴图：tilesheet.png row9 col7（448,576,64x64），懒加载失败则退回线段画法。
        private Image _arrowImage;
        private bool _arrowImageTried;

        // 玩家贴图是 64x64，不透明本体只有 43x42（约占画布 0.67），四周是透明留白。
        // 目标：可见本体 = 一格宽度的 80%（0.8 * 16 = 12.8 px），
        // 所以绘制尺寸要按 "目标占比 / 本体占比" 反推，而不是直接用 0.8 格去画。
        // 这段只服务于"没有序列帧素材时"的占位画法（见 DrawMap）。
        private const float PlayerBodyRatio = 43.0f / 64.0f;
        private const float PlayerVisibleCells = PlayerSizeCells;
        private const float PlayerDrawCells = PlayerVisibleCells / PlayerBodyRatio;   // ≈ 1.19 格

        private GameplayInputState _inputState;
        private PauseMenuLayer _pauseLayer;
        private GameplayControlsLayer _gcl;

        // 结算状态：单机/Host/Client 都从同一份运行时数据推导；Dedicated Server 不切场景。
        private GameResultKind _observedResult = GameResultKind.None;
        private float _resultDelay;
        private bool _resultPosted;
        private GameResultKind _forcedResult = GameResultKind.None;

        private float Scale => App.Height / 320.0f;

        public PlayScene(GameHost app) : base(app, "game")
        {
            _cfg = NetModeConfig.ForMode((int)App.Mode);
        }

        public override void Load()
        {
            Joy.Host.log("[play scene] start level=" + App.SelectedLevel +
                         " mode=" + App.Mode + " cfg=" + _cfg.LogTag);
            _battle = new BattleWorld(App.SelectedLevel, SeedForLevel(App.SelectedLevel));
            _world = _battle.Map;
            _accumulator = 0f;
            _logicTicks = 0;
            _camX = 0f;
            _camY = 0f;

            // 模板 OnStart/initAuthoritative 的顺序：
            // 权威端先铺初始敌人；本地玩家通过 join 命令在第一个逻辑帧创建；
            // 客户端不 spawn，等 loading 快照重建世界后再回 join。
            _net = new BattleNetwork(App, _battle, _cfg);
            if (_cfg.Authoritative)
            {
                _battle.Start();
                if (_cfg.LocalPlayer)
                {
                    if (_cfg.Transport == NetTransport.None)
                    {
                        _player = _battle.AddLocalPlayer(CharacterCatalog.Get(App.SelectedCharId));
                        _player.Conv = _net.LocalConv;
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

            // 玩家动画：模板在渲染阶段按角色 id 建定义并缓存；这里按实体 Id 懒建，
            // 本地与远端玩家各一份。纯渲染状态，不参与逻辑与快照。
            _visuals.Clear();
            _arrowImage = null;
            _arrowImageTried = false;
            _faceDir = 1;
            _aimYawLatch = Protocol.AimYawInvalid;
            _prevAttack = false;
            _observedResult = GameResultKind.None;
            _resultDelay = 0f;
            _resultPosted = false;
            _forcedResult = ReadForcedResult();

            // 模板 init()：只有 cfg.localPlayer 才建暂停层与操作层。
            if (_cfg.LocalPlayer)
            {
                _inputState = new GameplayInputState();
                _pauseLayer = new PauseMenuLayer(App, _inputState);
                _gcl = new GameplayControlsLayer(App, _inputState, () => _pauseLayer.Open());
            }
            // 首帧直接对齐到当前逻辑帧，避免从上一帧位置滑入。
            _renderAlpha = 1f;
            UpdateCamera();

            // 冒烟夹具：跳过战斗直接验证事件 → GameOverScene → 按钮路由。
            if (_forcedResult != GameResultKind.None)
            {
                if (_forcedResult == GameResultKind.Victory)
                    _battle.Kills = GameWorld.EnemyTotal(App.SelectedLevel);
                PostResult(_forcedResult);
            }
        }

        // ---------------- 输入 ----------------

        /// <summary>
        /// 模板 GameScene::HandleEvent 顺序：
        /// pause_layer->handle_event（模态优先）→ 场景键盘玩法 → 操作层。
        /// 本移植的操作层是鼠标/触摸快照驱动，走 HandleUiEvent 转发。
        /// </summary>
        public override void HandleEvent(InputSnapshot input)
        {
            // 模板 main.cpp 的 F1：全局切换调试 HUD，不受暂停菜单影响。
            if (input.GetKeyWasPressed(Scancodes.F1)) _showDebugHud = !_showDebugHud;
            if (_pauseLayer != null && _pauseLayer.HandleEvent(input)) return;
            HandleGameplayKeyboard(input);
        }

        public override void HandleUiEvent(InputSnapshot input)
        {
            // 暂停层打开时吞掉全部 UI 输入；关闭时交给操作层。
            if (_pauseLayer != null && _pauseLayer.IsOpen)
            {
                _pauseLayer.HandleUiEvent(input);
                return;
            }
            if (_gcl != null) _gcl.HandleUiEvent(input);
        }

        private void HandleGameplayKeyboard(InputSnapshot input)
        {
            if (_inputState == null) return;
            if (_pauseLayer != null && _pauseLayer.IsOpen)
            {
                _inputState.SetKeyboard(0);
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
            _elapsedSeconds += dt;

            // 模板 GameScene::Update 的第一步：network_update()（收包/建房列表更新）。
            _net.NetworkUpdate();

            // 模板 GameScene::Update：暂停时也继续广播，房间不会从大厅里消失。
            UpdateLanBeacon(dt);

            // 模板：仅单机暂停时跳过固定步模拟；联机暂停会让双端帧号发散。
            bool simPaused = _pauseLayer != null && _pauseLayer.ShouldPauseSim;
            if (simPaused) _accumulator = 0f;
            else _accumulator += dt;

            if (!simPaused) UpdatePlayerAnimation(dt);

            int guard = 0;
            while (_accumulator >= GameConfig.FixedTimestep && guard++ < 8)
            {
                _accumulator -= GameConfig.FixedTimestep;
                LogicTick();
            }

            // 逻辑跑完后按累加器余量算插值系数，再让相机跟随插值后的玩家。
            // 暂停时余量被清零，强制取 1 冻结在当前逻辑帧，避免画面回退一帧。
            _renderAlpha = simPaused ? 1f
                : Clamp(_accumulator / GameConfig.FixedTimestep, 0f, 1f);
            UpdateCamera();
        }

        private void LogicTick()
        {
            int mask = _inputState != null ? _inputState.Mask : 0;
            int yaw = _inputState != null ? ResolveAimYaw() : Protocol.AimYawInvalid;

            // 模板 tick()：权威端采集并广播命令帧；客户端上报输入。
            _net.Tick(mask, yaw);

            // 客户端只有收到命令帧才模拟；权威端每帧都模拟。
            bool simulated = _cfg.Authoritative;
            if (_net.ConsumeCommandFrame())
            {
                _net.ApplyFrame();
                simulated = true;
            }
            if (!simulated) return;

            _logicTicks++;
            _battle.Step();
            _net.AfterStep();

            // 客户端/房主的本地玩家要在 join 帧消费后才拿得到引用。
            _player = _battle.FindPlayer(_net.LocalConv);

            // 模板 player_shoot_system：确实生成箭的那个逻辑帧才播弓弦声。
            if (_player != null && _player.FiredThisTick) App.Audio.PlayBow();

            UpdateResultDetection(GameConfig.FixedTimestep);
        }

        /// <summary>
        /// 模板 network_manager collect_aim_yaw_q 的本地版：键盘/虚拟摇杆共用同一方向掩码，
        /// 按 dx/dy 合成向量求 8 向角并锁存最后方向。量化后的整数随命令进入逻辑。
        /// </summary>
        private int ResolveAimYaw()
        {
            int dirs = _inputState.Mask & Protocol.InputDirMask;
            if (dirs != 0)
            {
                _aimYawLatch = DirMaskToAimYaw(dirs);
                return _aimYawLatch;
            }
            return _aimYawLatch;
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

        /// <summary>
        /// 模板 player_render_pass 里的动画推进：参数只取"是否在移动 / 朝向 / 攻击沿"，
        /// 用渲染帧 dt 推进（12 FPS 取帧），不写回任何逻辑状态。
        /// 攻击 trigger 取按键/触屏的按下沿（松开再按才算一次），避免按住时反复重置。
        /// </summary>
        private void UpdatePlayerAnimation(float dt)
        {
            if (_battle == null) return;

            int localMask = _inputState != null ? (_inputState.Mask & Protocol.InputDirMask) : 0;
            // 只按左右改变朝向；上下沿用上一次朝向，避免上下走时左右抖动（与模板一致）。
            if ((localMask & Protocol.InputRight) != 0) _faceDir = 2;
            else if ((localMask & Protocol.InputLeft) != 0) _faceDir = 1;

            bool localAttackHeld = _inputState != null &&
                                   (_inputState.Mask & Protocol.InputAttack) != 0;
            bool localAttackTrigger = localAttackHeld && !_prevAttack;
            _prevAttack = localAttackHeld;

            for (int i = 0; i < _battle.Players.Count; i++)
            {
                Player p = _battle.Players[i];
                PlayerVisual visual = EnsureVisual(p);
                if (visual?.Anim == null) continue;

                if (p == _player)
                {
                    visual.Anim.Update(dt, localMask != 0, _faceDir,
                                       localAttackTrigger, false, p.Dead);
                }
                else
                {
                    // 远端玩家：用命令帧写入的逻辑状态驱动动画。
                    bool attacking = p.AttackTimer > 0 && !p.Dead;
                    bool trigger = attacking && !visual.PrevAttack;
                    visual.PrevAttack = attacking;
                    visual.Anim.Update(dt, p.MoveBits != 0, p.FaceDir, trigger, false, p.Dead);
                }
            }
        }

        private PlayerVisual EnsureVisual(Player p)
        {
            if (_visuals.TryGetValue(p.Id, out PlayerVisual visual)) return visual;

            CharacterDef def = CharacterCatalog.Get(p.CharId);
            visual = new PlayerVisual
            {
                Anim = new PlayerAnimator(App, def),
                Weapon = new HeldWeaponRenderer(App, def),
            };
            _visuals[p.Id] = visual;
            return visual;
        }

        /// <summary>供后续战斗系统扣血；非权威端在帧同步写入 HP 后调用同一路径。</summary>
        internal void ApplyLocalPlayerDamage(int amount)
        {
            if (amount <= 0 || _resultPosted || _player == null) return;
            _player.TakeDamage(amount);
        }

        // 单机临时种子；P3 联机时改由服务端 loading 快照下发。
        private static int SeedForLevel(int level)
        {
            return unchecked((int)(0x9E3779B1u + (uint)level * 2654435761u));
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

        /// <summary>
        /// 用同一份逻辑状态判定结果：清空敌人必判胜利；单机本地玩家死亡判负。
        /// 是否"死亡即判负"由模式能力 EndOnLocalDeath 决定，场景不自行推导传输类型：
        /// 联机（Host/Client）共享一局，单个角色死亡只进入重生倒计时，不结束整局。
        /// Dedicated Server（cfg.localPlayer=false）不登记结算、不切场景，保持权威帧循环。
        /// </summary>
        private void UpdateResultDetection(float dt)
        {
            if (_resultPosted || !_cfg.LocalPlayer) return;

            GameResultKind observed = GameResultKind.None;
            if (_cfg.EndOnLocalDeath && _player != null && _player.Dead)
                observed = GameResultKind.Defeat;
            else if (_battle != null && _battle.Result == BattleResult.Victory)
                observed = GameResultKind.Victory;

            if (observed != _observedResult)
            {
                _observedResult = observed;
                _resultDelay = 0f;
            }
            if (observed == GameResultKind.None) return;

            float delay = observed == GameResultKind.Victory
                ? GameConfig.VictoryDelaySeconds
                : GameConfig.DefeatDelaySeconds;
            _resultDelay += dt;
            if (_resultDelay >= delay) PostResult(observed);
        }

        private void PostResult(GameResultKind kind)
        {
            if (_resultPosted) return;
            _resultPosted = true;

            int total = GameWorld.EnemyTotal(App.SelectedLevel);
            int kills = _battle != null ? _battle.Kills : 0;
            int remaining = total - kills;

            string reason;
            switch (kind)
            {
                case GameResultKind.Victory: reason = "第 " + App.SelectedLevel + " 关的所有敌人已被肃清"; break;
                case GameResultKind.Defeat: reason = "玩家生命耗尽"; break;
                case GameResultKind.Timeout: reason = "已到达本关时限"; break;
                case GameResultKind.Aborted: reason = "本局已中断"; break;
                default: reason = ""; break;
            }

            App.PostGameResult(new GameResult
            {
                Kind = kind,
                LevelId = App.SelectedLevel,
                Mode = App.Mode,
                Kills = kills,
                RemainingEnemies = remaining,
                EnemyTotal = total,
                ElapsedTicks = _logicTicks,
                Reason = reason,
            });
            Joy.Host.log("[play scene] game result kind=" + kind + " kills=" + kills +
                         "/" + total + " ticks=" + _logicTicks);
        }

        private void UpdateCamera()
        {
            if (_world == null) return;
            float cell = GameConfig.PixelsPerCell * Scale;
            float mapW = _world.Width * cell;
            float mapH = _world.Height * cell;

            // 客户端在 loading/join 完成前没有本地玩家，先把地图摆到中间。
            Actor focus = _player;
            if (focus == null && _battle != null && _battle.Players.Count > 0)
                focus = _battle.Players[0];
            if (focus == null)
            {
                _camX = mapW > App.Width ? (mapW - App.Width) * 0.5f : 0f;
                _camY = mapH > App.Height ? (mapH - App.Height) * 0.5f : 0f;
                return;
            }

            // 相机跟随“插值后”的玩家位置，避免整张地图以 20Hz 一起跳。
            float px = RenderCenterX(focus) * cell;
            float py = RenderCenterY(focus) * cell;

            _camX = mapW > App.Width ? Clamp(px - App.Width * 0.5f, 0f, mapW - App.Width)
                                     : (mapW - App.Width) * 0.5f;
            _camY = mapH > App.Height ? Clamp(py - App.Height * 0.5f, 0f, mapH - App.Height)
                                      : (mapH - App.Height) * 0.5f;
        }

        /// <summary>
        /// 逻辑 20Hz、渲染 60Hz：用 joy 的 JmathFtLerp 在上一逻辑帧与当前逻辑帧之间插值，
        /// 把离散步进补成连续移动。只影响绘制，逻辑/帧同步仍使用定点真值。
        /// 箭/子弹不参与（匀速弹道插值会产生滞后），仍按逻辑坐标直接绘制。
        /// </summary>
        private float RenderCenterX(Actor actor)
        {
            // 插值碰撞盒中心 = 插值左上角 + 半宽（宽高在逻辑帧间不变）
            float x = Bindings.JmathFtLerp(Fixed.ToFloat(actor.PrevX),
                                           Fixed.ToFloat(actor.X), _renderAlpha);
            return x + Fixed.ToFloat(actor.Width) * 0.5f;
        }

        private float RenderCenterY(Actor actor)
        {
            float y = Bindings.JmathFtLerp(Fixed.ToFloat(actor.PrevY),
                                           Fixed.ToFloat(actor.Y), _renderAlpha);
            return y + Fixed.ToFloat(actor.Height) * 0.5f;
        }

        private static float Clamp(float v, float lo, float hi)
        {
            return v < lo ? lo : (v > hi ? hi : v);
        }

        // ---------------- 渲染 ----------------

        public override void Render()
        {
            DrawMap();
            DrawHud();
            // 本阶段没有独立 DebugLayer；HUD 画在地图之后，对应模板 debug 层之前的部分。
            // 暂停菜单打开时不再画右上角「||」，避免和模板一样在菜单后残留一个暂停按钮。
            if (_gcl != null) _gcl.Render(_pauseLayer == null || !_pauseLayer.IsOpen);
            if (_pauseLayer != null) _pauseLayer.Render();   // 暂停菜单在最上层
        }

        private void DrawMap()
        {
            float s = Scale;
            float cell = GameConfig.PixelsPerCell * s;
            // 模板 draw_map_pass：画瓦片前先整屏铺纯白作为地面底色，
            // Background 层的空瓦片透明处透出的就是这层白色（不是 UI 的米白纸色）。
            Painter.Fill(App, 0f, 0f, App.Width, App.Height, 255, 255, 255, 255);

            if (_world == null) return;

            // 有图集时由 joy 的 tilemap 渲染器画瓦片层（动画瓦片按 _elapsedSeconds 取帧）；
            // 缺图时退回“碰撞格涂墨 + 网格线”的占位画法，避免渲染器退化成洋红占位块。
            // 模板 draw_map_pass 是整张地图一次画完，因此 Foreground 也必须在实体之前。
            bool tiles = DrawTileLayer("Background", cell);
            if (tiles)
            {
                DrawTileLayer("Foreground", cell);
            }
            else
            {
                DrawGridPlaceholder(cell);
            }

            // 玩家实体（本地 + 远端）都按各自插值后的位置绘制。
            if (_battle != null)
            {
                for (int i = 0; i < _battle.Players.Count; i++)
                {
                    Player player = _battle.Players[i];
                    PlayerVisual visual = EnsureVisual(player);
                    if (visual?.Anim == null) continue;

                    float playerPx = RenderCenterX(player) * cell - _camX;
                    float playerPy = RenderCenterY(player) * cell - _camY;
                    bool hasSprite = visual.Anim.Available;
                    float roleScale = hasSprite ? visual.Anim.RoleScale(cell) : cell / 64f;

                    // 模板绘制顺序：攻击必在身前；待机时近战垫在身后（肩后竖举），
                    // 远程(弓)持于身前画在身前，保证不同角色的武器始终可见。
                    bool attacking = player.AttackTimer > 0 && !player.Dead;
                    bool weaponFront = attacking || player.WeaponKind == 0;
                    if (hasSprite && visual.Weapon != null && !weaponFront)
                        visual.Weapon.Draw(player, playerPx, playerPy, roleScale, cell,
                                           visual.Anim.FlipH);

                    if (hasSprite)
                    {
                        // 模板 draw_player_pass：帧高 = 1 格，绕帧中心绘制，朝右时水平翻转
                        visual.Anim.Draw(playerPx, playerPy, cell);
                    }
                    else
                    {
                        // 序列帧素材缺失时才退回旧的静态色块/整图绘制
                        Painter.Sprite(App, App.Assets.PlayerImage, playerPx, playerPy,
                                       cell * PlayerDrawCells,
                                       UiPalette.PlayerR, UiPalette.PlayerG, UiPalette.PlayerB);
                    }

                    if (hasSprite && visual.Weapon != null && weaponFront)
                        visual.Weapon.Draw(player, playerPx, playerPy, roleScale, cell,
                                           visual.Anim.FlipH);
                }
            }

            // 敌人实体：模板 draw_enemy_pass 的占位表现（贴图缺失时退回墨色方块）。
            for (int i = 0; i < _battle.Enemies.Count; i++)
            {
                Enemy enemy = _battle.Enemies[i];
                if (enemy.Dead) continue;

                // 敌人同样使用插值后的位置，消除 20Hz 逻辑步进的顿挫。
                float ex = RenderCenterX(enemy) * cell - _camX;
                float ey = RenderCenterY(enemy) * cell - _camY;
                Painter.Sprite(App, App.Assets.EnemyImage, ex, ey,
                               cell * EnemyDrawCells, 40, 40, 45);

                float ratio = enemy.MaxHp > 0 ? (float)enemy.Hp / enemy.MaxHp : 0f;
                float bw = cell * 0.5f;
                float bh = cell * 0.06f;
                float bx = ex - bw * 0.5f;
                float by = ey - cell * 0.55f;
                Painter.Fill(App, bx, by, bw, bh, 40, 40, 45, 220);
                if (ratio > 0f)
                {
                    Painter.Fill(App, bx + 1f, by + 1f,
                                 (bw - 2f) * ratio, bh - 2f, 200, 60, 50, 255);
                }
            }

            // 飞行中的箭：模板 draw_bullet_pass 的 tilesheet row9 col7 箭贴图，
            // 按速度方向旋转（贴图箭尖朝上，旋转角 = 速度角 + 90°）。
            Image arrow = GetArrowImage();
            for (int i = 0; i < _battle.Bullets.Count; i++)
            {
                Bullet bullet = _battle.Bullets[i];
                float x1 = Fixed.ToFloat(bullet.CenterX) * cell - _camX;
                float y1 = Fixed.ToFloat(bullet.CenterY) * cell - _camY;

                if (arrow != null)
                {
                    float vx = Fixed.ToFloat(bullet.Vx);
                    float vy = Fixed.ToFloat(bullet.Vy);
                    float ang = (vx == 0f && vy == 0f)
                        ? 0f
                        : (float)Math.Atan2(vy, vx) + (float)(Math.PI * 0.5);
                    float scale = cell / 64f;   // 箭贴图 1 米 = 1 格
                    Bindings.JoyR2dImageDrawExScalar(arrow, 448f, 576f, 64f, 64f,
                        x1, y1, ang, scale, scale, 32f, 32f);
                }
                else
                {
                    // 图集缺失时的替代画法：上一帧中心到当前帧中心的线段
                    float x0 = (Fixed.ToFloat(bullet.PrevX) + Fixed.ToFloat(bullet.Width) * 0.5f) * cell - _camX;
                    float y0 = (Fixed.ToFloat(bullet.PrevY) + Fixed.ToFloat(bullet.Height) * 0.5f) * cell - _camY;
                    Painter.Line(App, x0, y0, x1, y1,
                                 UiPalette.AccentR, UiPalette.AccentG, UiPalette.AccentB, 255);
                }
            }
        }

        /// <summary>懒加载飞行箭贴图（tilesheet.png）；失败返回 null，调用方退回线段画法。</summary>
        private Image GetArrowImage()
        {
            if (_arrowImageTried) return _arrowImage;
            _arrowImageTried = true;
            try { _arrowImage = Bindings.ImageCreate(App.R2d, "tilesheet.png"); }
            catch (InvalidOperationException) { _arrowImage = null; }
            return _arrowImage;
        }

        /// <summary>
        /// 借 joy 的 tilemap 渲染器画一层瓦片。返回 false 表示这一帧画不了瓦片
        /// （无图集 / 渲染器建不出来 / 该层不存在），调用方据此退回占位画法。
        /// </summary>
        private bool DrawTileLayer(string layerName, float cell)
        {
            if (_tileRenderFailed || _world == null || _world.Tilemap == null || !_world.TileArtAvailable)
                return false;

            if (_tileRender == null)
            {
                try
                {
                    _tileRender = Bindings.JtilemapRenderCreate(App.R2d, AssetPaths.TileBase, null, null);
                }
                catch (InvalidOperationException)
                {
                    _tileRenderFailed = true;
                    return false;
                }
            }

            // 每格画布像素随窗口缩放变化，逐帧同步；相机是画布像素偏移。
            Bindings.JtilemapRenderSetTilePx(_tileRender, cell);
            return Bindings.JtilemapRenderLayer(_tileRender, _world.Tilemap, layerName,
                                                _camX, _camY, (uint)(_elapsedSeconds * 1000f));
        }

        /// <summary>没有瓦片图时的占位画法：碰撞格涂墨 + 淡色网格线。</summary>
        private void DrawGridPlaceholder(float cell)
        {
            int gx0 = Math.Max(0, (int)Math.Floor(_camX / cell));
            int gy0 = Math.Max(0, (int)Math.Floor(_camY / cell));
            int gx1 = Math.Min(_world.Width - 1, (int)Math.Ceiling((_camX + App.Width) / cell));
            int gy1 = Math.Min(_world.Height - 1, (int)Math.Ceiling((_camY + App.Height) / cell));

            for (int gy = gy0; gy <= gy1; gy++)
            {
                for (int gx = gx0; gx <= gx1; gx++)
                {
                    if (_world.At(gx, gy) != '#') continue;
                    float px = gx * cell - _camX;
                    float py = gy * cell - _camY;
                    Painter.Fill(App, px, py, cell, cell,
                                 UiPalette.InkR, UiPalette.InkG, UiPalette.InkB);
                }
            }

            // 淡色网格线（16px/格，按逻辑分辨率缩放）
            float mapW = _world.Width * cell;
            float mapH = _world.Height * cell;
            for (int gx = 0; gx <= _world.Width; gx++)
            {
                float px = gx * cell - _camX;
                if (px < 0f || px > App.Width) continue;
                Painter.Line(App, px, Math.Max(0f, -_camY), px,
                             Math.Min(App.Height, mapH - _camY),
                             UiPalette.LineR, UiPalette.LineG, UiPalette.LineB, 150);
            }
            for (int gy = 0; gy <= _world.Height; gy++)
            {
                float py = gy * cell - _camY;
                if (py < 0f || py > App.Height) continue;
                Painter.Line(App, Math.Max(0f, -_camX), py,
                             Math.Min(App.Width, mapW - _camX), py,
                             UiPalette.LineR, UiPalette.LineG, UiPalette.LineB, 150);
            }
        }

        private void DrawHud()
        {
            if (_battle == null) return;
            float s = Scale;

            string debug = "FPS " + ((int)App.Fps) + "    FRAME " + App.Frame +
                          "    TICK " + _logicTicks + "    HP " + (_player != null ? _player.Hp : 0);

            int total = GameWorld.EnemyTotal(App.SelectedLevel);
            int remaining = total - _battle.Kills;
            if (remaining < 0) remaining = 0;
            if (remaining > total) remaining = total;
            string counter = "剩余 " + remaining + " / " + total;
            Font font = App.Assets.FontSmall;
            if (font != null)
            {
                int tw = TextWidth(font, counter);
                const float padX = 8f;
                const float padY = 3f;
                float w = tw + padX * 2f * s;
                float h = (14f + padY * 2f) * s;
                // 暂停按钮：右上角 36x36、边距 8；敌人纸片放在它正下方，右对齐。
                float x = App.Width - w - 8f * s;
                float y = (8f + 36f + 8f) * s;

                Painter.Fill(App, x + 1.5f * s, y + 1.5f * s, w, h, 0, 0, 0, 25);
                Painter.Fill(App, x, y, w, h, 250, 248, 242, 150);
                Painter.Stroke(App, x, y, w, h, 70, 70, 80, 150);
                Painter.Fill(App, x, y, 3f * s, h, 200, 60, 50, 200);

                // 剩余数量少时用朱砂色，提醒快清完了。
                int tr = remaining <= 10 ? 190 : 40;
                int tg = remaining <= 10 ? 50 : 40;
                int tb = remaining <= 10 ? 40 : 45;
                Painter.Text(App, counter, x + padX * s, y + padY * s, tr, tg, tb);
            }

            if (!_showDebugHud || _player == null) return;
            // 模板 frame_display_pass：白色描边 + 深灰字，透明底。
            DrawTextShadowed(debug, 8f * s, 20f * s);
        }

        /// <summary>模板 jtext_printf_scaled 的 1px 白色描边（暗/亮背景都可读）。</summary>
        private void DrawTextShadowed(string text, float x, float y)
        {
            Font font = App.Assets.FontSmall;
            if (font == null || string.IsNullOrEmpty(text)) return;
            Bindings.JtextPrintx(App.R2d, font, text, 255u, 255u, 255u, 170u, x + 1f, y + 1f);
            Bindings.JtextPrintx(App.R2d, font, text, 60u, 60u, 70u, 235u, x, y);
        }

        private int TextWidth(Font font, string text)
        {
            if (font == null || string.IsNullOrEmpty(text)) return 0;
            return Bindings.JoyR2dTextMeasureW(App.R2d, font, text);
        }

        private void DrawText(Font font, string text, float x, float y, int r, int g, int b)
        {
            if (font == null || string.IsNullOrEmpty(text)) return;
            Bindings.JtextPrintx(App.R2d, font, text,
                                 (uint)r, (uint)g, (uint)b, 255u, x, y);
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
            _player = null;
            _visuals.Clear();
            _net?.Dispose();
            _net = null;
            _battle = null;
            _world = null;
        }
    }
}
