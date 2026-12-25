using System;
using System.Globalization;
using System.Text;
using ProjectProxy2D.Audio;
using ProjectProxy2D.Config;
using ProjectProxy2D.Input;
using ProjectProxy2D.Render;
using ComboboxInput = Sloth.R2d.ComboboxInput;
using Inputbox = Sloth.R2d.Inputbox;

namespace ProjectProxy2D.Scenes
{
    /// <summary>
    /// 「网络设置」子场景：服务器 IP + 端口。
    /// IP 采用主流可编辑组合框：点文字区直接编辑，点右侧箭头展开/收起本机候选；
    /// 完整 IPv4 与合法端口改动即写 settings.cfg。
    /// </summary>
    internal sealed class NetworkSettingsScene : SettingsSubScene
    {
        private const int DefaultPort = 30000;
        private const string DefaultIp = "192.168.2.28";
        // 输入框高度与底部按钮一致（设计稿 34px）：24px 字体 + 九宫格上下边框需要足够内高。
        private const float FieldHeight = 34f;

        private ComboboxInput _ipCombo;
        private Inputbox _portInput;
        private readonly string[] _ipItems = new string[8];
        private int _ipItemCount;

        private bool _ipFocused;
        private bool _portFocused;
        private float _ipX, _ipY, _ipW, _ipH;

        public NetworkSettingsScene(GameApp app) : base(app, "NetworkSettings") { }

        protected override string Title => "网络设置";

        // 只读 seam 供冒烟测试驱动，取代原先的私有字段反射。
        internal ComboboxInput IpCombo => _ipCombo;
        internal Inputbox PortInput => _portInput;

        /// <summary>col1 控件矩形：与 UiLayout.Cell 同列宽，但高度放大到 FieldHeight，
        /// 顶部对齐单元格上沿，保证 24px 文字在九宫格底图内上下留白充足、不压边。</summary>
        private void FieldRect(int row, out float x, out float y, out float w, out float h)
        {
            UiLayout.Cell(App, row, 1, out x, out y, out w, out _);
            h = FieldHeight * Scale;
        }

        protected override void OnLoad()
        {
            FieldRect(0, out _ipX, out _ipY, out _ipW, out _ipH);

            _ipCombo = ComboboxInput.Create(App.R2d,
                _ipX / App.Width, _ipY / App.Height, _ipW / App.Width, _ipH / App.Height,
                App.Content.FontBig, 64);
            ComboboxInput.SetText(_ipCombo, App.Settings.ServerIp);
            _ipItemCount = IpPortInput.LocalIps(_ipItems, _ipItems.Length);
            for (int i = 0; i < _ipItemCount; i++)
                ComboboxInput.AddItem(_ipCombo, _ipItems[i]);

            FieldRect(1, out float px, out float py, out float pw, out float ph);
            _portInput = Inputbox.Create(App.R2d,
                px / App.Width, py / App.Height, pw / App.Width, ph / App.Height, App.Content.FontBig);
            Inputbox.SetText(_portInput, App.Settings.ServerPort.ToString(CultureInfo.InvariantCulture));

            Painter.ApplyStyledField(App, _ipCombo);
            Painter.ApplyStyledField(App, _portInput);
        }

        protected override void OnRelayout()
        {
            // 输入框/下拉框没有 SetPosition/SetSize：按新宽度重建并恢复当前文本/焦点。
            string ipText = _ipCombo != null ? IpPortInput.Text(_ipCombo) : App.Settings.ServerIp;
            string portText = _portInput != null ? IpPortInput.Text(_portInput)
                : App.Settings.ServerPort.ToString(CultureInfo.InvariantCulture);
            bool ipFocused = _ipFocused, portFocused = _portFocused;

            DestroyControls();
            OnLoad();

            ComboboxInput.SetText(_ipCombo, ipText ?? App.Settings.ServerIp);
            Inputbox.SetText(_portInput, portText ?? string.Empty);
            _ipFocused = ipFocused;
            _portFocused = portFocused;
            if (ipFocused) ComboboxInput.Focus(_ipCombo);
            if (portFocused) Inputbox.Focus(_portInput);
        }

        protected override bool OnUpdate(InputFrame input, bool click)
        {
            // 引擎控件命中/候选 HitItem 需要窗口坐标；自绘矩形命中用逻辑坐标。
            bool ipConsumed = HandleIpInput(input, input.WindowX, input.WindowY, click);
            bool uiClick = click && !ipConsumed;
            HandlePortInput(input, uiClick);
            SyncSettings();
            return ipConsumed;
        }

        /// <summary>返回本次点击是否被 IP 下拉框消费（候选/收起不应穿透到下方控件）。</summary>
        private bool HandleIpInput(InputFrame input, float mx, float my, bool click)
        {
            bool inRect = Sloth.Collision.Collision2d.CheckPointRectangle(
                input.MouseX, input.MouseY, _ipX, _ipY, _ipW, _ipH);
            float arrowW = 20.0f * (App.Height / 320.0f);
            bool inArrow = inRect && input.MouseX >= _ipX + _ipW - arrowW;

            if (click)
            {
                // 点到 IP 字段就把端口焦点让出来，否则两个框会同时接收输入。
                if (inRect && _portFocused)
                {
                    Inputbox.Blur(_portInput);
                    _portFocused = false;
                }
                if (ComboboxInput.IsOpen(_ipCombo))
                {
                    int idx = ComboboxInput.HitItem(_ipCombo, mx, my);
                    if (idx >= 0 && idx < _ipItemCount)
                    {
                        App.Audio.PlayUi(UiSoundKind.Tap);
                        ComboboxInput.SetText(_ipCombo, _ipItems[idx]);
                        ComboboxInput.SetOpen(_ipCombo, false);
                        SetIpFocus(input, true);
                        return true;
                    }
                    // 点字段内（含文字区/箭头）收起并保持编辑焦点；点别处收起并失焦。
                    if (inRect) App.Audio.PlayUi(UiSoundKind.Tap);
                    _ipFocused = inRect;
                    ComboboxInput.SetOpen(_ipCombo, false);
                    SetIpFocus(input, _ipFocused);
                    return inRect;
                }
                if (inArrow)
                {
                    App.Audio.PlayUi(UiSoundKind.Tap);
                    // 展开候选前先收软键盘，避免输入法挡住列表。
                    SetIpFocus(input, false);
                    ComboboxInput.SetOpen(_ipCombo, true);
                    return true;
                }
                if (inRect)
                {
                    App.Audio.PlayUi(UiSoundKind.Tap);
                    // 点文字区直接进入编辑，不自动弹出候选列表（主流组合框手感）。
                    SetIpFocus(input, true);
                    return true;
                }
                SetIpFocus(input, false);
                return false;
            }
            if (!_ipFocused || !ComboboxInput.IsFocused(_ipCombo)) return false;

            string typed = input.TakeTypedText();
            if (typed.Length == 0 && input.IsComposing) return false;

            if (input.GetKeyWasPressed(Scancodes.Backspace))
                ComboboxInput.Backspace(_ipCombo);

            string text = IpPortInput.Text(_ipCombo);
            if (typed.Length > 0)
            {
                StringBuilder accepted = new StringBuilder(typed.Length);
                for (int i = 0; i < typed.Length; i++)
                {
                    string candidate = text + typed[i];
                    if (!IpPortInput.IsIpv4Prefix(candidate)) continue;
                    accepted.Append(typed[i]);
                    text = candidate;
                }
                if (accepted.Length > 0) ComboboxInput.Insert(_ipCombo, accepted.ToString());
            }
            else
            {
                int digit = IpPortInput.DigitOf(input);
                if (digit >= 0)
                {
                    string s = ((char)('0' + digit)).ToString();
                    if (IpPortInput.IsIpv4Prefix(text + s)) ComboboxInput.Insert(_ipCombo, s);
                }
                else if (input.GetKeyWasPressed(Scancodes.Period))
                {
                    if (IpPortInput.IsIpv4Prefix(text + ".")) ComboboxInput.Insert(_ipCombo, ".");
                }
            }
            return false;
        }

        private void SetIpFocus(InputFrame input, bool focused)
        {
            _ipFocused = focused;
            if (focused) ComboboxInput.Focus(_ipCombo);
            else ComboboxInput.Blur(_ipCombo);
            if (focused) input.ShowSoftKeyboard();
            else input.HideSoftKeyboard();
        }

        private void HandlePortInput(InputFrame input, bool click)
        {
            if (click)
            {
                if (Inputbox.IsPressed(_portInput, input.WindowX, input.WindowY))
                {
                    App.Audio.PlayUi(UiSoundKind.Tap);
                    if (_ipFocused) SetIpFocus(input, false);
                    if (!_portFocused) input.ShowSoftKeyboard();
                    _portFocused = true;
                }
                else
                {
                    Inputbox.Defocus(_portInput);
                    if (_portFocused) input.HideSoftKeyboard();
                    _portFocused = false;
                }
            }
            if (!_portFocused) return;

            string typed = input.TakeTypedText();
            if (typed.Length == 0 && input.IsComposing) return;

            if (input.GetKeyWasPressed(Scancodes.Backspace)) Inputbox.Backspace(_portInput);

            string text = IpPortInput.Text(_portInput);
            if (typed.Length > 0)
            {
                StringBuilder digits = new StringBuilder(typed.Length);
                for (int i = 0; i < typed.Length; i++)
                    if (typed[i] >= '0' && typed[i] <= '9') digits.Append(typed[i]);
                if (digits.Length > 0 && IpPortInput.IsPortPrefix(text + digits.ToString()))
                    Inputbox.Insert(_portInput, digits.ToString());
            }
            else
            {
                int digit = IpPortInput.DigitOf(input);
                if (digit >= 0)
                {
                    string s = ((char)('0' + digit)).ToString();
                    if (IpPortInput.IsPortPrefix(text + s)) Inputbox.Insert(_portInput, s);
                }
            }
        }

        private void SyncSettings()
        {
            SettingsStore s = App.Settings;
            bool changed = false;

            string ip = IpPortInput.Text(_ipCombo);
            if (IpPortInput.IsIpv4Address(ip) && ip != s.ServerIp) { s.ServerIp = ip; changed = true; }

            string portText = IpPortInput.Text(_portInput);
            if (int.TryParse(portText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int port) &&
                port > 0 && port <= 65535 && port != s.ServerPort)
            { s.ServerPort = port; changed = true; }

            if (changed) s.Save();
        }

        protected override void OnResetDefaults()
        {
            ComboboxInput.SetText(_ipCombo, DefaultIp);
            Inputbox.SetText(_portInput, DefaultPort.ToString(CultureInfo.InvariantCulture));
            App.Settings.ServerIp = DefaultIp;
            App.Settings.ServerPort = DefaultPort;
            App.Settings.Save();
        }

        protected override void OnRender()
        {
            UiLayout.Cell(App, 0, 0, out float lx, out float ly, out float lw, out _);
            DrawLabel("服务器IP", lx, ly, FieldHeight * Scale);
            UiLayout.Cell(App, 1, 0, out lx, out ly, out lw, out _);
            DrawLabel("端口", lx, ly, FieldHeight * Scale);

            ComboboxInput.Draw(_ipCombo);
            Inputbox.Draw(_portInput);
            ComboboxInput.DrawDropdown(_ipCombo);
        }

        private void DrawLabel(string label, float x, float y, float h)
        {
            float th = UiText.TextHeight(App, App.Content.FontBig, label);
            UiText.Draw(App, App.Content.FontBig, label, x, y + (h - th) * 0.5f, 50, 50, 60);
        }

        protected override void OnDestroy()
        {
            App.Input.HideSoftKeyboard();
            DestroyControls();
        }

        private void DestroyControls()
        {
            Free(_ipCombo, ComboboxInput.Destroy);
            Free(_portInput, Inputbox.Destroy);
            _ipCombo = null;
            _portInput = null;
            _ipFocused = false;
            _portFocused = false;
        }

        private static void Free<T>(T obj, Action<T> destroy)
        {
            if (obj == null) return;
            GC.SuppressFinalize(obj);
            destroy(obj);
        }
    }
}
