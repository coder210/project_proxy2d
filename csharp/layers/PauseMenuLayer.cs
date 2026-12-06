using System;
using System.Text;
using Joy.Api;
using JoyGame.Config;
using JoyGame.Runtime;
using JoyGame.Scenes;

namespace JoyGame.Layers
{
    /// <summary>
    /// 模板 layers/pause_menu_layer.cpp 的 C# 层移植：
    /// 继续 / 设置 / 返回主菜单 / 退出，设置页含音乐与音效滑块。
    /// 模板依赖引擎 button/slider，这里用 Painter + InputSnapshot 同几何自绘。
    /// </summary>
    internal sealed class PauseMenuLayer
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

            public bool Contains(float x, float y)
            {
                return Bindings.Collision2dCheckPointRectangle(x, y, X, Y, W, H);
            }
        }

        private readonly GameHost _app;
        private readonly GameplayInputState _input;
        private readonly bool _singlePlayer;

        private Page _page = Page.None;
        private ConfirmAction _confirmAction;
        private bool _settingsDirty;
        private bool _draggingBgm;
        private bool _draggingSfx;

        public bool IsOpen => _page != Page.None;
        public bool ShouldPauseSim => _singlePlayer && IsOpen;

        private float Scale => _app.Height / 320.0f;

        public PauseMenuLayer(GameHost app, GameplayInputState input)
        {
            _app = app;
            _input = input;
            _singlePlayer = app.Mode == GameModeKind.Single;
        }

        /// <summary>触屏暂停按钮入口：与 ESC / 安卓返回键打开同一菜单。</summary>
        public void Open()
        {
            OpenMenu();
        }

        /// <summary>ESC / 安卓返回键：暂停层优先消费，返回 true 表示模态吞掉。</summary>
        public bool HandleEvent(InputSnapshot input)
        {
            if (!input.GetKeyDown(Scancodes.Escape) && !input.GetKeyDown(Scancodes.AcBack))
                return false;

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

        public bool HandleUiEvent(InputSnapshot input)
        {
            if (!IsOpen) return false;

            float mx = input.MouseX;
            float my = input.MouseY;
            bool click = input.MouseLeftDown;
            bool held = input.MouseLeft;

            if (!held)
            {
                _draggingBgm = false;
                _draggingSfx = false;
                if (_settingsDirty)
                {
                    _app.Settings.Save();
                    _settingsDirty = false;
                }
            }

            if (_page == Page.Settings && held)
            {
                UiRect bgm = SliderRect(0);
                UiRect sfx = SliderRect(1);
                if (click)
                {
                    if (bgm.Contains(mx, my)) _draggingBgm = true;
                    else if (sfx.Contains(mx, my)) _draggingSfx = true;
                }
                if (_draggingBgm) SetSlider(bgm, mx, true);
                if (_draggingSfx) SetSlider(sfx, mx, false);
            }

            if (click)
            {
                switch (_page)
                {
                    case Page.Menu:
                        if (ResumeButton().Contains(mx, my))
                        {
                            _app.Audio.PlayUi(UiSoundKind.Click);
                            CloseMenu();
                        }
                        else if (SettingsButton().Contains(mx, my))
                        {
                            _app.Audio.PlayUi(UiSoundKind.Click);
                            _page = Page.Settings;
                        }
                        else if (MainMenuButton().Contains(mx, my))
                        {
                            _app.Audio.PlayUi(UiSoundKind.Click);
                            ShowConfirm(ConfirmAction.MainMenu);
                        }
                        else if (QuitButton().Contains(mx, my))
                        {
                            _app.Audio.PlayUi(UiSoundKind.Click);
                            ShowConfirm(ConfirmAction.Quit);
                        }
                        break;

                    case Page.Confirm:
                        UiRect cancel = ConfirmCancelButton();
                        UiRect ok = ConfirmOkButton();
                        if (cancel.Contains(mx, my))
                        {
                            _app.Audio.PlayUi(UiSoundKind.Click);
                            _page = Page.Menu;
                        }
                        else if (ok.Contains(mx, my))
                        {
                            _app.Audio.PlayUi(UiSoundKind.Click);
                            if (_confirmAction == ConfirmAction.Quit)
                            {
                                Joy.Host.quit();
                            }
                            else
                            {
                                SaveSettingsIfDirty();
                                _app.Scenes.RequestTransition(new MainScene(_app));
                            }
                        }
                        break;

                    case Page.Settings:
                        if (SettingsBackButton().Contains(mx, my))
                        {
                            _app.Audio.PlayUi(UiSoundKind.Click);
                            SaveSettingsIfDirty();
                            _page = Page.Menu;
                        }
                        break;
                }
            }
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
            _draggingBgm = false;
            _draggingSfx = false;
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

        private void SetSlider(UiRect rect, float mx, bool bgm)
        {
            float v = (mx - rect.X) / rect.W;
            if (v < 0f) v = 0f;
            if (v > 1f) v = 1f;
            if (bgm)
            {
                if (Math.Abs(v - _app.Settings.BgmVolume) < 0.001f) return;
                _app.Settings.BgmVolume = v;
                _app.Audio.SetBgmVolume(v);
            }
            else
            {
                if (Math.Abs(v - _app.Settings.SfxVolume) < 0.001f) return;
                _app.Settings.SfxVolume = v;
                _app.Audio.SetSfxVolume(v);
            }
            _settingsDirty = true;
        }

        public void Render()
        {
            if (!IsOpen) return;

            float s = Scale;

            // 以下数值全部对齐模板 layers/pause_menu_layer.cpp。
            if (_page == Page.Menu)
            {
                UiRect panel = PanelRect(230f, 268f);
                DrawPanel(panel);
                DrawTextCentered(_app.Assets.FontBig, "暂 停",
                                 panel.X + panel.W * 0.5f, panel.Y + 18f * s,
                                 InkR, InkG, InkB);
                DrawButton(ResumeButton(), "继续", false);
                DrawButton(SettingsButton(), "设置", false);
                DrawButton(MainMenuButton(), "返回主菜单", false);
                DrawButton(QuitButton(), "退出游戏", true);
                return;
            }

            if (_page == Page.Confirm)
            {
                UiRect panel = PanelRect(250f, 140f);
                DrawPanel(panel);
                string title = _confirmAction == ConfirmAction.Quit ? "确定退出游戏？" : "确定返回主菜单？";
                string sub = _confirmAction == ConfirmAction.Quit ? "对局进度不会保存" : "当前对局将结束";
                DrawTextCentered(_app.Assets.FontBig, title,
                                 panel.X + panel.W * 0.5f, panel.Y + 26f * s,
                                 InkR, InkG, InkB);
                DrawTextCentered(_app.Assets.FontBig, sub,
                                 panel.X + panel.W * 0.5f, panel.Y + 56f * s,
                                 90, 90, 98);
                DrawButton(ConfirmCancelButton(), "取消", false);
                DrawButton(ConfirmOkButton(), "确定", false);
                return;
            }

            if (_page == Page.Settings)
            {
                UiRect panel = PanelRect(300f, 230f);
                DrawPanel(panel);
                DrawTextCentered(_app.Assets.FontBig, "设 置",
                                 panel.X + panel.W * 0.5f, panel.Y + 16f * s,
                                 InkR, InkG, InkB);
                DrawText(_app.Assets.FontBig, "音乐", panel.X + 22f * s, panel.Y + 64f * s,
                         InkR, InkG, InkB);
                DrawText(_app.Assets.FontBig, "音效", panel.X + 22f * s, panel.Y + 112f * s,
                         InkR, InkG, InkB);
                DrawSlider(SliderRect(0), _app.Settings.BgmVolume, _draggingBgm);
                DrawSlider(SliderRect(1), _app.Settings.SfxVolume, _draggingSfx);
                DrawButton(SettingsBackButton(), "返回", false);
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
            UiRect p = PanelRect(300f, 230f);
            float s = Scale;
            return new UiRect(p.X + 70f * s,
                              p.Y + (index == 0 ? 70f : 118f) * s,
                              p.W - 100f * s, 18f * s);
        }

        private UiRect SettingsBackButton()
        {
            UiRect p = PanelRect(300f, 230f);
            float s = Scale;
            float bw = 100f * s, bh = 34f * s;
            return new UiRect(p.X + (p.W - bw) * 0.5f,
                              p.Y + p.H - bh - 16f * s, bw, bh);
        }

        private void DrawPanel(UiRect r)
        {
            float s = Scale;
            Painter.Fill(_app, r.X - 2f * s, r.Y - 2f * s, r.W + 4f * s, r.H + 4f * s,
                         InkR, InkG, InkB);
            Painter.Fill(_app, r.X, r.Y, r.W, r.H, 248, 246, 240);
        }

        private void DrawButton(UiRect r, string text, bool danger)
        {
            float mx = _app.Input.MouseX;
            float my = _app.Input.MouseY;
            bool hover = r.Contains(mx, my);
            bool down = hover && _app.Input.MouseLeft;
            int cr = down ? UiPalette.ButtonPressedR : (hover ? UiPalette.ButtonHoverR : 255);
            int cg = down ? UiPalette.ButtonPressedG : (hover ? UiPalette.ButtonHoverG : 255);
            int cb = down ? UiPalette.ButtonPressedB : (hover ? UiPalette.ButtonHoverB : 255);
            Painter.Fill(_app, r.X, r.Y, r.W, r.H, cr, cg, cb);
            // 引擎 button_draw：1px 外框 + 内缩 1px 再描一圈（约 2px 黑框）。
            Painter.Stroke(_app, r.X, r.Y, r.W, r.H, 0, 0, 0);
            Painter.Stroke(_app, r.X + 1f, r.Y + 1f, r.W - 2f, r.H - 2f, 0, 0, 0);
            Painter.TextCenter(_app, text, r.X + r.W * 0.5f, r.Y + r.H * 0.5f + 2f * Scale,
                               big: true,
                               r: danger ? 170 : 0,
                               g: danger ? 40 : 0,
                               b: danger ? 40 : 0);
        }

        private void DrawSlider(UiRect r, float value, bool dragging)
        {
            float s = Scale;
            float ratio = Clamp(value, 0f, 1f);
            float trackH = Math.Max(4f * s, r.H * 0.32f);
            float ty = r.Y + (r.H - trackH) * 0.5f;
            Painter.Fill(_app, r.X, ty, r.W, trackH,
                         UiPalette.LineR, UiPalette.LineG, UiPalette.LineB);
            Painter.Fill(_app, r.X, ty, r.W * ratio, trackH,
                         UiPalette.InkR, UiPalette.InkG, UiPalette.InkB);

            float thumbW = r.H;
            float tx = r.X + r.W * ratio - thumbW * 0.5f;
            if (tx < r.X) tx = r.X;
            else if (tx > r.X + r.W - thumbW) tx = r.X + r.W - thumbW;
            Painter.Fill(_app, tx, r.Y, thumbW, r.H,
                         UiPalette.CardR, UiPalette.CardG, UiPalette.CardB);
            Painter.Stroke(_app, tx, r.Y, thumbW, r.H,
                           dragging ? UiPalette.AccentR : UiPalette.InkR,
                           dragging ? UiPalette.AccentG : UiPalette.InkG,
                           dragging ? UiPalette.AccentB : UiPalette.InkB);
        }

        private static float Clamp(float v, float lo, float hi)
        {
            return v < lo ? lo : (v > hi ? hi : v);
        }

        private int TextWidth(Font font, string text)
        {
            if (font == null || string.IsNullOrEmpty(text)) return 0;
            return Bindings.JoyR2dTextMeasureW(_app.R2d, font, text);
        }

        private void DrawText(Font font, string text, float x, float y, int r, int g, int b)
        {
            if (font == null || string.IsNullOrEmpty(text)) return;
            Bindings.JtextPrintx(_app.R2d, font, text,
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
            _draggingBgm = false;
            _draggingSfx = false;
            if (_input != null) _input.ClearAll();
        }
    }
}
