using ProjectProxy2D.Audio;
using ProjectProxy2D.Input;
using ProjectProxy2D.Render;
using R2d = Sloth.R2d.R2dRenderer;
using Scene = Sloth.Scene.Scene;

namespace ProjectProxy2D.Scenes
{
    /// <summary>
    /// 设置子场景公共骨架：底部「恢复默认 / 返回」两按钮、Esc 返回、标题、重排与销毁。
    /// 具体控件由子类实现 On* 钩子；这样四个子场景的导航与按钮口径完全一致。
    /// </summary>
    internal abstract class SettingsSubScene : Scene
    {
        private UiButton _resetButton;
        private UiButton _backButton;
        private bool _prevMouseLeft;
        private int _layoutWidth;

        protected SettingsSubScene(GameApp app, string name) : base(app, name) { }

        protected float Scale => App.Height / 320.0f;

        public override void Load()
        {
            _layoutWidth = App.Width;
            CreateBottomButtons();
            OnLoad();
            Sloth.Host.log("[" + Name + " scene] start");
        }

        public override void Relayout()
        {
            if (_layoutWidth == App.Width) return;
            _layoutWidth = App.Width;
            RelayoutBottomButtons();
            OnRelayout();
        }

        private void CreateBottomButtons()
        {
            UiLayout.BottomButton(App, false, out float rx, out float ry, out float rw, out float rh);
            _resetButton = new UiButton(App, rx, ry, rw, rh, "恢复默认");
            UiLayout.BottomButton(App, true, out float bx, out float by, out float bw, out float bh);
            _backButton = new UiButton(App, bx, by, bw, bh, "返回");
        }

        private void RelayoutBottomButtons()
        {
            UiLayout.BottomButton(App, false, out float rx, out float ry, out float rw, out float rh);
            _resetButton?.Relayout(rx, ry, rw, rh);
            UiLayout.BottomButton(App, true, out float bx, out float by, out float bw, out float bh);
            _backButton?.Relayout(bx, by, bw, bh);
        }

        public override void Update(float dt)
        {
            InputFrame input = App.Input;
            bool click = input.MouseLeftDown;
            bool released = !input.MouseLeft && _prevMouseLeft;

            // 子类先处理自身控件，返回本次点击是否被消费（如下拉候选命中）。
            bool consumed = OnUpdate(input, click);
            bool uiClick = click && !consumed;

            if (uiClick)
            {
                if (_resetButton.Hit(input))
                {
                    OnResetDefaults();
                    App.Audio.PlayUi(UiSoundKind.Click);
                    _prevMouseLeft = input.MouseLeft;
                    return;
                }
                if (_backButton.Hit(input))
                {
                    App.Audio.PlayUi(UiSoundKind.Click);
                    BackToSettings();
                    _prevMouseLeft = input.MouseLeft;
                    return;
                }
            }
            if (released)
            {
                _resetButton.Release();
                _backButton.Release();
                OnRelease();
            }
            _resetButton.UpdateHover(input);
            _backButton.UpdateHover(input);

            if (input.GetKeyDown(Scancodes.Escape)) BackToSettings();
            _prevMouseLeft = input.MouseLeft;
        }

        protected void BackToSettings() =>
            App.Scenes.PostUserEvent(SettingsNavigation.Event, SettingsNavigation.BackToSettings);

        public override void Render()
        {
            Painter.Fill(App, 0f, 0f, App.Width, App.Height, 255, 255, 255, 255);
            float titleW = R2d.TextMeasureW(App.R2d, App.Content.FontTitle, Title);
            UiText.Draw(App, App.Content.FontTitle, Title, (App.Width - titleW) * 0.5f,
                        12.0f * Scale, 30, 30, 40);
            OnRender();
            _resetButton.Draw();
            _backButton.Draw();
        }

        public override void Destroy()
        {
            OnDestroy();
            _resetButton?.Destroy();
            _resetButton = null;
            _backButton?.Destroy();
            _backButton = null;
        }

        protected abstract string Title { get; }
        protected virtual void OnLoad() { }
        protected virtual void OnRelayout() { }
        protected virtual void OnRelease() { }
        protected virtual void OnDestroy() { }
        /// <summary>返回本次点击是否被本页控件消费。</summary>
        protected abstract bool OnUpdate(InputFrame input, bool click);
        protected abstract void OnRender();
        protected abstract void OnResetDefaults();
    }
}
