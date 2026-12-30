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

namespace ProjectProxy2D.Layers
{
    /// <summary>
    /// 模板 layers/pause_menu_layer.cpp 的 C# 层移植：
    /// 继续 / 设置 / 返回主菜单 / 退出，设置页含音乐与音效滑块。
    /// 按钮使用引擎 r2d 控件，滑块复用 UiVolumeSlider（与声音设置页一致），
    /// 面板、标题与标签仍由 Painter 绘制。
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
        private UiVolumeSlider _bgmSlider;
        private UiVolumeSlider _sfxSlider;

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
                HandleSliders(input, click, held, released);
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

            _bgmSlider = new UiVolumeSlider(_app, _app.Settings.BgmVolume);
            _sfxSlider = new UiVolumeSlider(_app, _app.Settings.SfxVolume);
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
        }

        private void SyncButton(Button button, UiRect rect)
        {
            if (button == null) return;
            Sloth.R2d.Button.SetPosition(button, rect.X, rect.Y);
            Sloth.R2d.Button.SetSize(button, rect.W, rect.H);
            Sloth.R2d.Button.SetTextOffset(button, 0f, 0f);
        }

        private static bool ButtonPressed(Button button, float mx, float my)
        {
            return button != null && Sloth.R2d.Button.IsPressed(button, mx, my);
        }

        private static void ButtonHover(Button button, float mx, float my)
        {
            if (button != null) Sloth.R2d.Button.IsHovered(button, mx, my);
        }

        private void HandleSliders(InputFrame input, bool click, bool held, bool released)
        {
            float mx = input.MouseX;
            float my = input.MouseY;
            float s = Scale;

            UiRect bgm = SliderRect(0);
            UiRect sfx = SliderRect(1);
            _bgmSlider.UpdateHover(bgm.X, bgm.Y, bgm.W, bgm.H, mx, my, s);
            _sfxSlider.UpdateHover(sfx.X, sfx.Y, sfx.W, sfx.H, mx, my, s);

            if (click)
            {
                if (_bgmSlider.IsHovered) { _bgmSlider.OnPress(bgm.X, bgm.W, mx, s); _sfxSlider.SetPressed(false); }
                else if (_sfxSlider.IsHovered) { _sfxSlider.OnPress(sfx.X, sfx.W, mx, s); _bgmSlider.SetPressed(false); }
            }
            else if (held)
            {
                if (_bgmSlider.IsDragging) _bgmSlider.OnDrag(bgm.X, bgm.W, mx, s);
                if (_sfxSlider.IsDragging) _sfxSlider.OnDrag(sfx.X, sfx.W, mx, s);
            }
            if (released)
            {
                _bgmSlider.SetPressed(false);
                _sfxSlider.SetPressed(false);
            }
        }

        private void SyncSettingsFromSliders()
        {
            if (_bgmSlider != null)
            {
                float v = _bgmSlider.Value;
                if (Math.Abs(v - _app.Settings.BgmVolume) >= 0.001f)
                {
                    _app.Settings.BgmVolume = v;
                    _app.Audio.SetBgmVolume(v);
                    _settingsDirty = true;
                }
            }

            if (_sfxSlider != null)
            {
                float v = _sfxSlider.Value;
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
            _bgmSlider?.SetPressed(false);
            _sfxSlider?.SetPressed(false);
        }

        private static void ButtonSetPressed(Button button, bool pressed)
        {
            if (button != null) Sloth.R2d.Button.SetPressed(button, pressed);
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
                UiRect panel = PanelRect(SettingsPanelW, SettingsPanelH);
                DrawPanel(panel);
                DrawTextCentered(_app.Content.FontBig, "设 置",
                                 panel.X + panel.W * 0.5f, panel.Y + 16f * s,
                                 InkR, InkG, InkB);
                DrawText(_app.Content.FontBig, "音乐",
                         panel.X + SettingsPadX * s, panel.Y + SettingsRowLabelY0 * s,
                         InkR, InkG, InkB);
                DrawText(_app.Content.FontBig, "音效",
                         panel.X + SettingsPadX * s, panel.Y + SettingsRowLabelY1 * s,
                         InkR, InkG, InkB);
                UiRect bgm = SliderRect(0);
                UiRect sfx = SliderRect(1);
                _bgmSlider.Draw(bgm.X, bgm.Y, bgm.W, bgm.H);
                _sfxSlider.Draw(sfx.X, sfx.Y, sfx.W, sfx.H);
                UpdateDebugButtonText();
                UpdateCollisionButtonText();
                Sloth.R2d.Button.Draw(_debugButton);
                Sloth.R2d.Button.Draw(_collisionButton);
                Sloth.R2d.Button.Draw(_settingsBackButton);
            }
        }

        // 模板 draw_panel / ink 色值。
        private const int InkR = 28, InkG = 28, InkB = 32;

        // 设置页统一栅格（设计稿 480×320 口径）：面板 300×272，内容左右各留 24。
        // 标签左缘 24、轨道/按钮右缘 276 对齐到同两条竖线；纵向按均匀节奏排布。
        private const float SettingsPanelW = 300f;
        private const float SettingsPanelH = 272f;
        private const float SettingsPadX = 24f;
        private const float SettingsTrackLeft = 84f;   // 标签(24..72) 后留 12 间距
        private const float SettingsTrackCenter0 = 74f; // 音乐行中心
        private const float SettingsTrackCenter1 = 118f;// 音效行中心
        private const float SettingsRowLabelY0 = 62f;   // FontBig 24 高，中心与轨道 74 对齐
        private const float SettingsRowLabelY1 = 106f;  // 中心与轨道 118 对齐
        private const float SettingsDebugY = 142f;
        private const float SettingsCollisionY = 182f;
        private const float SettingsSwitchH = 30f;
        private const float SettingsBackH = 30f;
        private const float SettingsBackBottomGap = 16f;

        private UiRect PanelRect(float designW, float designH) =>
            PanelRect(_app, designW, designH);

        private static UiRect PanelRect(GameApp app, float designW, float designH)
        {
            float s = app.Height / 320.0f;
            float w = designW * s;
            float h = designH * s;
            return new UiRect((app.Width - w) * 0.5f, (app.Height - h) * 0.5f, w, h);
        }

        private UiRect ResumeButton() => ResumeButton(_app);

        private static UiRect ResumeButton(GameApp app)
        {
            UiRect p = PanelRect(app, 230f, 268f);
            float s = app.Height / 320.0f;
            float bw = 190f * s, bh = 40f * s;
            return new UiRect(p.X + (p.W - bw) * 0.5f, p.Y + 66f * s, bw, bh);
        }

        private UiRect SettingsButton()
        {
            SettingsButton(_app, out float x, out float y, out float w, out float h);
            return new UiRect(x, y, w, h);
        }

        internal static void SettingsButton(GameApp app,
                                            out float x, out float y, out float w, out float h)
        {
            UiRect b = ResumeButton(app);
            float s = app.Height / 320.0f;
            x = b.X; y = b.Y + 52f * s; w = b.W; h = b.H;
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

        /// <summary>设置页音量滑条轨道：与「音乐/音效」标签（y=64/112、FontBig 约 24 高）垂直居中对齐。</summary>
        private UiRect SliderRect(int index)
        {
            SliderRect(_app, index, out float x, out float y, out float w, out float h);
            return new UiRect(x, y, w, h);
        }

        internal static void SliderRect(GameApp app, int index,
                                        out float x, out float y, out float w, out float h)
        {
            UiRect p = PanelRect(app, SettingsPanelW, SettingsPanelH);
            float s = app.Height / 320.0f;
            h = UiVolumeSlider.TrackH * s;
            float centerY = p.Y + (index == 0 ? SettingsTrackCenter0 : SettingsTrackCenter1) * s;
            x = p.X + SettingsTrackLeft * s;
            y = centerY - h * 0.5f;
            w = p.W - (SettingsTrackLeft + SettingsPadX) * s;
        }

        private UiRect SettingsBackButton()
        {
            UiRect p = PanelRect(SettingsPanelW, SettingsPanelH);
            float s = Scale;
            float bw = 100f * s, bh = SettingsBackH * s;
            return new UiRect(p.X + (p.W - bw) * 0.5f,
                              p.Y + p.H - bh - SettingsBackBottomGap * s, bw, bh);
        }

        /// <summary>模板 pause_menu_layer：设置页「调试信息」开关，位于滑块下方。</summary>
        private UiRect DebugButton()
        {
            UiRect p = PanelRect(SettingsPanelW, SettingsPanelH);
            float s = Scale;
            return new UiRect(p.X + SettingsPadX * s, p.Y + SettingsDebugY * s,
                              p.W - 2f * SettingsPadX * s, SettingsSwitchH * s);
        }

        /// <summary>设置页「显示碰撞框」开关，紧接在调试信息下方。</summary>
        private UiRect CollisionButton()
        {
            UiRect p = PanelRect(SettingsPanelW, SettingsPanelH);
            float s = Scale;
            return new UiRect(p.X + SettingsPadX * s, p.Y + SettingsCollisionY * s,
                              p.W - 2f * SettingsPadX * s, SettingsSwitchH * s);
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
            _bgmSlider = null;
            _sfxSlider = null;
            _resumeButton = null;
            _settingsButton = null;
            _mainMenuButton = null;
            _quitButton = null;
            _confirmCancelButton = null;
            _confirmOkButton = null;
            _settingsBackButton = null;
            _debugButton = null;
            _collisionButton = null;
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
