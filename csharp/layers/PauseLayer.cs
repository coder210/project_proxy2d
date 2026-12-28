using System;
using System.Text;
using ProjectProxy2D.Config;
using ProjectProxy2D.Scenes;
using ProjectProxy2D.Audio;
using ProjectProxy2D.Input;
using ProjectProxy2D.Render;
using Button = Sloth.R2d.Button;
using Font = Sloth.R2d.Font;
using R2d = Sloth.R2d.R2dRenderer;
using Slider = Sloth.R2d.Slider;

namespace ProjectProxy2D.Layers
{
    /// <summary>
    /// 模板 layers/pause_menu_layer.cpp 的 C# 层移植：
    /// 继续 / 设置 / 返回主菜单 / 退出，设置页含音乐与音效滑块。
    /// 按钮与滑块使用引擎 r2d 控件，面板、标题与标签仍由 Painter 绘制。
    /// </summary>
    internal sealed class PauseLayer
    {
        private enum Page { None, Menu, Confirm, Settings }
        private enum ConfirmAction { MainMenu, Quit }

        private struct UiRect
        {
            public float X, Y, W, H;

            public UiRect(float x, float y, float w, float h)
            {
                X = x; Y = y; W = w; H = h;
            }
        }

        private readonly GameApp _app;
        private readonly GameplayInputState _input;
        private readonly BattleRenderer _renderer;
        // 由场景按模式注入：只有单机可以停表，联机暂停必须继续跑逻辑。
        private readonly bool _pauseSimOnOpen;

        private Page _page = Page.None;
        private ConfirmAction _confirmAction;
        private bool _settingsDirty;
        private bool _prevMouseLeft;

        private Button _resumeButton;
        private Button _settingsButton;
        private Button _mainMenuButton;
        private Button _quitButton;
        private Button _confirmCancelButton;
        private Button _confirmOkButton;
        private Button _settingsBackButton;
        private Button _debugButton;
        private Button _collisionButton;
        private Slider _bgmSlider;
        private Slider _sfxSlider;

        public bool IsOpen => _page != Page.None;
        public bool ShouldPauseSim => _pauseSimOnOpen && IsOpen;

        private float Scale => _app.Height / 320.0f;

        public PauseLayer(GameApp app, GameplayInputState input, bool pauseSimOnOpen,
                              BattleRenderer renderer)
        {
            _app = app;
            _input = input;
            _pauseSimOnOpen = pauseSimOnOpen;
            _renderer = renderer;
            CreateControls();
        }

        /// <summary>触屏暂停按钮入口：与 ESC / 安卓返回键打开同一菜单。</summary>
        public void Open()
        {
            OpenMenu();
        }

        /// <summary>Esc / 安卓返回键 / 手柄 Start：按 Pause 绑定解析，暂停层优先消费。</summary>
        public bool HandleEvent(InputFrame input)
        {
            if (!_app.Bindings.WasPressed(InputAction.Pause, input)) return false;

            switch (_page)
            {
                case Page.None:
                    OpenMenu();
                    break;
                case Page.Menu:
                    CloseMenu();
                    break;
                default:
                    _page = Page.Menu;
                    break;
            }
            return true;
        }

        public bool HandleUiEvent(InputFrame input)
        {
            if (!IsOpen) return false;

            SyncControlLayout();

            float mx = input.WindowX;
            float my = input.WindowY;
            bool click = input.MouseLeftDown;
            bool held = input.MouseLeft;
            bool released = !held && _prevMouseLeft;

            if (_page == Page.Settings)
            {
                HandleSlider(_bgmSlider, mx, my, click, held);
                HandleSlider(_sfxSlider, mx, my, click, held);
                SyncSettingsFromSliders();
            }

            if (!held)
            {
                if (_settingsDirty)
                {
                    _app.Settings.Save();
                    _settingsDirty = false;
                }
            }

            if (click)
            {
                switch (_page)
                {
                    case Page.Menu:
                        if (ButtonPressed(_resumeButton, mx, my))
                        {
                            _app.Audio.PlayUi(UiSoundKind.Click);
                            CloseMenu();
                        }
                        else if (ButtonPressed(_settingsButton, mx, my))
                        {
                            _app.Audio.PlayUi(UiSoundKind.Click);
                            _page = Page.Settings;
                        }
                        else if (ButtonPressed(_mainMenuButton, mx, my))
                        {
                            _app.Audio.PlayUi(UiSoundKind.Click);
                            ShowConfirm(ConfirmAction.MainMenu);
                        }
                        else if (ButtonPressed(_quitButton, mx, my))
                        {
                            _app.Audio.PlayUi(UiSoundKind.Click);
                            ShowConfirm(ConfirmAction.Quit);
                        }
                        break;

                    case Page.Confirm:
                        if (ButtonPressed(_confirmCancelButton, mx, my))
                        {
                            _app.Audio.PlayUi(UiSoundKind.Click);
                            _page = Page.Menu;
                        }
                        else if (ButtonPressed(_confirmOkButton, mx, my))
                        {
                            _app.Audio.PlayUi(UiSoundKind.Click);
                            if (_confirmAction == ConfirmAction.Quit)
                            {
                                Sloth.Host.quit();
                            }
                            else
                            {
                                SaveSettingsIfDirty();
                                _app.Scenes.RequestTransition(new MainScene(_app));
                            }
                        }
                        break;

                    case Page.Settings:
                        if (ButtonPressed(_debugButton, mx, my))
                        {
                            _app.Audio.PlayUi(UiSoundKind.Click);
                            // 与 F1 共用同一个开关：模板 ctx->show_debug_hud。
                            if (_renderer != null) _renderer.ShowDebugHud = !_renderer.ShowDebugHud;
                            UpdateDebugButtonText();
                        }
                        else if (ButtonPressed(_collisionButton, mx, my))
                        {
                            _app.Audio.PlayUi(UiSoundKind.Switch);
                            _app.Settings.ShowCollision = !_app.Settings.ShowCollision;
                            _app.Settings.Save();
                            UpdateCollisionButtonText();
                        }
                        else if (ButtonPressed(_settingsBackButton, mx, my))
                        {
                            _app.Audio.PlayUi(UiSoundKind.Click);
                            SaveSettingsIfDirty();
                            _page = Page.Menu;
                        }
                        break;
                }
            }

            if (released) ReleaseControls();

            ButtonHover(_resumeButton, mx, my);
            ButtonHover(_settingsButton, mx, my);
            ButtonHover(_mainMenuButton, mx, my);
            ButtonHover(_quitButton, mx, my);
            ButtonHover(_confirmCancelButton, mx, my);
            ButtonHover(_confirmOkButton, mx, my);
            ButtonHover(_settingsBackButton, mx, my);
            ButtonHover(_debugButton, mx, my);
            ButtonHover(_collisionButton, mx, my);

            _prevMouseLeft = held;
            return true;
        }

        private void OpenMenu()
        {
            if (_input != null) _input.ClearAll();
            _page = Page.Menu;
        }

        private void CloseMenu()
        {
            SaveSettingsIfDirty();
            _page = Page.None;
            ReleaseControls();
        }

        private void ShowConfirm(ConfirmAction action)
        {
            if (_input != null) _input.ClearAll();
            _confirmAction = action;
            _page = Page.Confirm;
        }

        private void SaveSettingsIfDirty()
        {
            if (!_settingsDirty) return;
            _app.Settings.Save();
            _settingsDirty = false;
        }

        private void CreateControls()
        {
            _resumeButton = CreateButton(ResumeButton(), "继续", false);
            _settingsButton = CreateButton(SettingsButton(), "设置", false);
            _mainMenuButton = CreateButton(MainMenuButton(), "返回主菜单", false);
            _quitButton = CreateButton(QuitButton(), "退出游戏", true);
            _confirmCancelButton = CreateButton(ConfirmCancelButton(), "取消", false);
            _confirmOkButton = CreateButton(ConfirmOkButton(), "确定", false);
            _settingsBackButton = CreateButton(SettingsBackButton(), "返回", false);
            _debugButton = CreateButton(DebugButton(), DebugText(), false);
            _collisionButton = CreateButton(CollisionButton(), CollisionText(), false);

            _bgmSlider = CreateSlider(SliderRect(0), _app.Settings.BgmVolume);
            _sfxSlider = CreateSlider(SliderRect(1), _app.Settings.SfxVolume);
        }

        private Button CreateButton(UiRect rect, string text, bool danger)
        {
            Button button = Sloth.R2d.Button.Create(_app.R2d,
                (rect.X + rect.W * 0.5f) / _app.Width,
                (rect.Y + rect.H * 0.5f) / _app.Height,
                rect.W / _app.Width,
                rect.H / _app.Height);
            Painter.ApplyTexturedButton(_app, button);
            Sloth.R2d.Button.SetTextx(button, _app.Content.FontBig, text,
                                    (uint)(danger ? UiPalette.CinnabarR : UiPalette.DeepInkR),
                                    (uint)(danger ? UiPalette.CinnabarG : UiPalette.DeepInkG),
                                    (uint)(danger ? UiPalette.CinnabarB : UiPalette.DeepInkB),
                                    255u);
            SyncButton(button, rect);
            return button;
        }

        private Slider CreateSlider(UiRect rect, float initial)
        {
            Slider slider = Sloth.R2d.Slider.Create(_app.R2d,
                rect.X / _app.Width, rect.Y / _app.Height,
                rect.W / _app.Width, rect.H / _app.Height,
                0f, 1f, initial);
            Sloth.R2d.Slider.SetColorU32(slider, 0, Rgba(UiPalette.LineR, UiPalette.LineG, UiPalette.LineB));
            Sloth.R2d.Slider.SetColorU32(slider, 1, Rgba(UiPalette.InkR, UiPalette.InkG, UiPalette.InkB));
            Sloth.R2d.Slider.SetColorU32(slider, 2, Rgba(UiPalette.CardR, UiPalette.CardG, UiPalette.CardB));
            Sloth.R2d.Slider.SetColorU32(slider, 3, Rgba(UiPalette.AccentR, UiPalette.AccentG, UiPalette.AccentB));
            SyncSlider(slider, rect);
            return slider;
        }

        private void SyncControlLayout()
        {
            SyncButton(_resumeButton, ResumeButton());
            SyncButton(_settingsButton, SettingsButton());
            SyncButton(_mainMenuButton, MainMenuButton());
            SyncButton(_quitButton, QuitButton());
            SyncButton(_confirmCancelButton, ConfirmCancelButton());
            SyncButton(_confirmOkButton, ConfirmOkButton());
            SyncButton(_settingsBackButton, SettingsBackButton());
            SyncButton(_debugButton, DebugButton());
            SyncButton(_collisionButton, CollisionButton());
            SyncSlider(_bgmSlider, SliderRect(0));
            SyncSlider(_sfxSlider, SliderRect(1));
        }

        private void SyncButton(Button button, UiRect rect)
        {
            if (button == null) return;
            Sloth.R2d.Button.SetPosition(button, rect.X, rect.Y);
            Sloth.R2d.Button.SetSize(button, rect.W, rect.H);
            Sloth.R2d.Button.SetTextOffset(button, 0f, 0f);
        }

        private static void SyncSlider(Slider slider, UiRect rect)
        {
            if (slider == null) return;
            Sloth.R2d.Slider.SetRect(slider, rect.X, rect.Y, rect.W, rect.H);
        }

        private static bool ButtonPressed(Button button, float mx, float my)
        {
            return button != null && Sloth.R2d.Button.IsPressed(button, mx, my);
        }

        private static void ButtonHover(Button button, float mx, float my)
        {
            if (button != null) Sloth.R2d.Button.IsHovered(button, mx, my);
        }

        private void HandleSlider(Slider slider, float mx, float my, bool click, bool held)
        {
            if (slider == null) return;
            Sloth.R2d.Slider.IsHovered(slider, mx, my);
            if (click) Sloth.R2d.Slider.IsPressed(slider, mx, my);
            if (held) Sloth.R2d.Slider.DragMove(slider, mx, my);
        }

        private void SyncSettingsFromSliders()
        {
            if (_bgmSlider != null)
            {
                float v = Sloth.R2d.Slider.GetValue(_bgmSlider);
                if (Math.Abs(v - _app.Settings.BgmVolume) >= 0.001f)
                {
                    _app.Settings.BgmVolume = v;
                    _app.Audio.SetBgmVolume(v);
                    _settingsDirty = true;
                }
            }

            if (_sfxSlider != null)
            {
                float v = Sloth.R2d.Slider.GetValue(_sfxSlider);
                if (Math.Abs(v - _app.Settings.SfxVolume) >= 0.001f)
                {
                    _app.Settings.SfxVolume = v;
                    _app.Audio.SetSfxVolume(v);
                    _settingsDirty = true;
                }
            }
        }

        private void ReleaseControls()
        {
            ButtonSetPressed(_resumeButton, false);
            ButtonSetPressed(_settingsButton, false);
            ButtonSetPressed(_mainMenuButton, false);
            ButtonSetPressed(_quitButton, false);
            ButtonSetPressed(_confirmCancelButton, false);
            ButtonSetPressed(_confirmOkButton, false);
            ButtonSetPressed(_settingsBackButton, false);
            ButtonSetPressed(_debugButton, false);
            ButtonSetPressed(_collisionButton, false);
            SliderSetPressed(_bgmSlider, false);
            SliderSetPressed(_sfxSlider, false);
        }

        private static void ButtonSetPressed(Button button, bool pressed)
        {
            if (button != null) Sloth.R2d.Button.SetPressed(button, pressed);
        }

        private static void SliderSetPressed(Slider slider, bool pressed)
        {
            if (slider != null) Sloth.R2d.Slider.SetPressed(slider, pressed);
        }

        private static uint Rgba(int r, int g, int b)
        {
            return ((uint)(byte)r << 24) | ((uint)(byte)g << 16) | ((uint)(byte)b << 8) | 255u;
        }

        public void Render()
        {
            if (!IsOpen) return;

            SyncControlLayout();

            float s = Scale;

            // 以下数值全部对齐模板 layers/pause_menu_layer.cpp。
            if (_page == Page.Menu)
            {
                UiRect panel = PanelRect(230f, 268f);
                DrawPanel(panel);
                DrawTextCentered(_app.Content.FontBig, "暂 停",
                                 panel.X + panel.W * 0.5f, panel.Y + 18f * s,
                                 InkR, InkG, InkB);
                Sloth.R2d.Button.Draw(_resumeButton);
                Sloth.R2d.Button.Draw(_settingsButton);
                Sloth.R2d.Button.Draw(_mainMenuButton);
                Sloth.R2d.Button.Draw(_quitButton);
                return;
            }

            if (_page == Page.Confirm)
            {
                UiRect panel = PanelRect(250f, 140f);
                DrawPanel(panel);
                string title = _confirmAction == ConfirmAction.Quit ? "确定退出游戏？" : "确定返回主菜单？";
                string sub = _confirmAction == ConfirmAction.Quit ? "对局进度不会保存" : "当前对局将结束";
                DrawTextCentered(_app.Content.FontBig, title,
                                 panel.X + panel.W * 0.5f, panel.Y + 26f * s,
                                 InkR, InkG, InkB);
                DrawTextCentered(_app.Content.FontBig, sub,
                                 panel.X + panel.W * 0.5f, panel.Y + 56f * s,
                                 90, 90, 98);
                Sloth.R2d.Button.Draw(_confirmCancelButton);
                Sloth.R2d.Button.Draw(_confirmOkButton);
                return;
            }

            if (_page == Page.Settings)
            {
                UiRect panel = PanelRect(300f, 272f);
                DrawPanel(panel);
                DrawTextCentered(_app.Content.FontBig, "设 置",
                                 panel.X + panel.W * 0.5f, panel.Y + 16f * s,
                                 InkR, InkG, InkB);
                DrawText(_app.Content.FontBig, "音乐", panel.X + 22f * s, panel.Y + 64f * s,
                         InkR, InkG, InkB);
                DrawText(_app.Content.FontBig, "音效", panel.X + 22f * s, panel.Y + 112f * s,
                         InkR, InkG, InkB);
                Sloth.R2d.Slider.Draw(_bgmSlider);
                Sloth.R2d.Slider.Draw(_sfxSlider);
                UpdateDebugButtonText();
                UpdateCollisionButtonText();
                Sloth.R2d.Button.Draw(_debugButton);
                Sloth.R2d.Button.Draw(_collisionButton);
                Sloth.R2d.Button.Draw(_settingsBackButton);
            }
        }

        // 模板 draw_panel / ink 色值。
        private const int InkR = 28, InkG = 28, InkB = 32;

        private UiRect PanelRect(float designW, float designH)
        {
            float s = Scale;
            float w = designW * s;
            float h = designH * s;
            return new UiRect((_app.Width - w) * 0.5f, (_app.Height - h) * 0.5f, w, h);
        }

        private UiRect ResumeButton()
        {
            UiRect p = PanelRect(230f, 268f);
            float s = Scale;
            float bw = 190f * s, bh = 40f * s;
            return new UiRect(p.X + (p.W - bw) * 0.5f, p.Y + 66f * s, bw, bh);
        }

        private UiRect SettingsButton()
        {
            UiRect b = ResumeButton();
            float s = Scale;
            return new UiRect(b.X, b.Y + 52f * s, b.W, b.H);
        }

        private UiRect MainMenuButton()
        {
            UiRect b = ResumeButton();
            float s = Scale;
            return new UiRect(b.X, b.Y + 104f * s, b.W, b.H);
        }

        private UiRect QuitButton()
        {
            UiRect b = ResumeButton();
            float s = Scale;
            return new UiRect(b.X, b.Y + 156f * s, b.W, b.H);
        }

        private UiRect ConfirmCancelButton()
        {
            UiRect p = PanelRect(250f, 140f);
            float s = Scale;
            return new UiRect(p.X + 24f * s, p.Y + p.H - 56f * s, 96f * s, 36f * s);
        }

        private UiRect ConfirmOkButton()
        {
            UiRect p = PanelRect(250f, 140f);
            float s = Scale;
            return new UiRect(p.X + p.W - 120f * s, p.Y + p.H - 56f * s, 96f * s, 36f * s);
        }

        private UiRect SliderRect(int index)
        {
            UiRect p = PanelRect(300f, 272f);
            float s = Scale;
            return new UiRect(p.X + 70f * s,
                              p.Y + (index == 0 ? 70f : 118f) * s,
                              p.W - 100f * s, 18f * s);
        }

        private UiRect SettingsBackButton()
        {
            UiRect p = PanelRect(300f, 272f);
            float s = Scale;
            float bw = 100f * s, bh = 34f * s;
            return new UiRect(p.X + (p.W - bw) * 0.5f,
                              p.Y + p.H - bh - 16f * s, bw, bh);
        }

        /// <summary>模板 pause_menu_layer：设置页「调试信息」开关，位于滑块下方。</summary>
        private UiRect DebugButton()
        {
            UiRect p = PanelRect(300f, 272f);
            float s = Scale;
            return new UiRect(p.X + 24f * s, p.Y + 142f * s, p.W - 48f * s, 26f * s);
        }

        /// <summary>设置页「显示碰撞框」开关，紧接在调试信息下方。</summary>
        private UiRect CollisionButton()
        {
            UiRect p = PanelRect(300f, 272f);
            float s = Scale;
            return new UiRect(p.X + 24f * s, p.Y + 172f * s, p.W - 48f * s, 26f * s);
        }

        private string DebugText()
        {
            return _renderer != null && _renderer.ShowDebugHud ? "调试信息：开" : "调试信息：关";
        }

        private string CollisionText()
        {
            return _app.Settings.ShowCollision ? "显示碰撞框：开" : "显示碰撞框：关";
        }

        /// <summary>F1 与按钮都能改开关，每次绘制前同步一次文案。</summary>
        private void UpdateDebugButtonText()
        {
            if (_debugButton == null || _app.Content.FontBig == null) return;
            Sloth.R2d.Button.SetTextx(_debugButton, _app.Content.FontBig, DebugText(),
                                    0u, 0u, 0u, 255u);
        }

        private void UpdateCollisionButtonText()
        {
            if (_collisionButton == null || _app.Content.FontBig == null) return;
            Sloth.R2d.Button.SetTextx(_collisionButton, _app.Content.FontBig, CollisionText(),
                                    0u, 0u, 0u, 255u);
        }

        private void DrawPanel(UiRect r)
        {
            float s = Scale;
            Painter.Fill(_app, r.X - 2f * s, r.Y - 2f * s, r.W + 4f * s, r.H + 4f * s,
                         InkR, InkG, InkB);
            Painter.Fill(_app, r.X, r.Y, r.W, r.H, UiPalette.PaperR, UiPalette.PaperG, UiPalette.PaperB);
        }

        private int TextWidth(Font font, string text)
        {
            if (font == null || string.IsNullOrEmpty(text)) return 0;
            return Sloth.R2d.R2dRenderer.TextMeasureW(_app.R2d, font, text);
        }

        private void DrawText(Font font, string text, float x, float y, int r, int g, int b)
        {
            if (font == null || string.IsNullOrEmpty(text)) return;
            Sloth.R2d.Text.Printx(_app.R2d, font, text,
                                 (uint)r, (uint)g, (uint)b, 255u, x, y);
        }

        private void DrawTextCentered(Font font, string text, float cx, float y, int r, int g, int b)
        {
            DrawText(font, text, cx - TextWidth(font, text) * 0.5f, y, r, g, b);
        }

        public void Destroy()
        {
            SaveSettingsIfDirty();
            _page = Page.None;
            Free(_resumeButton, Sloth.R2d.Button.Destroy);
            Free(_settingsButton, Sloth.R2d.Button.Destroy);
            Free(_mainMenuButton, Sloth.R2d.Button.Destroy);
            Free(_quitButton, Sloth.R2d.Button.Destroy);
            Free(_confirmCancelButton, Sloth.R2d.Button.Destroy);
            Free(_confirmOkButton, Sloth.R2d.Button.Destroy);
            Free(_settingsBackButton, Sloth.R2d.Button.Destroy);
            Free(_debugButton, Sloth.R2d.Button.Destroy);
            Free(_collisionButton, Sloth.R2d.Button.Destroy);
            Free(_bgmSlider, Sloth.R2d.Slider.Destroy);
            Free(_sfxSlider, Sloth.R2d.Slider.Destroy);
            _resumeButton = null;
            _settingsButton = null;
            _mainMenuButton = null;
            _quitButton = null;
            _confirmCancelButton = null;
            _confirmOkButton = null;
            _settingsBackButton = null;
            _debugButton = null;
            _collisionButton = null;
            _bgmSlider = null;
            _sfxSlider = null;
            if (_input != null) _input.ClearAll();
        }

        private static void Free<T>(T obj, Action<T> destroy)
        {
            if (obj == null) return;
            GC.SuppressFinalize(obj);
            destroy(obj);
        }
    }
}
