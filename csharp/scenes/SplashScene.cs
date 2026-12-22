using ProjectProxy2D.Config;
using ProjectProxy2D.Render;
using Image = Sloth.R2d.Image;
using Scene = Sloth.Scene.Scene;

namespace ProjectProxy2D.Scenes
{
    /// <summary>
    /// 模板 scenes/splash_scene.cpp 的 1:1 移植。
    /// 字段、时间分段（0.5 / 2.5 / 3.0）、Logo 几何与文案均照抄；
    /// 3.0s 后通过 RequestTransition(new MainScene(App)) 进入主菜单，
    /// 由 SceneManager 在 ProcessPending 时完成切换。
    /// </summary>
    internal sealed class SplashScene : Scene
    {
        private Image _logo;
        private float _elapsed;
        private float _alpha;

        public SplashScene(GameApp app) : base(app, "Splash") { }

        public override void Load()
        {
            try
            {
                // 模板 AssetManager::kPathBrandingLogo = "branding/logo.png"
                _logo = Sloth.R2d.Image.Create(App.R2d, "branding/logo.png");
            }
            catch (System.InvalidOperationException)
            {
                _logo = null;
            }
            Sloth.Host.log("[splash scene] start");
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
            }
            else if (_elapsed < 3.0f)
            {
                _alpha = 1.0f - (_elapsed - 2.5f) / 0.5f;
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

            // 纯白底：与模板启动页/主菜单保持一致。
            Painter.Fill(App, 0f, 0f, w, h, 255, 255, 255, 255);

            // Logo：对齐 16px 格，设计稿边长 96、y=48（480x320）
            if (_logo != null)
            {
                float side = 96.0f * s;
                Sloth.R2d.Image.DrawRect(App.R2d, _logo,
                    (w - side) * 0.5f, 48.0f * s, side, side);
            }

            // 标题：Logo 下方，y=176/320，深色
            Painter.TextCenter(App, "project proxy2d", w * 0.5f, 176.0f * s,
                               big: true, r: 30, g: 30, b: 40);

            // 版权行：底部，y = 1 - 32/320
            Painter.TextCenter(App, "Developed by 大懒虫工作室, 228407354@qq.com",
                               w * 0.5f, h - 32.0f * s,
                               r: 90, g: 90, b: 100);
        }

        public override void Destroy()
        {
            if (_logo != null)
            {
                Sloth.R2d.Image.Destroy(_logo);
                _logo = null;
            }
        }
    }
}
