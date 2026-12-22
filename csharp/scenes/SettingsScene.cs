using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ProjectProxy2D.Config;
using ProjectProxy2D.Audio;
using ProjectProxy2D.Input;
using ProjectProxy2D.Render;
using Button = Sloth.R2d.Button;
using Checkbox = Sloth.R2d.Checkbox;
using ComboboxInput = Sloth.R2d.ComboboxInput;
using Font = Sloth.R2d.Font;
using Inputbox = Sloth.R2d.Inputbox;
using R2d = Sloth.R2d.R2dRenderer;
using Slider = Sloth.R2d.Slider;
using Scene = Sloth.Scene.Scene;

namespace ProjectProxy2D.Scenes
{
    /// <summary>
    /// 模板 scenes/settings_scene.cpp 的 C# 移植。
    /// 六行两列栅格：服务器IP / 端口 / 音乐 / 音效 / 全屏 / 显示碰撞框 + 按键绑定/返回按钮。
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
        private Checkbox _fullscreenCb;
        private Checkbox _collisionCb;
        private Button _bindingsButton;
        private Button _backButton;

        private readonly string[] _ipItems = new string[8];
        private int _ipItemCount;

        private bool _ipFocused;
        private bool _portFocused;
        private bool _prevMouseLeft;
        private float _ipX, _ipY, _ipW, _ipH;
        private int _layoutWidth;

        public SettingsScene(GameApp app) : base(app, "Settings") { }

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
            Sloth.Host.log("[settings scene] start...");

            _layoutWidth = App.Width;
            CreateControls();

        }

        public override void Relayout()
        {
            if (_layoutWidth == App.Width) return;
            _layoutWidth = App.Width;

            // 输入框/下拉框没有 SetPosition/SetSize；按新宽度重建并恢复当前文本/焦点。
            string ipText = _ipCombo != null
                ? Sloth.R2d.ComboboxInput.GetText(_ipCombo) : App.Settings.ServerIp;
            string portText = _portInput != null
                ? Sloth.R2d.Inputbox.GetText(_portInput)
                : App.Settings.ServerPort.ToString(CultureInfo.InvariantCulture);
            bool ipFocused = _ipFocused;
            bool portFocused = _portFocused;

            DestroyControls();
            CreateControls();

            Sloth.R2d.ComboboxInput.SetText(_ipCombo, ipText ?? App.Settings.ServerIp);
            Sloth.R2d.Inputbox.SetText(_portInput, portText ?? string.Empty);
            _ipFocused = ipFocused;
            _portFocused = portFocused;
            if (ipFocused) Sloth.R2d.ComboboxInput.Focus(_ipCombo);
            if (portFocused) Sloth.R2d.Inputbox.Focus(_portInput);
        }

        private void CreateControls()
        {
            Font font24 = App.Content.FontBig;    // 模板 GetSimheiFont24() = 24px
            Cell(0, 1, out _ipX, out _ipY, out _ipW, out _ipH);

            _ipCombo = Sloth.R2d.ComboboxInput.Create(App.R2d,
                _ipX / App.Width, _ipY / App.Height, _ipW / App.Width, _ipH / App.Height,
                font24, 64);
            Sloth.R2d.ComboboxInput.SetText(_ipCombo, App.Settings.ServerIp);

            _ipItemCount = LocalIps(_ipItems, _ipItems.Length);
            for (int i = 0; i < _ipItemCount; i++)
                Sloth.R2d.ComboboxInput.AddItem(_ipCombo, _ipItems[i]);

            Cell(1, 1, out float px, out float py, out float pw, out float ph);
            _portInput = Sloth.R2d.Inputbox.Create(App.R2d,
                px / App.Width, py / App.Height, pw / App.Width, ph / App.Height, font24);
            Sloth.R2d.Inputbox.SetText(_portInput, App.Settings.ServerPort.ToString(CultureInfo.InvariantCulture));

            Cell(2, 1, out float bx, out float by, out float bw, out float bh);
            _bgmSlider = Sloth.R2d.Slider.Create(App.R2d,
                bx / App.Width, by / App.Height, bw / App.Width, bh / App.Height,
                0.0f, 1.0f, App.Settings.BgmVolume);
            SetSliderColors(_bgmSlider);

            Cell(3, 1, out bx, out by, out bw, out bh);
            _sfxSlider = Sloth.R2d.Slider.Create(App.R2d,
                bx / App.Width, by / App.Height, bw / App.Width, bh / App.Height,
                0.0f, 1.0f, App.Settings.SfxVolume);
            SetSliderColors(_sfxSlider);

            Cell(4, 1, out float fx, out float fy, out float fw, out _);
            _fullscreenCb = Sloth.R2d.Checkbox.Create(fx / App.Width, fy / App.Height,
                (20.0f * Scale) / App.Width, "全屏");
            Sloth.R2d.Checkbox.SetR2d(_fullscreenCb, App.R2d);
            Sloth.R2d.Checkbox.SetColors(_fullscreenCb,
                UiPalette.LineR, UiPalette.LineG, UiPalette.LineB, 255,
                UiPalette.InkR, UiPalette.InkG, UiPalette.InkB, 255,
                UiPalette.CardR, UiPalette.CardG, UiPalette.CardB, 255);
            Sloth.R2d.R2dRenderer.CheckboxSetStateInt(_fullscreenCb, App.Settings.Fullscreen ? 1 : 0);

            Cell(5, 1, out fx, out fy, out fw, out _);
            _collisionCb = Sloth.R2d.Checkbox.Create(fx / App.Width, fy / App.Height,
                (20.0f * Scale) / App.Width, "显示碰撞框");
            Sloth.R2d.Checkbox.SetR2d(_collisionCb, App.R2d);
            Sloth.R2d.Checkbox.SetColors(_collisionCb,
                UiPalette.LineR, UiPalette.LineG, UiPalette.LineB, 255,
                UiPalette.InkR, UiPalette.InkG, UiPalette.InkB, 255,
                UiPalette.CardR, UiPalette.CardG, UiPalette.CardB, 255);
            Sloth.R2d.R2dRenderer.CheckboxSetStateInt(_collisionCb, App.Settings.ShowCollision ? 1 : 0);

            // 底部并排两个按钮：左“按键绑定”，右“返回”，与模板底部按钮同高。
            float bottomY = (288.0f * Scale) / App.Height;
            float bottomW = (100.0f * Scale) / App.Width;
            float bottomH = (36.0f * Scale) / App.Height;
            _bindingsButton = Sloth.R2d.Button.Create(App.R2d,
                (App.Width * 0.5f - 120.0f * Scale) / App.Width, bottomY, bottomW, bottomH);
            Sloth.R2d.Button.SetNormalColor(_bindingsButton, 255, 255, 255, 255);
            Sloth.R2d.Button.SetHoverColor(_bindingsButton, 255, 255, 255, 255);
            Sloth.R2d.Button.SetPressedColor(_bindingsButton, 255, 255, 255, 255);
            Sloth.R2d.Button.SetTextOffset(_bindingsButton, 0, 3.0f);
            Sloth.R2d.Button.SetTextx(_bindingsButton, font24, "按键绑定", 0, 0, 0, 255);

            // 模板 settings_scene.cpp：底部居中 100x36，三态同为纯白（applyFlatButton）。
            _backButton = Sloth.R2d.Button.Create(App.R2d,
                (App.Width * 0.5f) / App.Width, (288.0f * Scale) / App.Height,
                (100.0f * Scale) / App.Width, (36.0f * Scale) / App.Height);
            Sloth.R2d.Button.SetNormalColor(_backButton, 255, 255, 255, 255);
            Sloth.R2d.Button.SetHoverColor(_backButton, 255, 255, 255, 255);
            Sloth.R2d.Button.SetPressedColor(_backButton, 255, 255, 255, 255);
            Sloth.R2d.Button.SetTextOffset(_backButton, 0, 3.0f);
            Sloth.R2d.Button.SetTextx(_backButton, font24, "返回", 0, 0, 0, 255);

        }

        // C 侧按 (rgba >> 24) / >> 16 / >> 8 / & 0xFF 取 R/G/B/A，即 0xRRGGBBAA。
        private static uint SliderColor(int r, int g, int b)
        {
            return ((uint)r << 24) | ((uint)g << 16) | ((uint)b << 8) | 0xFFu;
        }

        private static void SetSliderColors(Slider slider)
        {
            // slot: 0=轨道, 1=填充, 2=thumb, 3=thumb_hover；沿用自绘滑块时的调色板。
            Sloth.R2d.Slider.SetColorU32(slider, 0,
                SliderColor(UiPalette.LineR, UiPalette.LineG, UiPalette.LineB));
            Sloth.R2d.Slider.SetColorU32(slider, 1,
                SliderColor(UiPalette.InkR, UiPalette.InkG, UiPalette.InkB));
            Sloth.R2d.Slider.SetColorU32(slider, 2,
                SliderColor(UiPalette.CardR, UiPalette.CardG, UiPalette.CardB));
            Sloth.R2d.Slider.SetColorU32(slider, 3,
                SliderColor(UiPalette.AccentR, UiPalette.AccentG, UiPalette.AccentB));
        }

        public override void Update(float dt)
        {
            InputFrame input = App.Input;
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
                bool fs = Sloth.R2d.Checkbox.IsPressed(_fullscreenCb, mx, my);
                bool col = Sloth.R2d.Checkbox.IsPressed(_collisionCb, mx, my);
                if (fs || col) { /* sync_settings 在末尾写回 */ }

                if (Sloth.R2d.Button.IsPressed(_bindingsButton, mx, my))
                {
                    App.Audio.PlayUi(UiSoundKind.Click);
                    App.Scenes.PostUserEvent(BindingsScene.BindingsEvent, BindingsScene.BindingsOpen);
                }
                else if (Sloth.R2d.Button.IsPressed(_backButton, mx, my))
                {
                    App.Audio.PlayUi(UiSoundKind.Click);
                    App.Scenes.PostUserEvent(SettingsEvent, SettingsBack);
                }
            }
            if (released)
            {
                Sloth.R2d.Button.SetPressed(_bindingsButton, false);
                Sloth.R2d.Button.SetPressed(_backButton, false);
                Sloth.R2d.Slider.SetPressed(_bgmSlider, false);
                Sloth.R2d.Slider.SetPressed(_sfxSlider, false);
            }
            Sloth.R2d.Button.IsHovered(_bindingsButton, mx, my);
            Sloth.R2d.Button.IsHovered(_backButton, mx, my);

            if (input.GetKeyDown(Scancodes.Escape))
                App.Scenes.Change(new MainScene(App));

            _prevMouseLeft = held;
            SyncSettings();
        }

        /// <summary>返回本次点击是否被 IP 下拉框消费（选项点击不应穿透到下方控件）。</summary>
        private bool HandleIpInput(InputFrame input, float mx, float my, bool click)
        {
            bool inRect = Sloth.Collision.Collision2d.CheckPointRectangle(input.MouseX, input.MouseY, _ipX, _ipY, _ipW, _ipH);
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
                    Sloth.R2d.Inputbox.Blur(_portInput);
                    _portFocused = false;
                }
                if (Sloth.R2d.ComboboxInput.IsOpen(_ipCombo))
                {
                    // 先命中下拉项：选项绘制在输入框下方，不能按 inRect 关掉列表。
                    int idx = Sloth.R2d.ComboboxInput.HitItem(_ipCombo, mx, my);
                    if (idx >= 0 && idx < _ipItemCount)
                    {
                        Sloth.R2d.ComboboxInput.SetText(_ipCombo, _ipItems[idx]);
                        Sloth.R2d.ComboboxInput.SetOpen(_ipCombo, false);
                        SetIpFocus(input, true);
                        return true;
                    }
                    // 再点输入框本身表示收起；点其它地方也收起并失焦。
                    _ipFocused = inRect && !inArrow;
                    Sloth.R2d.ComboboxInput.SetOpen(_ipCombo, false);
                    SetIpFocus(input, _ipFocused);
                    return inRect;
                }
                if (inArrow)
                {
                    // 展开候选：先收键盘，否则列表被输入法挡住。
                    SetIpFocus(input, false);
                    Sloth.R2d.ComboboxInput.SetOpen(_ipCombo, true);
                    return true;
                }
                if (inRect)
                {
                    SetIpFocus(input, true);
                    // 桌面没有软键盘，保留"点输入框即展开候选"的旧交互。
                    if (!input.SoftKeyboard) Sloth.R2d.ComboboxInput.SetOpen(_ipCombo, true);
                    return true;
                }
                SetIpFocus(input, false);
                return false;
            }
            if (!_ipFocused || !Sloth.R2d.ComboboxInput.IsFocused(_ipCombo)) return false;

            if (input.GetKeyWasPressed(Scancodes.Backspace))
                Sloth.R2d.ComboboxInput.Backspace(_ipCombo);

            string text = Sloth.R2d.ComboboxInput.GetText(_ipCombo) ?? string.Empty;
            string typed = input.TakeTypedText();
            if (typed.Length > 0)
            {
                // IME/软键盘提交的文字：按 IPv4 前缀规则逐字过滤，再走 joy 控件插入。
                StringBuilder accepted = new StringBuilder(typed.Length);
                for (int i = 0; i < typed.Length; i++)
                {
                    string candidate = text + typed[i];
                    if (!IsIpv4Prefix(candidate)) continue;
                    accepted.Append(typed[i]);
                    text = candidate;
                }
                if (accepted.Length > 0) Sloth.R2d.ComboboxInput.Insert(_ipCombo, accepted.ToString());
            }
            else
            {
                int digit = DigitOf(input);
                if (digit >= 0)
                {
                    string s = ((char)('0' + digit)).ToString();
                    if (IsIpv4Prefix(text + s)) Sloth.R2d.ComboboxInput.Insert(_ipCombo, s);
                }
                else if (input.GetKeyWasPressed(Scancodes.Period))
                {
                    if (IsIpv4Prefix(text + ".")) Sloth.R2d.ComboboxInput.Insert(_ipCombo, ".");
                }
            }
            return false;
        }

        private void SetIpFocus(InputFrame input, bool focused)
        {
            _ipFocused = focused;
            if (focused) Sloth.R2d.ComboboxInput.Focus(_ipCombo);
            else Sloth.R2d.ComboboxInput.Blur(_ipCombo);
            if (focused) input.ShowSoftKeyboard();
            else input.HideSoftKeyboard();
        }

        private void HandlePortInput(InputFrame input, float mx, float my, bool click)
        {
            if (click)
            {
                if (Sloth.R2d.Inputbox.IsPressed(_portInput, mx, my))
                {
                    if (!_portFocused) input.ShowSoftKeyboard();
                    _portFocused = true;
                }
                else
                {
                    Sloth.R2d.Inputbox.Defocus(_portInput);
                    if (_portFocused) input.HideSoftKeyboard();
                    _portFocused = false;
                }
            }
            if (!_portFocused) return;

            if (input.GetKeyWasPressed(Scancodes.Backspace)) Sloth.R2d.Inputbox.Backspace(_portInput);

            string text = GetText(_portInput);
            string typed = input.TakeTypedText();
            if (typed.Length > 0)
            {
                StringBuilder digits = new StringBuilder(typed.Length);
                for (int i = 0; i < typed.Length; i++)
                    if (typed[i] >= '0' && typed[i] <= '9') digits.Append(typed[i]);
                if (digits.Length > 0 && IsPortPrefix(text + digits.ToString()))
                    Sloth.R2d.Inputbox.Insert(_portInput, digits.ToString());
            }
            else
            {
                int digit = DigitOf(input);
                if (digit >= 0)
                {
                    string s = ((char)('0' + digit)).ToString();
                    if (IsPortPrefix(text + s)) Sloth.R2d.Inputbox.Insert(_portInput, s);
                }
            }
        }

        private void HandleSlider(Slider slider, float mx, float my, bool click, bool held, bool released)
        {
            // 更新控件内部 hover 状态，SliderDraw 据此选择 thumb_hover 颜色。
            Sloth.R2d.Slider.IsHovered(slider, mx, my);
            if (click) Sloth.R2d.Slider.IsPressed(slider, mx, my);
            if (held) Sloth.R2d.Slider.DragMove(slider, mx, my);
            if (released) Sloth.R2d.Slider.SetPressed(slider, false);
        }

        private static int DigitOf(InputFrame input)
        {
            for (int d = 0; d < 10; d++)
                if (input.GetKeyWasPressed(Scancodes.DigitKey(d))) return d;
            return -1;
        }

        // IPv4 输入规则留在业务层：控件只负责通用文本编辑，不内嵌 IP 语法。
        // 允许输入过程中的前缀（"192." / "192.168.2."），完整地址要求四段且每段 0..255。
        private static bool IsIpv4Prefix(string text)
        {
            if (text.Length == 0) return true;
            string[] parts = text.Split('.');
            if (parts.Length > 4) return false;
            for (int i = 0; i < parts.Length; i++)
            {
                string octet = parts[i];
                // 末尾点是正在输入下一段，允许；中间空段（"1..2"）不允许。
                if (octet.Length == 0) return i == parts.Length - 1;
                if (octet.Length > 3) return false;
                int value = 0;
                for (int j = 0; j < octet.Length; j++)
                {
                    char ch = octet[j];
                    if (ch < '0' || ch > '9') return false;
                    value = value * 10 + (ch - '0');
                }
                if (value > 255) return false;
            }
            return true;
        }

        private static bool IsIpv4Address(string text)
        {
            string[] parts = text.Split('.');
            if (parts.Length != 4) return false;
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].Length == 0 || parts[i].Length > 3) return false;
                int value = 0;
                for (int j = 0; j < parts[i].Length; j++)
                {
                    char ch = parts[i][j];
                    if (ch < '0' || ch > '9') return false;
                    value = value * 10 + (ch - '0');
                }
                if (value > 255) return false;
            }
            return true;
        }

        private static bool IsPortPrefix(string text)
        {
            if (text.Length == 0 || text.Length > 5) return false;
            int value = 0;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch < '0' || ch > '9') return false;
                value = value * 10 + (ch - '0');
            }
            return value <= 65535;
        }

        // 控件内部存的是 UTF-8 字节，必须按 UTF-8 整体解码（逐字节 (char) 会破坏多字节字符）
        private static string GetText(ComboboxInput ci)
        {
            return Sloth.R2d.ComboboxInput.GetText(ci) ?? string.Empty;
        }

        private static string GetText(Inputbox ti)
        {
            return Sloth.R2d.Inputbox.GetText(ti) ?? string.Empty;
        }

        private static int LocalIps(string[] outItems, int max)
        {
            int n = 0;
            try
            {
                int count = Sloth.Sys.Socket.GetLocalIpCount();
                for (int i = 0; i < count && n < max; i++)
                {
                    // JOY_MAX_IP = 127，这里按整个缓冲区容量取，避免长接口名被截断。
                    var item = Sloth.Sys.Socket.GetLocalIp(i, 128);
                    if (item.Ret <= 0 || string.IsNullOrEmpty(item.Buf)) continue;
                    outItems[n++] = item.Buf;
                }
            }
            catch (Exception ex)
            {
                Sloth.Host.log("[settings] local ip lookup failed: " + ex.Message);
            }
            if (n == 0) { outItems[0] = "127.0.0.1"; n = 1; }
            return n;
        }

        /// <summary>模板 settings_scene.cpp::sync_settings：逐项比较，变化即写盘。</summary>
        private void SyncSettings()
        {
            SettingsStore s = App.Settings;
            bool changed = false;

            string ip = GetText(_ipCombo);
            // 只保存完整 IPv4，避免输入中途的后缀被写进 settings.cfg。
            if (IsIpv4Address(ip) && ip != s.ServerIp) { s.ServerIp = ip; changed = true; }

            string portText = GetText(_portInput);
            if (int.TryParse(portText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int port) &&
                port > 0 && port <= 65535 && port != s.ServerPort)
            { s.ServerPort = port; changed = true; }

            float bgm = Sloth.R2d.Slider.GetValue(_bgmSlider);
            if (Math.Abs(bgm - s.BgmVolume) > 0.0001f)
            {
                s.BgmVolume = bgm;
                App.Audio.SetBgmVolume(bgm);   // 游戏 BGM 与设置页试听同步
                changed = true;
            }

            float sfx = Sloth.R2d.Slider.GetValue(_sfxSlider);
            if (Math.Abs(sfx - s.SfxVolume) > 0.0001f)
            {
                s.SfxVolume = sfx;
                App.Audio.SetSfxVolume(sfx);   // 弓箭/脚步与 UI 音效同一档音量
                changed = true;
            }

            bool fs = Sloth.R2d.R2dRenderer.CheckboxGetStateInt(_fullscreenCb) == 1;
            if (fs != s.Fullscreen)
            {
                s.Fullscreen = fs;
                Sloth.Core.Window.SetFullscreen(App.Window, fs);
                App.Audio.PlayUi(UiSoundKind.Switch);
                // 全屏只影响当前进程，不触发 settings.cfg 写盘
            }

            bool showCol = Sloth.R2d.R2dRenderer.CheckboxGetStateInt(_collisionCb) == 1;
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
            float titleW = Sloth.R2d.R2dRenderer.TextMeasureW(App.R2d, App.Content.FontTitle, "设置");
            DrawText(App.Content.FontTitle, "设置", (w - titleW) * 0.5f, 12.0f * s,
                     30, 30, 40);

            string[] labels = { "服务器IP", "端口", "音乐", "音效" };
            for (int row = 0; row < 4; row++)
            {
                Cell(row, 0, out float lx, out float ly, out float lw, out float lh);
                DrawText(App.Content.FontBig, labels[row], lx,
                         ly + (lh - Sloth.R2d.R2dRenderer.TextMeasureH(App.R2d, App.Content.FontBig,
                             labels[row])) * 0.5f,
                         50, 50, 60);
            }

            Sloth.R2d.ComboboxInput.Draw(_ipCombo);
            Sloth.R2d.Inputbox.Draw(_portInput);
            Sloth.R2d.Slider.Draw(_bgmSlider);
            Sloth.R2d.Slider.Draw(_sfxSlider);
            // 百分比后画，避免 thumb 盖住文字。
            DrawPercent(App.Content.FontBig, App.Settings.BgmVolume,
                        CellRight(2, out float bgmRx, out float bgmCy) + bgmRx, bgmCy);
            DrawPercent(App.Content.FontBig, App.Settings.SfxVolume,
                        CellRight(3, out float sfxRx, out float sfxCy) + sfxRx, sfxCy);
            Sloth.R2d.R2dRenderer.CheckboxDrawFont(_fullscreenCb, App.R2d, App.Content.FontBig);
            Sloth.R2d.R2dRenderer.CheckboxDrawFont(_collisionCb, App.R2d, App.Content.FontBig);
            Sloth.R2d.Button.Draw(_bindingsButton);
            Sloth.R2d.Button.Draw(_backButton);

            Sloth.R2d.ComboboxInput.DrawDropdown(_ipCombo);
        }

        private float CellRight(int row, out float x, out float y)
        {
            Cell(row, 1, out x, out y, out float w, out float h);
            return x + w - 4.0f * Scale;
        }

        private void DrawPercent(Font font, float value, float rightX, float cy)
        {
            string text = ((int)(value * 100.0f)).ToString(CultureInfo.InvariantCulture) + "%";
            int tw = Sloth.R2d.R2dRenderer.TextMeasureW(App.R2d, font, text);
            int th = Sloth.R2d.R2dRenderer.TextMeasureH(App.R2d, font, text);
            DrawText(font, text, rightX - tw, cy - th * 0.5f, 50, 50, 60);
        }

        private void DrawText(Font font, string text, float x, float y, int r, int g, int b)
        {
            if (font == null) return;
            Sloth.R2d.Text.Printx(App.R2d, font, text,
                                 (uint)r, (uint)g, (uint)b, 255u, x, y);
        }

        public override void Destroy()
        {
            // 模板 SettingsScene::Destroy：停止并释放 BGM 试听，避免回菜单后仍响。
            App.Audio.StopPreviewBgm();
            // 切场景/返回时收起软键盘，避免键盘悬在下一个页面上
            App.Input.HideSoftKeyboard();
            DestroyControls();
        }

        private void DestroyControls()
        {
            Free(_ipCombo, Sloth.R2d.ComboboxInput.Destroy);
            Free(_portInput, Sloth.R2d.Inputbox.Destroy);
            Free(_bgmSlider, Sloth.R2d.Slider.Destroy);
            Free(_sfxSlider, Sloth.R2d.Slider.Destroy);
            Free(_fullscreenCb, Sloth.R2d.Checkbox.Destroy);
            Free(_collisionCb, Sloth.R2d.Checkbox.Destroy);
            Free(_bindingsButton, Sloth.R2d.Button.Destroy);
            Free(_backButton, Sloth.R2d.Button.Destroy);
            _ipCombo = null;
            _portInput = null;
            _bgmSlider = null;
            _sfxSlider = null;
            _fullscreenCb = null;
            _collisionCb = null;
            _bindingsButton = null;
            _backButton = null;
        }

        private static void Free<T>(T obj, Action<T> destroy)
        {
            if (obj == null) return;
            GC.SuppressFinalize(obj);
            destroy(obj);
        }
    }
}
