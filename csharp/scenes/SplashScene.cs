using Joy.Api;
using JoyGame.Config;
using JoyGame.Runtime;

namespace JoyGame.Scenes
{
    /// <summary>
    /// 模板 scenes/splash_scene.cpp 的 1:1 移植。
    /// 字段、时间分段（0.5 / 2.5 / 3.0）、Logo 几何与文案均照抄；
    /// 3.0s 后 requestTransition(MainScene) —— MainScene 尚未移植，登记到 pending 后
    /// 由宿主在 Tick 末尾消费；本轮只提供 SplashScene，过渡目标暂为 null（停留在 Splash）。
    /// </summary>
    internal sealed class SplashScene : Scene
    {
        private Image _logo;
        private float _elapsed;
        private float _alpha;
        private bool _fadedIn;
        private bool _fadingOut;

        public SplashScene(GameHost app) : base(app, "Splash") { }

        public override void Load()
        {
            try
            {
                // 模板 AssetManager::kPathBrandingLogo = "branding/logo.png"
                _logo = Bindings.ImageCreate(App.R2d, "branding/logo.png");
            }
            catch (System.InvalidOperationException)
            {
                _logo = null;
            }
            Joy.Host.log("[splash scene] start");
        }

        public override void Update(float dt)
        {
            _elapsed += dt;

            // 淡入 0~0.5s；保持 0.5~2.5s；淡出 2.5~3.0s
            if (_elapsed < 0.5f)
            {
                _alpha = _elapsed / 0.5f;
            }
            else if (_elapsed < 2.5f)
            {
                _alpha = 1.0f;
                _fadedIn = true;
            }
            else if (_elapsed < 3.0f)
            {
                _alpha = 1.0f - (_elapsed - 2.5f) / 0.5f;
                _fadingOut = true;
            }
            else
            {
                // 模板：requestTransition(new MainScene(ctx), TRANSITION_SPLASH_DONE)
                App.Scenes.RequestTransition(new MainScene(App));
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

            // Logo：对齐 16px 格，设计稿边长 96、y=48（480x320）
            if (_logo != null)
            {
                float side = 96.0f * s;
                Bindings.ImageDrawRect(App.R2d, _logo,
                    (w - side) * 0.5f, 48.0f * s, side, side);
            }

            // 标题：Logo 下方，y=176/320，深色
            Painter.TextCenter(App, "project proxy2d", w * 0.5f, 176.0f * s,
                               big: true, r: UiPalette.SlateR, g: UiPalette.SlateG, b: UiPalette.SlateB);

            // 版权行：底部，y = 1 - 32/320
            Painter.TextCenter(App, "Developed by 大懒虫工作室, 228407354@qq.com",
                               w * 0.5f, h - 32.0f * s,
                               r: UiPalette.MutedTextR, g: UiPalette.MutedTextG, b: UiPalette.MutedTextB);
        }

        public override void Destroy()
        {
            if (_logo != null)
            {
                Bindings.ImageDestroy(_logo);
                _logo = null;
            }
        }
    }
}
