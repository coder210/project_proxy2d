using System;
using JoyGame.Config;
using JoyGame.Layers;
using JoyGame.Runtime;

namespace JoyGame.Scenes
{
    /// <summary>
    /// 模板 scenes/main_scene.cpp 的 1:1 移植：
    /// 30 个闪动粒子、脉冲标题、底部版本号、MenuLayer 四按钮。
    /// 键盘/用户事件路由在宿主（对应模板 main.cpp）里处理。
    /// </summary>
    internal sealed class MainScene : Scene
    {
        private const int MaxParticles = 30;

        private struct Particle
        {
            public float X, Y;
            public float Vx, Vy;
            public float Alpha;
            public float Size;
            public float Phase;
            public float TwinkleSpeed;
        }

        private readonly Particle[] _particles = new Particle[MaxParticles];
        private float _elapsed;
        private MenuLayer _menu;
        private readonly Random _rng = new Random();

        public MainScene(GameHost app) : base(app, "Main") { }

        public override void Load()
        {
            Joy.Host.log("[main scene] start...");

            float w = App.Width;
            float h = App.Height;
            for (int i = 0; i < MaxParticles; i++)
            {
                _particles[i] = new Particle
                {
                    X = (float)(_rng.NextDouble() * w),
                    Y = (float)(_rng.NextDouble() * h),
                    Vx = ((float)_rng.NextDouble() - 0.5f) * 6.0f,
                    Vy = ((float)_rng.NextDouble() - 0.5f) * 6.0f,
                    Alpha = 0.08f + (float)_rng.NextDouble() * 0.15f,
                    Size = 1.5f + (float)_rng.NextDouble() * 1.5f,
                    Phase = (float)_rng.NextDouble() * 6.2832f,
                    TwinkleSpeed = 0.8f + (float)_rng.NextDouble() * 1.5f,
                };
            }

            _menu = new MenuLayer(App);
        }

        public override void HandleUiEvent(InputSnapshot input)
        {
            if (_menu != null) _menu.HandleUiEvent(input);
        }

        public override void Update(float dt)
        {
            _elapsed += dt;

            float w = App.Width;
            float h = App.Height;
            for (int i = 0; i < MaxParticles; i++)
            {
                Particle p = _particles[i];
                p.X += p.Vx * dt;
                p.Y += p.Vy * dt;
                if (p.X < 0) p.X += w;
                if (p.X > w) p.X -= w;
                if (p.Y < 0) p.Y += h;
                if (p.Y > h) p.Y -= h;
                _particles[i] = p;
            }
        }

        public override void Render()
        {
            float w = App.Width;
            float h = App.Height;
            float s = h / 320.0f;

            // 纸底：与游戏场景地图底色一致
            Painter.Fill(App, 0f, 0f, w, h,
                         UiPalette.PaperR, UiPalette.PaperG, UiPalette.PaperB);
            Painter.DrawPaperGrid(App, GameConfig.PixelsPerCell * s, 90);

            // 极淡闪动粒子（纸底上用墨绿）
            for (int i = 0; i < MaxParticles; i++)
            {
                Particle p = _particles[i];
                float twinkle = 0.5f + 0.5f * (float)Math.Sin(_elapsed * p.TwinkleSpeed + p.Phase);
                float a = p.Alpha * twinkle;
                if (a < 0.01f) continue;
                int alpha = (int)(a * 255.0f);
                Painter.Fill(App, p.X, p.Y, p.Size, p.Size,
                             UiPalette.InkR, UiPalette.InkG, UiPalette.InkB, alpha);
            }

            // 脉冲标题（22/320 顶部留白）
            float pulse = 0.8f + 0.2f * (float)Math.Sin(_elapsed * 1.8f);
            int tc = (int)(pulse * 255.0f);
            Painter.TextCenter(App, "project proxy2d", w * 0.5f, 22.0f * s,
                               big: true, r: UiPalette.SlateR, g: UiPalette.SlateG, b: UiPalette.SlateB, a: tc);

            // 版本号（1 - 20/320）
            Painter.TextCenter(App, "v1.0.0", w * 0.5f, h - 20.0f * s,
                               r: UiPalette.MutedTextR, g: UiPalette.MutedTextG, b: UiPalette.MutedTextB);

            if (_menu != null) _menu.Render();
        }

        public override void Destroy()
        {
            if (_menu != null)
            {
                _menu.Destroy();
                _menu = null;
            }
        }
    }
}
