using System;
using System.Text;
using Joy.Api;
using JoyGame.Runtime;

namespace JoyGame.Scenes
{
    /// <summary>
    /// 模板 scenes/online_scene.cpp 的 C# 移植：
    /// 米色纸底 + 顶部墨色标题带 + 左侧房间列表 + 右侧详情 + 底部四按钮
    /// + 右上角“直连”弹窗；局域网发现走 LanDiscovery（协议与模板一致）。
    /// </summary>
    internal sealed class OnlineScene : Scene
    {
        public const int OnlineEvent = 0x5;
        public const int OnlineHost = 1;
        public const int OnlineClient = 2;
        public const int OnlineServer = 3;
        public const int OnlineBack = 4;

        private const float BandH = 36f;
        private const float ListX = 12f;
        private const float ListY = 44f;
        private const float ListW = 180f;
        private const float ListH = 230f;
        private const float RowH = 44f;
        private const float RowGap = 6f;
        private const float PanelX = 200f;
        private const float PanelY = 44f;
        private const float PanelH = 230f;
        private const float BtnY = 280f;
        private const float BtnH = 30f;
        private const float BtnW = 108f;
        private const float BtnGap = 6f;
        private const float BtnStart = 20f;
        private const float DOpenW = 68f;
        private const float DOpenH = 24f;
        private const float DOpenRight = 42f;
        private const float DlgX = 90f;
        private const float DlgY = 85f;
        private const float DlgW = 300f;
        private const float DlgH = 150f;
        private const float DlgIpX = 150f;
        private const float DlgIpY = 128f;
        private const float DlgIpW = 220f;
        private const float DlgRowH = 28f;
        private const float DlgPortX = 150f;
        private const float DlgPortY = 166f;
        private const float DlgPortW = 110f;
        private const float DlgBtnY = 212f;
        private const float DlgBtnW = 90f;
        private const float DlgBtnH = 26f;
        private const float DlgCancelX = 196f;
        private const float DlgConnectX = 316f;

        private Button _create;
        private Button _join;
        private Button _refresh;
        private Button _back;
        private Button _directOpen;
        private Button _cancel;
        private Button _connect;
        private Inputbox _ipInput;
        private Inputbox _portInput;

        private bool _directOpened;
        private bool _ipFocused;
        private bool _portFocused;
        private bool _prevMouseLeft;
        private int _selected = -1;

        private float _listX, _listY, _listW, _listH;
        private float _rowX, _rowW, _rowTop, _rowH, _rowPitch;

        public OnlineScene(GameHost app) : base(app, "Online") { }

        private float Scale => App.Height / 320.0f;

        private void Layout()
        {
            float s = Scale;
            _listX = ListX * s;
            _listY = ListY * s;
            _listW = ListW * s;
            _listH = ListH * s;
            _rowX = _listX + 6f * s;
            _rowW = _listW - 12f * s;
            _rowTop = _listY + 6f * s;
            _rowH = RowH * s;
            _rowPitch = (RowH + RowGap) * s;
        }

        public override void Load()
        {
            Joy.Host.log("[lobby] start...");
            LanDiscovery.Get().Start();

            float s = Scale;
            float lw = App.Width;
            float lh = App.Height;
            Font f24 = App.Assets.FontBig;
            Font f12 = App.Assets.FontSmall;

            _create = MakeBottomButton("创建房间", 0, true, f24, s, lw, lh);
            _join = MakeBottomButton("加入房间", 1, false, f24, s, lw, lh);
            _refresh = MakeBottomButton("刷新", 2, false, f24, s, lw, lh);
            _back = MakeBottomButton("返回", 3, false, f24, s, lw, lh);

            float cx = (lw / s - DOpenRight) * s;
            _directOpen = Bindings.ButtonCreate(App.R2d, cx / lw, (18f * s) / lh,
                (DOpenW * s) / lw, (DOpenH * s) / lh);
            ApplyPaperButton(_directOpen);
            Bindings.ButtonSetTextx(_directOpen, f12, "直连", 2, 0, 0, 0, 255);
            Bindings.ButtonSetTextOffset(_directOpen, 0, 2f * s);

            _ipInput = Bindings.InputboxCreate(App.R2d,
                (DlgIpX * s) / lw, (DlgIpY * s) / lh,
                (DlgIpW * s) / lw, (DlgRowH * s) / lh, f12);
            Bindings.InputboxSetText(_ipInput, App.Settings.ServerIp);

            _portInput = Bindings.InputboxCreate(App.R2d,
                (DlgPortX * s) / lw, (DlgPortY * s) / lh,
                (DlgPortW * s) / lw, (DlgRowH * s) / lh, f12);
            Bindings.InputboxSetText(_portInput,
                App.Settings.ServerPort.ToString(System.Globalization.CultureInfo.InvariantCulture));

            _cancel = MakeDialogButton(DlgCancelX, "取消", false, f24, s, lw, lh);
            _connect = MakeDialogButton(DlgConnectX, "连接", true, f24, s, lw, lh);
            Layout();
        }

        private Button MakeBottomButton(string label, int index, bool dark, Font font,
            float s, float lw, float lh)
        {
            float cx = BtnStart + (BtnW + BtnGap) * index + BtnW * 0.5f;
            float cy = BtnY + BtnH * 0.5f;
            Button b = Bindings.ButtonCreate(App.R2d,
                (cx * s) / lw, (cy * s) / lh, (BtnW * s) / lw, (BtnH * s) / lh);
            if (dark)
            {
                Bindings.ButtonSetNormalColor(b, 40, 40, 48, 255);
                Bindings.ButtonSetHoverColor(b, 64, 64, 74, 255);
                Bindings.ButtonSetPressedColor(b, 24, 24, 30, 255);
                Bindings.ButtonSetTextx(b, font, label, Encoding.UTF8.GetByteCount(label),
                    245, 243, 237, 255);
            }
            else
            {
                ApplyPaperButton(b);
                Bindings.ButtonSetTextx(b, font, label, Encoding.UTF8.GetByteCount(label),
                    0, 0, 0, 255);
            }
            Bindings.ButtonSetTextOffset(b, 0, 3f * s);
            return b;
        }

        private Button MakeDialogButton(float designX, string label, bool dark, Font font,
            float s, float lw, float lh)
        {
            Button b = Bindings.ButtonCreate(App.R2d,
                (designX * s) / lw, (DlgBtnY * s) / lh,
                (DlgBtnW * s) / lw, (DlgBtnH * s) / lh);
            if (dark)
            {
                Bindings.ButtonSetNormalColor(b, 40, 40, 48, 255);
                Bindings.ButtonSetHoverColor(b, 64, 64, 74, 255);
                Bindings.ButtonSetPressedColor(b, 24, 24, 30, 255);
                Bindings.ButtonSetTextx(b, font, label, Encoding.UTF8.GetByteCount(label),
                    245, 243, 237, 255);
            }
            else
            {
                ApplyPaperButton(b);
                Bindings.ButtonSetTextx(b, font, label, Encoding.UTF8.GetByteCount(label),
                    0, 0, 0, 255);
            }
            Bindings.ButtonSetTextOffset(b, 0, 3f * s);
            return b;
        }

        private static void ApplyPaperButton(Button btn)
        {
            if (btn == null) return;
            Bindings.ButtonSetNormalColor(btn, 255, 255, 255, 255);
            Bindings.ButtonSetHoverColor(btn, 232, 234, 240, 255);
            Bindings.ButtonSetPressedColor(btn, 214, 217, 227, 255);
        }

        public override void Update(float dt)
        {
            LanDiscovery.Get().Update();
            var rooms = LanDiscovery.Get().Rooms;
            if (_selected >= rooms.Count) _selected = rooms.Count - 1;
            if (_selected < 0 && rooms.Count > 0) _selected = 0;

            if (App.Input.GetKeyDown(Scancodes.Escape))
                App.Scenes.Change(new MainScene(App));

            if (_directOpened) HandleTyping();
        }

        private void HandleTyping()
        {
            InputSnapshot input = App.Input;
            if (_ipFocused && _ipInput != null)
            {
                if (input.GetKeyDown(Scancodes.Backspace)) Bindings.InputboxBackspace(_ipInput);
                int digit = DigitOf(input);
                if (digit >= 0) Insert(_ipInput, ((char)('0' + digit)).ToString());
                else if (input.GetKeyDown(Scancodes.Period)) Insert(_ipInput, ".");
            }
            if (_portFocused && _portInput != null)
            {
                if (input.GetKeyDown(Scancodes.Backspace)) Bindings.InputboxBackspace(_portInput);
                int digit = DigitOf(input);
                if (digit >= 0) Insert(_portInput, ((char)('0' + digit)).ToString());
            }
        }

        private static void Insert(Inputbox box, string s)
        {
            Bindings.InputboxInsert(box, s, s.Length);
        }

        private static int DigitOf(InputSnapshot input)
        {
            for (int d = 0; d <= 9; d++)
                if (input.GetKeyDown(30 + d)) return d;
            return -1;
        }

        public override void HandleUiEvent(InputSnapshot input)
        {
            bool down = input.MouseLeftDown;
            bool pressed = input.MouseLeft;
            bool released = !pressed && _prevMouseLeft;

            if (_directOpened)
            {
                if (down)
                {
                    bool hitIp = _ipInput != null && Bindings.InputboxIsHovered(_ipInput, input.WindowX, input.WindowY);
                    bool hitPort = _portInput != null && Bindings.InputboxIsHovered(_portInput, input.WindowX, input.WindowY);
                    if (hitIp)
                    {
                        _ipFocused = Bindings.InputboxIsPressed(_ipInput, input.WindowX, input.WindowY);
                        _portFocused = false;
                    }
                    else if (hitPort)
                    {
                        _portFocused = Bindings.InputboxIsPressed(_portInput, input.WindowX, input.WindowY);
                        _ipFocused = false;
                    }
                    else
                    {
                        _ipFocused = false;
                        _portFocused = false;
                        if (_ipInput != null) Bindings.InputboxDefocus(_ipInput);
                        if (_portInput != null) Bindings.InputboxDefocus(_portInput);
                    }

                    if (Hit(_cancel, input)) { _directOpened = false; return; }
                    if (Hit(_connect, input)) { DirectConnect(); return; }

                    float s = Scale;
                    float dx = DlgX * s, dy = DlgY * s;
                    if (input.MouseX < dx || input.MouseX > dx + DlgW * s ||
                        input.MouseY < dy || input.MouseY > dy + DlgH * s)
                        _directOpened = false;
                    return;
                }
                if (released) ClearPressed();
                HoverAll(input);
                _prevMouseLeft = pressed;
                return;
            }

            if (down)
            {
                if (Hit(_create, input))
                    App.Scenes.PostUserEvent(OnlineEvent, OnlineHost);
                else if (Hit(_join, input))
                    JoinSelected();
                else if (Hit(_refresh, input))
                    LanDiscovery.Get().Update();
                else if (Hit(_directOpen, input))
                    _directOpened = true;
                else if (Hit(_back, input))
                    App.Scenes.PostUserEvent(OnlineEvent, OnlineBack);
                else SelectRoomAt(input);
            }
            if (released) ClearPressed();
            HoverAll(input);
            _prevMouseLeft = pressed;
        }

        private static bool Hit(Button btn, InputSnapshot input)
        {
            return btn != null && Bindings.ButtonIsHovered(btn, input.WindowX, input.WindowY);
        }

        private void HoverAll(InputSnapshot input)
        {
            if (_create != null) Bindings.ButtonIsHovered(_create, input.WindowX, input.WindowY);
            if (_join != null) Bindings.ButtonIsHovered(_join, input.WindowX, input.WindowY);
            if (_refresh != null) Bindings.ButtonIsHovered(_refresh, input.WindowX, input.WindowY);
            if (_back != null) Bindings.ButtonIsHovered(_back, input.WindowX, input.WindowY);
            if (_directOpen != null) Bindings.ButtonIsHovered(_directOpen, input.WindowX, input.WindowY);
            if (_cancel != null) Bindings.ButtonIsHovered(_cancel, input.WindowX, input.WindowY);
            if (_connect != null) Bindings.ButtonIsHovered(_connect, input.WindowX, input.WindowY);
        }

        private void ClearPressed()
        {
            if (_create != null) Bindings.ButtonSetPressed(_create, false);
            if (_join != null) Bindings.ButtonSetPressed(_join, false);
            if (_refresh != null) Bindings.ButtonSetPressed(_refresh, false);
            if (_back != null) Bindings.ButtonSetPressed(_back, false);
            if (_directOpen != null) Bindings.ButtonSetPressed(_directOpen, false);
            if (_cancel != null) Bindings.ButtonSetPressed(_cancel, false);
            if (_connect != null) Bindings.ButtonSetPressed(_connect, false);
        }

        private void SelectRoomAt(InputSnapshot input)
        {
            Layout();
            var rooms = LanDiscovery.Get().Rooms;
            int maxRows = (int)(( _listY + _listH - _rowTop) / _rowPitch);
            if (maxRows < 0) maxRows = 0;
            if (input.MouseX < _rowX || input.MouseX > _rowX + _rowW ||
                input.MouseY < _rowTop || input.MouseY > _rowTop + _rowPitch * maxRows) return;
            int idx = (int)((input.MouseY - _rowTop) / _rowPitch);
            if (idx >= 0 && idx < maxRows && idx < rooms.Count) _selected = idx;
        }

        private static string GetInputText(Inputbox box)
        {
            if (box == null) return "";
            int n = Bindings.JoyR2dInputboxGetTextLen(box);
            var sb = new StringBuilder(n);
            for (int i = 0; i < n; i++) sb.Append((char)Bindings.JoyR2dInputboxGetTextAt(box, i));
            return sb.ToString();
        }

        private void JoinSelected()
        {
            var rooms = LanDiscovery.Get().Rooms;
            if (_selected < 0 || _selected >= rooms.Count)
            {
                Joy.Host.log("[lobby] no room selected");
                return;
            }
            RoomInfo r = rooms[_selected];
            App.Settings.ServerIp = r.Ip;
            App.Settings.ServerPort = r.Port;
            App.Settings.Save();
            Joy.Host.log("[lobby] join " + App.Settings.ServerIp + ":" + App.Settings.ServerPort);
            App.Scenes.PostUserEvent(OnlineEvent, OnlineClient);
        }

        private void DirectConnect()
        {
            string ip = GetInputText(_ipInput);
            string portText = GetInputText(_portInput);
            if (!int.TryParse(portText, out int port) || ip.Length == 0 || port <= 0 || port > 65535)
            {
                Joy.Host.log("[lobby] direct connect invalid ip/port");
                return;
            }
            App.Settings.ServerIp = ip;
            App.Settings.ServerPort = port;
            App.Settings.Save();
            _directOpened = false;
            Joy.Host.log("[lobby] direct connect " + ip + ":" + port);
            App.Scenes.PostUserEvent(OnlineEvent, OnlineClient);
        }

        public override void Render()
        {
            float s = Scale;
            float w = App.Width;
            float h = App.Height;
            Font f24 = App.Assets.FontBig;
            Font f12 = App.Assets.FontSmall;

            Painter.Fill(App, 0f, 0f, w, h, 238, 234, 226);
            Painter.Fill(App, 0f, 0f, w, BandH * s, 40, 40, 48);
            DrawText(f24, "联机大厅", 16f * s, 6f * s, 245, 243, 237);

            Layout();
            var rooms = LanDiscovery.Get().Rooms;
            DrawRoomList(s, rooms, f12);
            DrawDetailPanel(s, w, rooms, f24, f12);

            if (_directOpen != null) Bindings.ButtonDraw(_directOpen);
            if (_create != null) Bindings.ButtonDraw(_create);
            if (_join != null) Bindings.ButtonDraw(_join);
            if (_refresh != null) Bindings.ButtonDraw(_refresh);
            if (_back != null) Bindings.ButtonDraw(_back);

            if (_directOpened) DrawDialog(s, f24, f12);
        }

        private void DrawRoomList(float s, System.Collections.Generic.IReadOnlyList<RoomInfo> rooms, Font f12)
        {
            Painter.Fill(App, _listX + 2f * s, _listY + 2f * s, _listW, _listH, 0, 0, 0, 22);
            Painter.Fill(App, _listX, _listY, _listW, _listH, 250, 248, 242);
            Painter.Stroke(App, _listX, _listY, _listW, _listH, 150, 146, 138);

            int maxRows = (int)((_listY + _listH - _rowTop) / _rowPitch);
            if (maxRows < 0) maxRows = 0;
            if (rooms.Count == 0)
            {
                DrawText(f12, "暂无房间", _listX + 12f * s, _listY + _listH * 0.5f - 10f * s, 150, 146, 138);
                return;
            }
            for (int i = 0; i < rooms.Count && i < maxRows; i++)
            {
                float rx = _rowX;
                float ry = _rowTop + _rowPitch * i;
                bool sel = i == _selected;
                Painter.Fill(App, rx + 2f * s, ry + 2f * s, _rowW, _rowH, 0, 0, 0, 30);
                Painter.Fill(App, rx, ry, _rowW, _rowH,
                    sel ? 38 : 176, sel ? 38 : 172, sel ? 46 : 164);
                float bt = sel ? 2.5f * s : 1f * s;
                Painter.Fill(App, rx + bt, ry + bt, _rowW - 2f * bt, _rowH - 2f * bt, 252, 250, 244);
                if (sel) Painter.Fill(App, rx + bt, ry + bt, 4f * s, _rowH - 2f * bt, 200, 60, 50);

                RoomInfo r = rooms[i];
                DrawText(f12, r.Name, rx + 12f * s, ry + 5f * s,
                    sel ? 28 : 40, sel ? 28 : 40, sel ? 32 : 45);
                DrawText(f12, r.Ip + ":" + r.Port, rx + 12f * s, ry + 24f * s, 120, 120, 128);
                string count = r.Players + "/" + r.MaxPlayers;
                int cw = Bindings.JoyR2dTextMeasureW(App.R2d, f12, count, Encoding.UTF8.GetByteCount(count));
                DrawText(f12, count, rx + _rowW - 10f * s - cw, ry + 5f * s, 120, 120, 128);
            }
        }

        private void DrawDetailPanel(float s, float w,
            System.Collections.Generic.IReadOnlyList<RoomInfo> rooms, Font f24, Font f12)
        {
            float px = PanelX * s;
            float py = PanelY * s;
            float pw = w - px - 12f * s;
            float ph = PanelH * s;
            Painter.Fill(App, px + 3f * s, py + 3f * s, pw, ph, 0, 0, 0, 26);
            Painter.Fill(App, px, py, pw, ph, 250, 248, 242);
            Painter.Stroke(App, px, py, pw, ph, 150, 146, 138);

            RoomInfo sel = _selected >= 0 && _selected < rooms.Count ? rooms[_selected] : null;
            if (sel != null)
            {
                DrawText(f24, sel.Name, px + 10f * s, py + 10f * s, 28, 28, 32);
                DrawText(f12, "主机  " + sel.Ip + ":" + sel.Port, px + 10f * s, py + 48f * s, 90, 90, 98);
                DrawText(f12, "人数  " + sel.Players + "/" + sel.MaxPlayers, px + 10f * s, py + 68f * s, 90, 90, 98);
                DrawText(f12, "地图  " + sel.MapId, px + 10f * s, py + 88f * s, 90, 90, 98);
            }
            else
                DrawText(f12, "选择左侧房间查看详情", px + 10f * s, py + 20f * s, 150, 146, 138);
            DrawText(f12, "同网段房主开房后自动出现", px + 10f * s, py + 190f * s, 165, 161, 152);
        }

        private void DrawDialog(float s, Font f24, Font f12)
        {
            Painter.Fill(App, 0f, 0f, App.Width, App.Height, 0, 0, 0, 120);
            float dx = DlgX * s, dy = DlgY * s;
            Painter.Fill(App, dx + 3f * s, dy + 3f * s, DlgW * s, DlgH * s, 0, 0, 0, 40);
            Painter.Fill(App, dx, dy, DlgW * s, DlgH * s, 250, 248, 242);
            Painter.Stroke(App, dx, dy, DlgW * s, DlgH * s, 150, 146, 138);

            DrawText(f24, "直连服务器", (DlgX + 16f) * s, (DlgY + 12f) * s, 28, 28, 32);
            DrawText(f12, "IP 地址", (DlgX + 16f) * s, (DlgY + 49f) * s, 90, 90, 98);
            DrawText(f12, "端口", (DlgX + 16f) * s, (DlgY + 87f) * s, 90, 90, 98);
            if (_ipInput != null) Bindings.InputboxDraw(_ipInput);
            if (_portInput != null) Bindings.InputboxDraw(_portInput);
            if (_cancel != null) Bindings.ButtonDraw(_cancel);
            if (_connect != null) Bindings.ButtonDraw(_connect);
        }

        private void DrawText(Font font, string text, float x, float y, int r, int g, int b)
        {
            if (font == null) return;
            Bindings.JtextPrintx(App.R2d, font, text, Encoding.UTF8.GetByteCount(text),
                (uint)r, (uint)g, (uint)b, 255u, x, y);
        }

        public override void Destroy()
        {
            LanDiscovery.Get().Stop();
            Free(_create, Bindings.ButtonDestroy);
            Free(_join, Bindings.ButtonDestroy);
            Free(_refresh, Bindings.ButtonDestroy);
            Free(_back, Bindings.ButtonDestroy);
            Free(_directOpen, Bindings.ButtonDestroy);
            Free(_cancel, Bindings.ButtonDestroy);
            Free(_connect, Bindings.ButtonDestroy);
            Free(_ipInput, Bindings.InputboxDestroy);
            Free(_portInput, Bindings.InputboxDestroy);
        }

        private static void Free<T>(T obj, Action<T> destroy)
        {
            if (obj == null) return;
            GC.SuppressFinalize(obj);
            destroy(obj);
        }
    }
}
