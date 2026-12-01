using System;
using System.Globalization;
using System.Text;
using Joy.Api;
using JoyGame.Config;
using JoyGame.Runtime;

namespace JoyGame.Scenes
{
    /// <summary>一局的结算类型；模板只有 Victory，这里扩展成通用结束结果。</summary>
    internal enum GameResultKind
    {
        None = 0,
        Victory = 1,
        Defeat = 2,
        Timeout = 3,
        Aborted = 4,
    }

    /// <summary>结算数据。由 PlayScene 在逻辑帧生成，经 GameHost 路由给 GameOverScene。</summary>
    internal sealed class GameResult
    {
        public GameResultKind Kind;
        public int LevelId;
        public GameModeKind Mode;
        public int Kills;
        public int RemainingEnemies;
        public int EnemyTotal;
        public int ElapsedTicks;
        public string Reason;

        public float ElapsedSeconds => ElapsedTicks * GameConfig.FixedTimestep;
    }

    /// <summary>
    /// 通用游戏结束场景：成功 / 失败 / 超时 / 中断共用同一套纸白布局。
    /// 结构沿用模板 victory_scene.cpp，但不再绑定“胜利”单一语义。
    /// </summary>
    internal sealed class GameOverScene : Scene
    {
        private readonly GameResult _result;
        private Button _retryButton;
        private Button _menuButton;
        private bool _prevMouseLeft;

        private float Scale => App.Height / 320.0f;

        public GameOverScene(GameHost app, GameResult result) : base(app, "GameOver")
        {
            _result = result ?? new GameResult
            {
                Kind = GameResultKind.Aborted,
                LevelId = app.SelectedLevel,
                Mode = app.Mode,
                Reason = "本局数据缺失",
            };
        }

        public override void Load()
        {
            Joy.Host.log("[game over scene] start kind=" + _result.Kind +
                         " level=" + _result.LevelId + " mode=" + _result.Mode);

            float s = Scale;
            string retryLabel = _result.Kind == GameResultKind.Defeat ? "重试本关" : "再战一局";
            _retryButton = Bindings.ButtonCreate(App.R2d,
                (144.0f * s) / App.Width, (288.0f * s) / App.Height,
                (160.0f * s) / App.Width, (32.0f * s) / App.Height);
            Painter.ApplyPaperButton(_retryButton);
            Bindings.ButtonSetTextOffset(_retryButton, 0, 2.0f * s);
            Bindings.ButtonSetTextx(_retryButton, App.Assets.FontBig, retryLabel,
                Encoding.UTF8.GetByteCount(retryLabel),
                UiPalette.InkR, UiPalette.InkG, UiPalette.InkB, 255);

            _menuButton = Bindings.ButtonCreate(App.R2d,
                (336.0f * s) / App.Width, (288.0f * s) / App.Height,
                (160.0f * s) / App.Width, (32.0f * s) / App.Height);
            Painter.ApplyPaperButton(_menuButton);
            Bindings.ButtonSetTextOffset(_menuButton, 0, 2.0f * s);
            Bindings.ButtonSetTextx(_menuButton, App.Assets.FontBig, "回主菜单",
                Encoding.UTF8.GetByteCount("回主菜单"),
                UiPalette.InkR, UiPalette.InkG, UiPalette.InkB, 255);
        }

        public override void Update(float dt)
        {
            InputSnapshot input = App.Input;
            float mx = input.WindowX;
            float my = input.WindowY;
            bool click = input.MouseLeftDown;
            bool held = input.MouseLeft;
            bool released = !held && _prevMouseLeft;

            if (click)
            {
                if (Bindings.ButtonIsPressed(_retryButton, mx, my))
                {
                    App.Scenes.RequestTransition(new LevelSelectScene(App, _result.Mode));
                    _prevMouseLeft = held;
                    return;
                }
                if (Bindings.ButtonIsPressed(_menuButton, mx, my))
                {
                    App.Scenes.RequestTransition(new MainScene(App));
                    _prevMouseLeft = held;
                    return;
                }
            }

            if (released)
            {
                Bindings.ButtonSetPressed(_retryButton, false);
                Bindings.ButtonSetPressed(_menuButton, false);
            }
            Bindings.ButtonIsHovered(_retryButton, mx, my);
            Bindings.ButtonIsHovered(_menuButton, mx, my);

            if (input.GetKeyDown(Scancodes.Escape))
                App.Scenes.RequestTransition(new MainScene(App));

            _prevMouseLeft = held;
        }

        public override void Render()
        {
            float w = App.Width;
            float h = App.Height;
            float s = Scale;

            Painter.Fill(App, 0f, 0f, w, h,
                         UiPalette.PaperR, UiPalette.PaperG, UiPalette.PaperB);
            Painter.DrawPaperGrid(App, GameConfig.PixelsPerCell * s, 90);

            TitleFor(_result.Kind, out string title, out int tr, out int tg, out int tb);
            DrawCentered(App.Assets.FontTitle, title, 64.0f * s, tr, tg, tb);

            int total = _result.EnemyTotal > 0 ? _result.EnemyTotal : _result.Kills + _result.RemainingEnemies;
            string summary = "第 " + _result.LevelId.ToString(CultureInfo.InvariantCulture) +
                             " 关 · 击杀 " + _result.Kills.ToString(CultureInfo.InvariantCulture) +
                             "/" + total.ToString(CultureInfo.InvariantCulture) +
                             " · 用时 " + _result.ElapsedSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " 秒";
            DrawCentered(App.Assets.FontBig, summary, 128.0f * s,
                         UiPalette.TextR, UiPalette.TextG, UiPalette.TextB);

            string tip = string.IsNullOrEmpty(_result.Reason) ? TipFor(_result.Kind) : _result.Reason;
            DrawCentered(App.Assets.FontBig, tip, 176.0f * s,
                         UiPalette.MutedTextR, UiPalette.MutedTextG, UiPalette.MutedTextB);

            Bindings.ButtonDraw(_retryButton);
            Bindings.ButtonDraw(_menuButton);
        }

        public override void Destroy()
        {
            Free(_retryButton, Bindings.ButtonDestroy);
            Free(_menuButton, Bindings.ButtonDestroy);
            _retryButton = null;
            _menuButton = null;
        }

        private void DrawCentered(Font font, string text, float y, int r, int g, int b)
        {
            if (font == null || string.IsNullOrEmpty(text)) return;
            int bytes = Encoding.UTF8.GetByteCount(text);
            int tw = Bindings.JoyR2dTextMeasureW(App.R2d, font, text, bytes);
            int th = Bindings.JoyR2dTextMeasureH(App.R2d, font, text, bytes);
            Bindings.JtextPrintx(App.R2d, font, text, bytes,
                                 (uint)r, (uint)g, (uint)b, 255u,
                                 (App.Width - tw) * 0.5f, y - th * 0.5f);
        }

        private static void TitleFor(GameResultKind kind, out string title, out int r, out int g, out int b)
        {
            switch (kind)
            {
                case GameResultKind.Victory:
                    title = "通  关";
                    r = UiPalette.InkR; g = UiPalette.InkG; b = UiPalette.InkB;
                    break;
                case GameResultKind.Defeat:
                    title = "任 务 失 败";
                    r = UiPalette.AccentR; g = UiPalette.AccentG; b = UiPalette.AccentB;
                    break;
                case GameResultKind.Timeout:
                    title = "时 间 到";
                    r = UiPalette.MutedTextR; g = UiPalette.MutedTextG; b = UiPalette.MutedTextB;
                    break;
                default:
                    title = "本 局 结 束";
                    r = UiPalette.MutedTextR; g = UiPalette.MutedTextG; b = UiPalette.MutedTextB;
                    break;
            }
        }

        private static string TipFor(GameResultKind kind)
        {
            switch (kind)
            {
                case GameResultKind.Victory: return "恭喜通关！";
                case GameResultKind.Defeat: return "本局失败，可重试本关";
                case GameResultKind.Timeout: return "已到达本关时限";
                default: return "本局已结束";
            }
        }

        private static void Free<T>(T obj, Action<T> destroy)
        {
            if (obj == null) return;
            GC.SuppressFinalize(obj);
            destroy(obj);
        }
    }
}
