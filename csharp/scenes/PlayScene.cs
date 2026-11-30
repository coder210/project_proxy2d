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
    /// 模板 scenes/game_scene.cpp 的 C# 骨架移植（阶段 A + 层结构）：
    /// - 固定步长 20Hz 逻辑循环（本阶段只累计 tick，不接实体玩法）
    /// - 静态地图 + 相机跟随玩家出生点
    /// - 敌人计数 HUD + FPS/Frame
    /// - PauseMenuLayer / GameplayControlsLayer 按模板顺序挂载（仅本地玩家）
    /// 后续阶段 C/D 会在此挂玩法系统与帧同步网络。
    /// </summary>
    internal sealed class PlayScene : Scene
    {
        /// <summary>模板 events.h：VICTORY_EVENT = 0x8。</summary>
        public const int VictoryEvent = 0x8;
        public const int VictoryTriggered = 1;

        private readonly NetModeConfig _cfg;
        private GameWorld _world;
        private float _accumulator;
        private int _logicTicks;
        private float _camX;
        private float _camY;

        private GameplayInputState _inputState;
        private PauseMenuLayer _pauseLayer;
        private GameplayControlsLayer _gcl;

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

            // 模板 init()：只有 cfg.localPlayer 才建暂停层与操作层。
            if (_cfg.LocalPlayer)
            {
                _inputState = new GameplayInputState();
                _pauseLayer = new PauseMenuLayer(App, _inputState);
                _gcl = new GameplayControlsLayer(App, _inputState);
            }
            UpdateCamera();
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
            UpdateCamera();

            // 模板：仅单机暂停时跳过固定步模拟；联机暂停会让双端帧号发散。
            bool simPaused = _pauseLayer != null && _pauseLayer.ShouldPauseSim;
            if (simPaused) _accumulator = 0f;
            else _accumulator += dt;

            int guard = 0;
            while (_accumulator >= GameConfig.FixedTimestep && guard++ < 8)
            {
                _accumulator -= GameConfig.FixedTimestep;
                LogicTick();
            }
        }

        private void LogicTick()
        {
            // 阶段 A 尚无实体玩法系统；只保留逻辑 tick 计数供 HUD/后续阶段使用。
            _logicTicks++;
        }

        private void UpdateCamera()
        {
            if (_world == null) return;
            float cell = GameConfig.PixelsPerCell * Scale;
            float mapW = _world.Width * cell;
            float mapH = _world.Height * cell;
            _world.PlayerSpawn(out long sx, out long sy);
            float px = Fixed.ToFloat(sx) * cell;
            float py = Fixed.ToFloat(sy) * cell;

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
            Painter.Fill(App, 0f, 0f, App.Width, App.Height, 248, 246, 240);

            if (_world == null) return;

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
                    Painter.Fill(App, px, py, cell, cell, 38, 48, 42);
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
                             Math.Min(App.Height, mapH - _camY), 208, 206, 198, 150);
            }
            for (int gy = 0; gy <= _world.Height; gy++)
            {
                float py = gy * cell - _camY;
                if (py < 0f || py > App.Height) continue;
                Painter.Line(App, Math.Max(0f, -_camX), py,
                             Math.Min(App.Width, mapW - _camX), py, 208, 206, 198, 150);
            }

            // 出生点标记：玩家角色 + 敌人出生格（无实体玩法时仅作静态示意）
            _world.PlayerSpawn(out long sx, out long sy);
            float spawnX = Fixed.ToFloat(sx) * cell - _camX;
            float spawnY = Fixed.ToFloat(sy) * cell - _camY;
            Painter.Sprite(App, App.Assets.PlayerImage, spawnX, spawnY,
                           cell * 0.85f, 60, 100, 150);

            for (int i = 0; i < _world.EnemyCount; i++)
            {
                int cellIndex = _world.EnemyCells[i];
                int egx = cellIndex % _world.Width;
                int egy = cellIndex / _world.Width;
                float ex = (egx + 0.5f) * cell - _camX;
                float ey = (egy + 0.5f) * cell - _camY;
                Painter.Fill(App, ex - cell * 0.18f, ey - cell * 0.18f,
                             cell * 0.36f, cell * 0.36f, 150, 60, 60);
            }
        }

        private void DrawHud()
        {
            float s = Scale;
            Painter.Fill(App, 0f, 0f, App.Width, 30f * s, 40, 40, 48, 190);

            string left = "FPS " + ((int)App.Fps) + "    FRAME " + App.Frame + "    TICK " + _logicTicks;
            DrawText(App.Assets.FontSmall, left, 10f * s, 2f * s, 240, 240, 244);

            string right = "剩余敌人 " + _world.EnemyCount + " / " + GameWorld.EnemyTotal(App.SelectedLevel);
            float w = TextWidth(App.Assets.FontSmall, right);
            DrawText(App.Assets.FontSmall, right, App.Width - w - 10f * s, 2f * s, 240, 240, 244);
        }

        private int TextWidth(Font font, string text)
        {
            if (font == null || string.IsNullOrEmpty(text)) return 0;
            return Bindings.JoyR2dTextMeasureW(App.R2d, font, text, Encoding.UTF8.GetByteCount(text));
        }

        private void DrawText(Font font, string text, float x, float y, int r, int g, int b)
        {
            if (font == null || string.IsNullOrEmpty(text)) return;
            Bindings.JtextPrintx(App.R2d, font, text, Encoding.UTF8.GetByteCount(text),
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
