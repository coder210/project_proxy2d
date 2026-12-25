using ProjectProxy2D.Audio;
using ProjectProxy2D.Input;
using ProjectProxy2D.Render;

namespace ProjectProxy2D.Scenes
{
    /// <summary>「画面设置」子场景：全屏切换按钮。全屏只作用当前进程，不落盘。</summary>
    internal sealed class DisplaySettingsScene : SettingsSubScene
    {
        private const float ButtonHeight = 34f;
        private UiButton _fullscreenButton;

        public DisplaySettingsScene(GameApp app) : base(app, "DisplaySettings") { }

        protected override string Title => "画面设置";

        private void FullscreenRect(out float x, out float y, out float w, out float h)
        {
            UiLayout.Cell(App, 0, 1, out x, out y, out w, out _);
            h = ButtonHeight * Scale;
        }

        private string FullscreenText() => App.Settings.Fullscreen ? "全屏：开" : "全屏：关";

        protected override void OnLoad()
        {
            FullscreenRect(out float x, out float y, out float w, out float h);
            _fullscreenButton = new UiButton(App, x, y, w, h, FullscreenText());
        }

        protected override void OnRelayout()
        {
            FullscreenRect(out float x, out float y, out float w, out float h);
            _fullscreenButton?.Relayout(x, y, w, h);
        }

        protected override bool OnUpdate(InputFrame input, bool click)
        {
            if (click && _fullscreenButton != null && _fullscreenButton.Hit(input))
            {
                bool fs = !App.Settings.Fullscreen;
                App.Settings.Fullscreen = fs;
                Sloth.Core.Window.SetFullscreen(App.Window, fs);
                App.Audio.PlayUi(UiSoundKind.Switch);
                _fullscreenButton.SetText(FullscreenText());
                return true;
            }
            _fullscreenButton?.UpdateHover(input);
            return false;
        }

        protected override void OnRelease() => _fullscreenButton?.Release();

        protected override void OnResetDefaults()
        {
            App.Settings.Fullscreen = false;
            Sloth.Core.Window.SetFullscreen(App.Window, false);
            _fullscreenButton?.SetText(FullscreenText());
        }

        protected override void OnRender()
        {
            UiLayout.Cell(App, 0, 0, out float lx, out float ly, out float lw, out _);
            float th = UiText.TextHeight(App, App.Content.FontBig, "全屏");
            UiText.Draw(App, App.Content.FontBig, "全屏", lx, ly + (ButtonHeight * Scale - th) * 0.5f, 50, 50, 60);
            _fullscreenButton?.Draw();
        }

        protected override void OnDestroy()
        {
            _fullscreenButton?.Destroy();
            _fullscreenButton = null;
        }
    }
}
