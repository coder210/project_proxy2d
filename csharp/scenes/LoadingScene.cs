using System.Text;
using Joy.Api;
using JoyGame.Runtime;

namespace JoyGame.Scenes
{
    /// <summary>
    /// 模板 scenes/loading_scene.cpp 的 C# 移植：
    /// - 每 0.4s 切换一个点
    /// - 0.5s 设置运行模式并创建目标场景
    /// - 1.5s 后 requestTransition 切到目标场景
    /// 目标 GameScene（PlayScene）尚未移植，暂用一个标注清楚的占位场景承接过渡。
    /// </summary>
    internal sealed class LoadingScene : Scene
    {
        private readonly GameModeKind _targetMode;
        private Scene _targetScene;
        private float _elapsed;
        private float _dotTimer;
        private int _dotCount;
        private bool _loaded;

        public LoadingScene(GameHost app, GameModeKind mode) : base(app, "Loading")
        {
            _targetMode = mode;
        }

        public override void Load()
        {
            Joy.Host.log("[loading scene] loading... mode=" + _targetMode);
        }

        public override void Update(float dt)
        {
            _elapsed += dt;

            _dotTimer += dt;
            if (_dotTimer >= 0.4f)
            {
                _dotCount = (_dotCount + 1) % 4;
                _dotTimer = 0f;
            }

            if (!_loaded && _elapsed >= 0.5f)
            {
                // 模板 reset_context_for_mode(ctx, target_mode) 中的 ctx->mode = mode
                App.SetMode(_targetMode);
                // 模板 new GameScene(ctx)；PlayScene 未移植，用占位场景承接
                _targetScene = new PlayScenePlaceholder(App);
                _loaded = true;
            }

            if (_loaded && _elapsed >= 1.5f && _targetScene != null)
            {
                App.Scenes.RequestTransition(_targetScene);
                _targetScene = null;   // 模板 target_scene.release()
            }
        }

        public override void Render()
        {
            float w = App.Width;
            float h = App.Height;
            float s = h / 320.0f;

            Painter.Fill(App, 0f, 0f, w, h, 255, 255, 255);

            string text = "加载中";
            if (_dotCount == 1) text += ".";
            else if (_dotCount == 2) text += "..";
            else if (_dotCount == 3) text += "...";

            Font font = App.Assets.FontBig;
            int bytes = Encoding.UTF8.GetByteCount(text);
            int tw = Bindings.JoyR2dTextMeasureW(App.R2d, font, text, bytes);
            int th = Bindings.JoyR2dTextMeasureH(App.R2d, font, text, bytes);
            Bindings.JtextPrintx(App.R2d, font, text, bytes,
                40, 40, 45, 255,
                (w - tw) * 0.5f, h * 0.5f - 12.0f * s);
        }

        public override void Destroy()
        {
            _targetScene = null;
        }
    }

    /// <summary>
    /// 明确标注的占位场景：只承接 Loading 的 1.5s 过渡，不实现任何玩法。
    /// 等 PlayScene 按模板 game_scene.cpp 移植后替换。
    /// </summary>
    internal sealed class PlayScenePlaceholder : Scene
    {
        public PlayScenePlaceholder(GameHost app) : base(app, "game") { }

        public override void Load()
        {
            Joy.Host.log("[play scene] placeholder: GameScene not ported yet, mode=" + App.Mode);
        }

        public override void Render()
        {
            Painter.Fill(App, 0f, 0f, App.Width, App.Height, 255, 255, 255);
            Painter.TextCenter(App, "PlayScene not ported yet", App.Width * 0.5f,
                               App.Height * 0.5f, big: true, r: 90, g: 90, b: 100);
        }
    }
}
