using System;
using System.Text;
using Joy.Api;
using JoyGame.Config;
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
        private float _accumulator;
        private int _logicTicks;
        private float _camX;
        private float _camY;

        // joy tilemap 瓦片层渲染器（懒建）：Background 画在角色下、Foreground 画在角色上。
        private JtilemapRender _tileRender;
        private bool _tileRenderFailed;
        private float _elapsedSeconds;   // 传给渲染器，用于动画瓦片取帧

        // 定点逻辑坐标：与模板 LogicPositionComponent 一致，存碰撞盒左上角。
        private long _playerX;
        private long _playerY;
        private long _moveStep;
        private long _diagonalStep;

        // 语义：1 格 = 1 米。玩家碰撞盒与"可见本体"都取 0.8 格，共用同一个常量，
        // 避免以后只改视觉或只改碰撞导致两者错位。
        private const float PlayerSizeCells = 0.8f;

        // 玩家序列帧动画（模板 passes/draw_player_pass.h 的移植）：纯渲染，不进逻辑/快照。
        // _faceDir 沿用模板 input_to_dir：0=下 1=左 2=右 3=上；图集朝左，默认朝左。
        private PlayerAnimator _playerAnim;
        private int _faceDir = 1;
        private bool _prevAttack;
        private static readonly long PlayerBoxW = Fixed.FromFloat(PlayerSizeCells);
        private static readonly long PlayerBoxH = Fixed.FromFloat(PlayerSizeCells);
        private static readonly long PlayerHalfW = Fixed.FromFloat(PlayerSizeCells * 0.5f);
        private static readonly long PlayerHalfH = Fixed.FromFloat(PlayerSizeCells * 0.5f);
        private static readonly long CollisionEps = Fixed.FromFloat(0.001f);

        // 玩家贴图是 64x64，不透明本体只有 43x42（约占画布 0.67），四周是透明留白。
        // 目标：可见本体 = 一格宽度的 80%（0.8 * 16 = 12.8 px），
        // 所以绘制尺寸要按 "目标占比 / 本体占比" 反推，而不是直接用 0.8 格去画。
        // 这段只服务于"没有序列帧素材时"的占位画法（见 DrawMap）。
        private const float PlayerBodyRatio = 43.0f / 64.0f;
        private const float PlayerVisibleCells = PlayerSizeCells;
        private const float PlayerDrawCells = PlayerVisibleCells / PlayerBodyRatio;   // ≈ 1.19 格

        private long PlayerCenterX => Fixed.Add(_playerX, PlayerHalfW);
        private long PlayerCenterY => Fixed.Add(_playerY, PlayerHalfH);

        private GameplayInputState _inputState;
        private PauseMenuLayer _pauseLayer;
        private GameplayControlsLayer _gcl;

        // 结算状态：单机/Host/Client 都从同一份运行时数据推导；Dedicated Server 不切场景。
        private int _playerHp;
        private int _kills;
        private int _aliveEnemies;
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
            _world = GameWorld.Load(App.SelectedLevel);
            _accumulator = 0f;
            _logicTicks = 0;
            _camX = 0f;
            _camY = 0f;

            _world.PlayerSpawn(out long spawnX, out long spawnY);
            _playerX = Fixed.Sub(spawnX, PlayerHalfW);
            _playerY = Fixed.Sub(spawnY, PlayerHalfH);
            float speed = CharacterCatalog.Get(App.SelectedCharId).MoveSpeed;
            if (speed <= 0f) speed = GameConfig.MoveSpeedFallback;
            _moveStep = Fixed.Mul(Fixed.FromFloat(speed), Fixed.FromFloat(GameConfig.FixedTimestep));
            _diagonalStep = Fixed.Mul(_moveStep, Fixed.FromFloat(GameConfig.DiagonalFactor));

            CharacterDef def = CharacterCatalog.Get(App.SelectedCharId);
            _playerHp = def.MaxHp > 0 ? def.MaxHp : 1;

            // 玩家动画：模板在渲染阶段按角色 id 建一次定义并缓存；这里每次进关卡建一份，
            // 角色/素材变了自然重建。纯渲染状态，不参与逻辑与快照。
            _playerAnim = new PlayerAnimator(App, def);
            _faceDir = 1;
            _prevAttack = false;
            _kills = 0;
            _aliveEnemies = _world.EnemyCount;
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
            UpdateCamera();

            // 冒烟夹具：跳过战斗直接验证事件 → GameOverScene → 按钮路由。
            if (_forcedResult != GameResultKind.None)
            {
                if (_forcedResult == GameResultKind.Victory)
                {
                    _kills = _aliveEnemies;
                    _aliveEnemies = 0;
                }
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
            UpdateCamera();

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
        }

        private void LogicTick()
        {
            _logicTicks++;
            MovePlayer();
            UpdateResultDetection(GameConfig.FixedTimestep);
        }

        /// <summary>
        /// 模板 player_render_pass 里的动画推进：参数只取"是否在移动 / 朝向 / 攻击沿"，
        /// 用渲染帧 dt 推进（12 FPS 取帧），不写回任何逻辑状态。
        /// 攻击 trigger 取按键/触屏的按下沿（松开再按才算一次），避免按住时反复重置。
        /// </summary>
        private void UpdatePlayerAnimation(float dt)
        {
            if (_playerAnim == null) return;

            int mask = _inputState != null ? (_inputState.Mask & Protocol.InputDirMask) : 0;
            // 只按左右改变朝向；上下沿用上一次朝向，避免上下走时左右抖动（与模板一致）。
            if ((mask & Protocol.InputRight) != 0) _faceDir = 2;
            else if ((mask & Protocol.InputLeft) != 0) _faceDir = 1;

            bool attackHeld = _inputState != null && (_inputState.Mask & Protocol.InputAttack) != 0;
            bool attackTrigger = attackHeld && !_prevAttack;
            _prevAttack = attackHeld;

            _playerAnim.Update(dt, mask != 0, _faceDir, attackTrigger, false, _playerHp <= 0);
        }

        /// <summary>供后续战斗系统扣血；非权威端在帧同步写入 HP 后调用同一路径。</summary>
        internal void ApplyLocalPlayerDamage(int amount)
        {
            if (amount <= 0 || _resultPosted) return;
            int next = _playerHp - amount;
            _playerHp = next > 0 ? next : 0;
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
        /// 单机/Host/Client 用同一份逻辑状态判定结果：HP&lt;=0 失败，当前敌人槽位清零胜利。
        /// Dedicated Server（cfg.localPlayer=false）不登记结算、不切场景，保持权威帧循环。
        /// </summary>
        private void UpdateResultDetection(float dt)
        {
            if (_resultPosted || !_cfg.LocalPlayer) return;

            GameResultKind observed = GameResultKind.None;
            if (_playerHp <= 0) observed = GameResultKind.Defeat;
            else if (_aliveEnemies <= 0) observed = GameResultKind.Victory;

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

        /// <summary>后续战斗系统击杀敌人时调用；不修改 GameWorld 缓存，只更新本局计数。</summary>
        internal void RegisterEnemyKill()
        {
            if (_resultPosted || _aliveEnemies <= 0) return;
            _aliveEnemies--;
            _kills++;
        }

        private void PostResult(GameResultKind kind)
        {
            if (_resultPosted) return;
            _resultPosted = true;

            int total = GameWorld.EnemyTotal(App.SelectedLevel);
            int remaining = _aliveEnemies;
            int kills = _kills;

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

        /// <summary>
        /// 模板 movement_system 的最小移植：定点步长、斜向归一化、先 Y 后 X 分轴碰撞。
        /// 输入来自键盘与虚拟摇杆合并后的 GameplayInputState.Mask。
        /// </summary>
        private void MovePlayer()
        {
            if (_world == null || _inputState == null) return;
            int mask = _inputState.Mask & Protocol.InputDirMask;
            if (mask == 0) return;

            bool vertical = (mask & (Protocol.InputUp | Protocol.InputDown)) != 0;
            bool horizontal = (mask & (Protocol.InputLeft | Protocol.InputRight)) != 0;
            long step = vertical && horizontal ? _diagonalStep : _moveStep;

            long candY = _playerY;
            int dy = 0;
            if ((mask & Protocol.InputUp) != 0) { candY = Fixed.Sub(candY, step); dy = -1; }
            if ((mask & Protocol.InputDown) != 0) { candY = Fixed.Add(candY, step); dy = 1; }
            if (dy != 0)
            {
                _playerY = BoxBlocked(_playerX, candY, PlayerBoxW, PlayerBoxH)
                    ? SnapAxis(_playerY, PlayerBoxH, candY, dy)
                    : candY;
            }

            long candX = _playerX;
            int dx = 0;
            if ((mask & Protocol.InputLeft) != 0) { candX = Fixed.Sub(candX, step); dx = -1; }
            if ((mask & Protocol.InputRight) != 0) { candX = Fixed.Add(candX, step); dx = 1; }
            if (dx != 0)
            {
                _playerX = BoxBlocked(candX, _playerY, PlayerBoxW, PlayerBoxH)
                    ? SnapAxis(_playerX, PlayerBoxW, candX, dx)
                    : candX;
            }
        }

        private bool BoxBlocked(long x, long y, long w, long h)
        {
            long x1 = Fixed.Add(x, w);
            long y1 = Fixed.Add(y, h);
            int gx0 = Fixed.FloorToInt(x);
            int gy0 = Fixed.FloorToInt(y);
            int gx1 = Fixed.FloorToInt(Fixed.Sub(x1, CollisionEps));
            int gy1 = Fixed.FloorToInt(Fixed.Sub(y1, CollisionEps));

            for (int gy = gy0; gy <= gy1; gy++)
            {
                for (int gx = gx0; gx <= gx1; gx++)
                {
                    if (_world.Collidable(gx, gy)) return true;
                }
            }
            return false;
        }

        private static long SnapAxis(long pos, long size, long cand, int dir)
        {
            if (dir < 0)
            {
                // 上/左：前缘贴齐到墙格的右/下边界。
                return Fixed.FromInt(Fixed.FloorToInt(cand) + 1);
            }
            // 下/右：后缘贴齐到墙格的左/上边界。
            int g = Fixed.FloorToInt(Fixed.Sub(Fixed.Add(cand, size), CollisionEps));
            return Fixed.Sub(Fixed.FromInt(g), size);
        }

        private void UpdateCamera()
        {
            if (_world == null) return;
            float cell = GameConfig.PixelsPerCell * Scale;
            float mapW = _world.Width * cell;
            float mapH = _world.Height * cell;
            float px = Fixed.ToFloat(PlayerCenterX) * cell;
            float py = Fixed.ToFloat(PlayerCenterY) * cell;

            _camX = mapW > App.Width ? Clamp(px - App.Width * 0.5f, 0f, mapW - App.Width)
                                     : (mapW - App.Width) * 0.5f;
            _camY = mapH > App.Height ? Clamp(py - App.Height * 0.5f, 0f, mapH - App.Height)
                                      : (mapH - App.Height) * 0.5f;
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
            if (_gcl != null) _gcl.Render();
            if (_pauseLayer != null) _pauseLayer.Render();   // 暂停菜单在最上层
        }

        private void DrawMap()
        {
            float s = Scale;
            float cell = GameConfig.PixelsPerCell * s;
            Painter.Fill(App, 0f, 0f, App.Width, App.Height,
                         UiPalette.PaperR, UiPalette.PaperG, UiPalette.PaperB);

            if (_world == null) return;

            // 有图集时由 joy 的 tilemap 渲染器画瓦片层（动画瓦片按 _elapsedSeconds 取帧）；
            // 缺图时退回“碰撞格涂墨 + 网格线”的占位画法，避免渲染器退化成洋红占位块。
            bool tiles = DrawTileLayer("Background", cell);
            if (!tiles) DrawGridPlaceholder(cell);

            // 玩家当前位置 + 敌人出生格（敌人尚无实体玩法，仅作静态示意）
            float playerPx = Fixed.ToFloat(PlayerCenterX) * cell - _camX;
            float playerPy = Fixed.ToFloat(PlayerCenterY) * cell - _camY;
            if (_playerAnim != null && _playerAnim.Available)
            {
                // 模板 draw_player_pass：帧高 = 1 格，绕帧中心绘制，朝右时水平翻转
                _playerAnim.Draw(playerPx, playerPy, cell);
            }
            else
            {
                // 序列帧素材缺失时才退回旧的静态色块/整图绘制
                Painter.Sprite(App, App.Assets.PlayerImage, playerPx, playerPy,
                               cell * PlayerDrawCells, UiPalette.PlayerR, UiPalette.PlayerG, UiPalette.PlayerB);
            }

            for (int i = 0; i < _aliveEnemies; i++)
            {
                int cellIndex = _world.EnemyCells[i];
                int egx = cellIndex % _world.Width;
                int egy = cellIndex / _world.Width;
                float ex = (egx + 0.5f) * cell - _camX;
                float ey = (egy + 0.5f) * cell - _camY;
                Painter.Fill(App, ex - cell * 0.18f, ey - cell * 0.18f,
                             cell * 0.36f, cell * 0.36f,
                             UiPalette.AccentR, UiPalette.AccentG, UiPalette.AccentB);
            }

            // 前景瓦片（树冠、栅栏等遮挡物）画在角色之上
            if (tiles) DrawTileLayer("Foreground", cell);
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
            float s = Scale;
            Painter.Fill(App, 0f, 0f, App.Width, 30f * s,
                         UiPalette.SlateR, UiPalette.SlateG, UiPalette.SlateB, 190);

            string left = "FPS " + ((int)App.Fps) + "    FRAME " + App.Frame +
                          "    TICK " + _logicTicks + "    HP " + _playerHp;
            DrawText(App.Assets.FontSmall, left, 10f * s, 2f * s,
                     UiPalette.HudTextR, UiPalette.HudTextG, UiPalette.HudTextB);

            string right = "剩余敌人 " + _aliveEnemies + " / " + GameWorld.EnemyTotal(App.SelectedLevel);
            float w = TextWidth(App.Assets.FontSmall, right);
            DrawText(App.Assets.FontSmall, right, App.Width - w - 10f * s, 2f * s,
                     UiPalette.HudTextR, UiPalette.HudTextG, UiPalette.HudTextB);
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

        public override void Destroy()
        {
            // 模板顺序：pause → debug → gcl（本阶段无独立 DebugLayer）。
            if (_pauseLayer != null) { _pauseLayer.Destroy(); _pauseLayer = null; }
            if (_gcl != null) { _gcl.Destroy(); _gcl = null; }
            _inputState = null;
            _world = null;
        }
    }
}
