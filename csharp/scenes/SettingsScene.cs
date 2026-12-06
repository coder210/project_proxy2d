using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Joy.Api;
using JoyGame.Config;
using JoyGame.Runtime;

namespace JoyGame.Scenes
{
    /// <summary>
    /// 模板 scenes/settings_scene.cpp 的 C# 移植。
    /// 六行两列栅格：服务器IP / 端口 / 音乐 / 音效 / 全屏 / 显示碰撞框 + 返回按钮。
    /// 控件走引擎 r2d 控件绑定；sync_settings 每帧调用，变化即写 settings.cfg。
    /// 模板的 BGM 试听未实现（本项目资源里没有 audio/bgm.wav）。
    /// </summary>
    internal sealed class SettingsScene : Scene
    {
        public const int SettingsEvent = 0x4;
        public const int SettingsBack = 1;

        private ComboboxInput _ipCombo;
        private Inputbox _portInput;
        private Slider _bgmSlider;
        private Slider _sfxSlider;
        private float _bgmX, _bgmY, _bgmW, _bgmH;
        private float _sfxX, _sfxY, _sfxW, _sfxH;
        private bool _bgmHover;
        private bool _sfxHover;
        private Checkbox _fullscreenCb;
        private Checkbox _collisionCb;
        private Button _backButton;

        private readonly string[] _ipItems = new string[8];
        private int _ipItemCount;

        private bool _ipFocused;
        private bool _portFocused;
        private bool _prevMouseLeft;
        private float _ipX, _ipY, _ipW, _ipH;

        public SettingsScene(GameHost app) : base(app, "Settings") { }

        private float Scale => App.Height / 320.0f;

        private void Cell(int row, int col, out float x, out float y, out float w, out float h)
        {
            float s = Scale;
            float labelX = 32.0f * s;
            float fieldX = 176.0f * s;
            float labelW = 128.0f * s;
            float fieldW = 272.0f * s;
            float pad = 8.0f * s;

            if (col == 0)
            {
                x = App.UiOffsetX + labelX + pad;
                w = labelW - 2.0f * pad;
            }
            else
            {
                x = App.UiOffsetX + fieldX + pad;
                w = fieldW - 2.0f * pad;
            }
            y = 32.0f * s + row * 40.0f * s + pad;
            h = 24.0f * s;
        }

        public override void Load()
        {
            Joy.Host.log("[settings scene] start...");

            Font font24 = App.Assets.FontBig;    // 模板 GetSimheiFont24() = 24px
            Cell(0, 1, out _ipX, out _ipY, out _ipW, out _ipH);

            _ipCombo = Bindings.ComboboxInputCreate(App.R2d,
                _ipX / App.Width, _ipY / App.Height, _ipW / App.Width, _ipH / App.Height,
                font24, 64);
            Bindings.ComboboxInputSetText(_ipCombo, App.Settings.ServerIp);

            _ipItemCount = LocalIps(_ipItems, _ipItems.Length);
            for (int i = 0; i < _ipItemCount; i++)
                Bindings.ComboboxInputAddItem(_ipCombo, _ipItems[i]);

            Cell(1, 1, out float px, out float py, out float pw, out float ph);
            _portInput = Bindings.InputboxCreate(App.R2d,
                px / App.Width, py / App.Height, pw / App.Width, ph / App.Height, font24);
            Bindings.InputboxSetText(_portInput, App.Settings.ServerPort.ToString(CultureInfo.InvariantCulture));

            Cell(2, 1, out float bx, out float by, out float bw, out float bh);
            _bgmX = bx; _bgmY = by; _bgmW = bw; _bgmH = bh;
            _bgmSlider = Bindings.SliderCreate(App.R2d,
                bx / App.Width, by / App.Height, bw / App.Width, bh / App.Height,
                0.0f, 1.0f, App.Settings.BgmVolume);

            Cell(3, 1, out bx, out by, out bw, out bh);
            _sfxX = bx; _sfxY = by; _sfxW = bw; _sfxH = bh;
            _sfxSlider = Bindings.SliderCreate(App.R2d,
                bx / App.Width, by / App.Height, bw / App.Width, bh / App.Height,
                0.0f, 1.0f, App.Settings.SfxVolume);

            Cell(4, 1, out float fx, out float fy, out float fw, out _);
            _fullscreenCb = Bindings.CheckboxCreate(fx / App.Width, fy / App.Height,
                (20.0f * Scale) / App.Width, "全屏");
            Bindings.CheckboxSetR2d(_fullscreenCb, App.R2d);
            Bindings.CheckboxSetColors(_fullscreenCb,
                UiPalette.LineR, UiPalette.LineG, UiPalette.LineB, 255,
                UiPalette.InkR, UiPalette.InkG, UiPalette.InkB, 255,
                UiPalette.CardR, UiPalette.CardG, UiPalette.CardB, 255);
            Bindings.JoyR2dCheckboxSetStateInt(_fullscreenCb, App.Settings.Fullscreen ? 1 : 0);

            Cell(5, 1, out fx, out fy, out fw, out _);
            _collisionCb = Bindings.CheckboxCreate(fx / App.Width, fy / App.Height,
                (20.0f * Scale) / App.Width, "显示碰撞框");
            Bindings.CheckboxSetR2d(_collisionCb, App.R2d);
            Bindings.CheckboxSetColors(_collisionCb,
                UiPalette.LineR, UiPalette.LineG, UiPalette.LineB, 255,
                UiPalette.InkR, UiPalette.InkG, UiPalette.InkB, 255,
                UiPalette.CardR, UiPalette.CardG, UiPalette.CardB, 255);
            Bindings.JoyR2dCheckboxSetStateInt(_collisionCb, App.Settings.ShowCollision ? 1 : 0);

            // 模板 settings_scene.cpp：底部居中 100x36，三态同为纯白（applyFlatButton）。
            _backButton = Bindings.ButtonCreate(App.R2d,
                (App.Width * 0.5f) / App.Width, (288.0f * Scale) / App.Height,
                (100.0f * Scale) / App.Width, (36.0f * Scale) / App.Height);
            Bindings.ButtonSetNormalColor(_backButton, 255, 255, 255, 255);
            Bindings.ButtonSetHoverColor(_backButton, 255, 255, 255, 255);
            Bindings.ButtonSetPressedColor(_backButton, 255, 255, 255, 255);
            Bindings.ButtonSetTextOffset(_backButton, 0, 3.0f);
            Bindings.ButtonSetTextx(_backButton, font24, "返回", 0, 0, 0, 255);

            // 模板 settings_scene：进设置页用独立设备循环试听 BGM，滑块可实时听到音乐音量。
            App.Audio.StartPreviewBgm();
        }

        public override void Update(float dt)
        {
            InputSnapshot input = App.Input;
            float mx = input.WindowX;
            float my = input.WindowY;
            bool click = input.MouseLeftDown;
            bool held = input.MouseLeft;
            bool released = !held && _prevMouseLeft;

            bool ipConsumed = HandleIpInput(input, mx, my, click);
            bool uiClick = click && !ipConsumed;
            HandlePortInput(input, mx, my, uiClick);
            HandleSlider(_bgmSlider, mx, my, uiClick, held, released);
            HandleSlider(_sfxSlider, mx, my, uiClick, held, released);

            if (uiClick)
            {
                bool fs = Bindings.CheckboxIsPressed(_fullscreenCb, mx, my);
                bool col = Bindings.CheckboxIsPressed(_collisionCb, mx, my);
                if (fs || col) { /* sync_settings 在末尾写回 */ }

                if (Bindings.ButtonIsPressed(_backButton, mx, my))
                {
                    App.Audio.PlayUi(UiSoundKind.Click);
                    App.Scenes.PostUserEvent(SettingsEvent, SettingsBack);
                }
            }
            if (released)
            {
                Bindings.ButtonSetPressed(_backButton, false);
                Bindings.SliderSetPressed(_bgmSlider, false);
                Bindings.SliderSetPressed(_sfxSlider, false);
            }
            Bindings.ButtonIsHovered(_backButton, mx, my);

            if (input.GetKeyDown(Scancodes.Escape))
                App.Scenes.Change(new MainScene(App));

            _prevMouseLeft = held;
            SyncSettings();
        }

        /// <summary>返回本次点击是否被 IP 下拉框消费（选项点击不应穿透到下方控件）。</summary>
        private bool HandleIpInput(InputSnapshot input, float mx, float my, bool click)
        {
            bool inRect = Bindings.Collision2dCheckPointRectangle(input.MouseX, input.MouseY, _ipX, _ipY, _ipW, _ipH);
            // 软键盘平台：点右侧箭头才展开候选列表（否则键盘会盖住列表），
            // 点文字区域直接进入编辑。桌面保持原行为：点一下就展开列表。
            // 箭头宽度按 joy 的换算：20 * 逻辑宽/480（宽屏下比设计稿更宽）。
            bool inArrow = input.SoftKeyboard && inRect &&
                           input.MouseX >= _ipX + _ipW - 20.0f * (App.Width / 480.0f);
            if (click)
            {
                // 点到 IP 字段就把端口的焦点让出来，否则两个框会同时接收输入。
                if (inRect && _portFocused)
                {
                    Bindings.InputboxBlur(_portInput);
                    _portFocused = false;
                }
                if (Bindings.ComboboxInputIsOpen(_ipCombo))
                {
                    // 先命中下拉项：选项绘制在输入框下方，不能按 inRect 关掉列表。
                    int idx = Bindings.ComboboxInputHitItem(_ipCombo, mx, my);
                    if (idx >= 0 && idx < _ipItemCount)
                    {
                        Bindings.ComboboxInputSetText(_ipCombo, _ipItems[idx]);
                        Bindings.ComboboxInputSetOpen(_ipCombo, false);
                        _ipFocused = true;
                        return true;
                    }
                    // 再点输入框本身表示收起；点其它地方也收起并失焦。
                    _ipFocused = inRect && !inArrow;
                    Bindings.ComboboxInputSetOpen(_ipCombo, false);
                    if (_ipFocused) input.ShowSoftKeyboard();
                    else input.HideSoftKeyboard();
                    return inRect;
                }
                if (inArrow)
                {
                    // 展开候选：先收键盘，否则列表被输入法挡住。
                    _ipFocused = false;
                    input.HideSoftKeyboard();
                    Bindings.ComboboxInputSetOpen(_ipCombo, true);
                    return true;
                }
                if (inRect)
                {
                    _ipFocused = true;
                    input.ShowSoftKeyboard();
                    // 桌面没有软键盘，保留"点输入框即展开候选"的旧交互。
                    if (!input.SoftKeyboard) Bindings.ComboboxInputSetOpen(_ipCombo, true);
                    return true;
                }
                _ipFocused = false;
                input.HideSoftKeyboard();
                return false;
            }
            if (!_ipFocused) return false;

            string text = GetText(_ipCombo, true);
            if (input.GetKeyWasPressed(Scancodes.Backspace) && text.Length > 0)
                text = text.Substring(0, text.Length - 1);

            string typed = input.TakeTypedText();
            if (typed.Length > 0)
            {
                // IME/软键盘提交的文字：只保留数字与第一个小数点。
                for (int i = 0; i < typed.Length && text.Length < 15; i++)
                {
                    char ch = typed[i];
                    if ((ch >= '0' && ch <= '9') || (ch == '.' && !text.Contains(".")))
                        text += ch;
                }
            }
            else
            {
                int digit = DigitOf(input);
                if (digit >= 0 && text.Length < 15) text += (char)('0' + digit);
                else if (input.GetKeyWasPressed(Scancodes.Period) && text.Length < 15 && !text.Contains(".")) text += ".";
            }
            Bindings.ComboboxInputSetText(_ipCombo, text);
            return false;
        }

        private void HandlePortInput(InputSnapshot input, float mx, float my, bool click)
        {
            if (click)
            {
                if (Bindings.InputboxIsPressed(_portInput, mx, my))
                {
                    if (!_portFocused) input.ShowSoftKeyboard();
                    _portFocused = true;
                }
                else
                {
                    Bindings.InputboxDefocus(_portInput);
                    if (_portFocused) input.HideSoftKeyboard();
                    _portFocused = false;
                }
            }
            if (!_portFocused) return;

            if (input.GetKeyWasPressed(Scancodes.Backspace)) Bindings.InputboxBackspace(_portInput);

            string typed = input.TakeTypedText();
            if (typed.Length > 0)
            {
                StringBuilder digits = new StringBuilder(typed.Length);
                for (int i = 0; i < typed.Length; i++)
                    if (typed[i] >= '0' && typed[i] <= '9') digits.Append(typed[i]);
                if (digits.Length > 0) Bindings.InputboxInsert(_portInput, digits.ToString());
            }
            else
            {
                int digit = DigitOf(input);
                if (digit >= 0)
                {
                    string s = ((char)('0' + digit)).ToString();
                    Bindings.InputboxInsert(_portInput, s);
                }
            }
        }

        private void HandleSlider(Slider slider, float mx, float my, bool click, bool held, bool released)
        {
            bool hover = Bindings.SliderIsHovered(slider, mx, my);
            if (slider == _bgmSlider) _bgmHover = hover;
            else if (slider == _sfxSlider) _sfxHover = hover;
            if (click) Bindings.SliderIsPressed(slider, mx, my);
            if (held) Bindings.SliderDragMove(slider, mx, my);
            if (released) Bindings.SliderSetPressed(slider, false);
        }

        private static int DigitOf(InputSnapshot input)
        {
            for (int d = 0; d < 10; d++)
                if (input.GetKeyWasPressed(Scancodes.DigitKey(d))) return d;
            return -1;
        }

        // 控件内部存的是 UTF-8 字节，必须按 UTF-8 整体解码（逐字节 (char) 会破坏多字节字符）
        private static string GetText(ComboboxInput ci, bool ip)
        {
            return Bindings.ComboboxInputGetText(ci) ?? string.Empty;
        }

        private static string GetText(Inputbox ti)
        {
            return Bindings.InputboxGetText(ti) ?? string.Empty;
        }

        private static int LocalIps(string[] outItems, int max)
        {
            int n = 0;
            try
            {
                foreach (IPAddress addr in Dns.GetHostAddresses(Dns.GetHostName()))
                {
                    if (addr.AddressFamily != AddressFamily.InterNetwork || n >= max) continue;
                    outItems[n++] = addr.ToString();
                }
            }
            catch (Exception ex)
            {
                Joy.Host.log("[settings] local ip lookup failed: " + ex.Message);
            }
            if (n == 0) { outItems[0] = "127.0.0.1"; n = 1; }
            return n;
        }

        /// <summary>模板 settings_scene.cpp::sync_settings：逐项比较，变化即写盘。</summary>
        private void SyncSettings()
        {
            SettingsStore s = App.Settings;
            bool changed = false;

            string ip = GetText(_ipCombo, true);
            if (ip != s.ServerIp) { s.ServerIp = ip; changed = true; }

            string portText = GetText(_portInput);
            if (int.TryParse(portText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int port) &&
                port != s.ServerPort) { s.ServerPort = port; changed = true; }

            float bgm = Bindings.SliderGetValue(_bgmSlider);
            if (Math.Abs(bgm - s.BgmVolume) > 0.0001f)
            {
                s.BgmVolume = bgm;
                App.Audio.SetBgmVolume(bgm);   // 游戏 BGM 与设置页试听同步
                changed = true;
            }

            float sfx = Bindings.SliderGetValue(_sfxSlider);
            if (Math.Abs(sfx - s.SfxVolume) > 0.0001f)
            {
                s.SfxVolume = sfx;
                App.Audio.SetSfxVolume(sfx);   // 弓箭/脚步与 UI 音效同一档音量
                changed = true;
            }

            bool fs = Bindings.JoyR2dCheckboxGetStateInt(_fullscreenCb) == 1;
            if (fs != s.Fullscreen)
            {
                s.Fullscreen = fs;
                Bindings.WindowSetFullscreen(App.Window, fs);
                App.Audio.PlayUi(UiSoundKind.Switch);
                // 全屏只影响当前进程，不触发 settings.cfg 写盘
            }

            bool showCol = Bindings.JoyR2dCheckboxGetStateInt(_collisionCb) == 1;
            if (showCol != s.ShowCollision)
            {
                s.ShowCollision = showCol;
                App.Audio.PlayUi(UiSoundKind.Switch);
                changed = true;
            }

            if (changed) s.Save();
        }

        public override void Render()
        {
            float w = App.Width;
            float h = App.Height;
            float s = Scale;

            Painter.Fill(App, 0f, 0f, w, h, 255, 255, 255, 255);

            // 标题：模板 font28 (28px)，水平居中
            float titleW = Bindings.JoyR2dTextMeasureW(App.R2d, App.Assets.FontTitle, "设置");
            DrawText(App.Assets.FontTitle, "设置", (w - titleW) * 0.5f, 12.0f * s,
                     30, 30, 40);

            string[] labels = { "服务器IP", "端口", "音乐", "音效" };
            for (int row = 0; row < 4; row++)
            {
                Cell(row, 0, out float lx, out float ly, out float lw, out float lh);
                DrawText(App.Assets.FontBig, labels[row], lx,
                         ly + (lh - Bindings.JoyR2dTextMeasureH(App.R2d, App.Assets.FontBig,
                             labels[row])) * 0.5f,
                         50, 50, 60);
            }

            DrawPercent(App.Assets.FontBig, App.Settings.BgmVolume,
                        CellRight(2, out float bgmRx, out float bgmCy) + bgmRx, bgmCy);
            DrawPercent(App.Assets.FontBig, App.Settings.SfxVolume,
                        CellRight(3, out float sfxRx, out float sfxCy) + sfxRx, sfxCy);

            Bindings.ComboboxInputDraw(_ipCombo);
            Bindings.InputboxDraw(_portInput);
            // 引擎 SliderDraw 是默认蓝色系，且 r2d 的 SetColors 未开放给 C#；改用自绘。
            DrawSlider(_bgmSlider, _bgmX, _bgmY, _bgmW, _bgmH, _bgmHover);
            DrawSlider(_sfxSlider, _sfxX, _sfxY, _sfxW, _sfxH, _sfxHover);
            Bindings.JoyR2dCheckboxDrawFont(_fullscreenCb, App.R2d, App.Assets.FontBig);
            Bindings.JoyR2dCheckboxDrawFont(_collisionCb, App.R2d, App.Assets.FontBig);
            Bindings.ButtonDraw(_backButton);

            Bindings.ComboboxInputDrawDropdown(_ipCombo);
        }

        private float CellRight(int row, out float x, out float y)
        {
            Cell(row, 1, out x, out y, out float w, out float h);
            return x + w - 4.0f * Scale;
        }

        private void DrawPercent(Font font, float value, float rightX, float cy)
        {
            string text = ((int)(value * 100.0f)).ToString(CultureInfo.InvariantCulture) + "%";
            int tw = Bindings.JoyR2dTextMeasureW(App.R2d, font, text);
            int th = Bindings.JoyR2dTextMeasureH(App.R2d, font, text);
            DrawText(font, text, rightX - tw, cy - th * 0.5f, 50, 50, 60);
        }

        /// <summary>
        /// 自绘滑块：引擎 Slider 仅负责命中/拖动，视觉改成纸白底 + 墨绿填充 + 灰轨道。
        /// 几何与 joy_r2d_slider_draw 一致（thumb 宽度 = 轨道高度）。
        /// </summary>
        private void DrawSlider(Slider slider, float x, float y, float w, float h, bool hover)
        {
            if (slider == null || w <= 0f || h <= 0f) return;

            float value = Bindings.SliderGetValue(slider);
            float ratio = value;
            if (ratio < 0f) ratio = 0f;
            else if (ratio > 1f) ratio = 1f;

            float trackH = Math.Max(4.0f * Scale, h * 0.32f);
            float ty = y + (h - trackH) * 0.5f;
            Painter.Fill(App, x, ty, w, trackH,
                         UiPalette.LineR, UiPalette.LineG, UiPalette.LineB);
            Painter.Fill(App, x, ty, w * ratio, trackH,
                         UiPalette.InkR, UiPalette.InkG, UiPalette.InkB);

            float thumbW = h;
            float tx = x + ratio * w - thumbW * 0.5f;
            if (tx < x) tx = x;
            else if (tx > x + w - thumbW) tx = x + w - thumbW;
            Painter.Fill(App, tx, y, thumbW, h,
                         UiPalette.CardR, UiPalette.CardG, UiPalette.CardB);
            Painter.Stroke(App, tx, y, thumbW, h,
                           hover ? UiPalette.AccentR : UiPalette.InkR,
                           hover ? UiPalette.AccentG : UiPalette.InkG,
                           hover ? UiPalette.AccentB : UiPalette.InkB);
        }

        private void DrawText(Font font, string text, float x, float y, int r, int g, int b)
        {
            if (font == null) return;
            Bindings.JtextPrintx(App.R2d, font, text,
                                 (uint)r, (uint)g, (uint)b, 255u, x, y);
        }

        public override void Destroy()
        {
            // 模板 SettingsScene::Destroy：停止并释放 BGM 试听，避免回菜单后仍响。
            App.Audio.StopPreviewBgm();
            // 切场景/返回时收起软键盘，避免键盘悬在下一个页面上
            App.Input.HideSoftKeyboard();
            Free(_ipCombo, Bindings.ComboboxInputDestroy);
            Free(_portInput, Bindings.InputboxDestroy);
            Free(_bgmSlider, Bindings.SliderDestroy);
            Free(_sfxSlider, Bindings.SliderDestroy);
            Free(_fullscreenCb, Bindings.CheckboxDestroy);
            Free(_collisionCb, Bindings.CheckboxDestroy);
            Free(_backButton, Bindings.ButtonDestroy);
        }

        private static void Free<T>(T obj, Action<T> destroy)
        {
            if (obj == null) return;
            GC.SuppressFinalize(obj);
            destroy(obj);
        }
    }
}
