using System;
using Joy.Api;
using JoyGame.Config;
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

        private const float BandH = 32f;
        private const float ListX = 16f;
        private const float ListY = 40f;
        private const float ListW = 176f;
        private const float ListH = 224f;
        private const float RowH = 40f;
        private const float RowGap = 8f;
        private const float PanelX = 208f;
        private const float PanelY = 40f;
        private const float PanelH = 224f;
        private const float BtnY = 280f;
        private const float BtnH = 32f;
        private const float BtnW = 104f;
        private const float BtnGap = 8f;
        private const float BtnStart = 24f;
        private const float DOpenW = 64f;
        private const float DOpenH = 24f;
        private const float DOpenRight = 48f;
        private const float DlgX = 96f;
        private const float DlgY = 80f;
        private const float DlgW = 288f;
        private const float DlgH = 160f;
        private const float DlgIpX = 160f;
        private const float DlgIpY = 128f;
        private const float DlgIpW = 208f;
        private const float DlgRowH = 32f;
        private const float DlgPortX = 160f;
        private const float DlgPortY = 168f;
        private const float DlgPortW = 112f;
        private const float DlgBtnY = 208f;
        private const float DlgBtnW = 96f;
        private const float DlgBtnH = 32f;
        private const float DlgCancelX = 176f;
        private const float DlgConnectX = 304f;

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
            _listX = ListX * s + App.UiOffsetX;
            _listY = ListY * s;
            _listW = ListW * s;
            _listH = ListH * s;
            _rowX = _listX + 8f * s;
            _rowW = _listW - 16f * s;
            _rowTop = _listY + 8f * s;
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

            _create = MakeBottomButton("创建房间", 0, f24, s, lw, lh);
            _join = MakeBottomButton("加入房间", 1, f24, s, lw, lh);
            _refresh = MakeBottomButton("刷新", 2, f24, s, lw, lh);
            _back = MakeBottomButton("返回", 3, f24, s, lw, lh);

            float cx = (lw / s - DOpenRight) * s;
            _directOpen = Bindings.ButtonCreate(App.R2d, cx / lw, (16f * s) / lh,
                (DOpenW * s) / lw, (DOpenH * s) / lh);
            Painter.ApplyPaperButton(_directOpen);
            Bindings.ButtonSetTextx(_directOpen, f12, "直连",
                UiPalette.InkR, UiPalette.InkG, UiPalette.InkB, 255);
            Bindings.ButtonSetTextOffset(_directOpen, 0, 2f * s);

            _ipInput = Bindings.InputboxCreate(App.R2d,
                (DlgIpX * s + App.UiOffsetX) / lw, (DlgIpY * s) / lh,
                (DlgIpW * s) / lw, (DlgRowH * s) / lh, f12);
            Bindings.InputboxSetText(_ipInput, App.Settings.ServerIp);

            _portInput = Bindings.InputboxCreate(App.R2d,
                (DlgPortX * s + App.UiOffsetX) / lw, (DlgPortY * s) / lh,
                (DlgPortW * s) / lw, (DlgRowH * s) / lh, f12);
            Bindings.InputboxSetText(_portInput,
                App.Settings.ServerPort.ToString(System.Globalization.CultureInfo.InvariantCulture));

            _cancel = MakeDialogButton(DlgCancelX, "取消", f24, s, lw, lh);
            _connect = MakeDialogButton(DlgConnectX, "连接", f24, s, lw, lh);
            Layout();
        }

        private Button MakeBottomButton(string label, int index, Font font,
            float s, float lw, float lh)
        {
            float cx = BtnStart + (BtnW + BtnGap) * index + BtnW * 0.5f + App.UiOffsetX;
            float cy = BtnY + BtnH * 0.5f;
            Button b = Bindings.ButtonCreate(App.R2d,
                (cx * s) / lw, (cy * s) / lh, (BtnW * s) / lw, (BtnH * s) / lh);
            Painter.ApplyPaperButton(b);
            Bindings.ButtonSetTextx(b, font, label,
                UiPalette.InkR, UiPalette.InkG, UiPalette.InkB, 255);
            Bindings.ButtonSetTextOffset(b, 0, 2f * s);
            return b;
        }

        private Button MakeDialogButton(float designX, string label, Font font,
            float s, float lw, float lh)
        {
            Button b = Bindings.ButtonCreate(App.R2d,
                (designX * s + App.UiOffsetX) / lw, (DlgBtnY * s) / lh,
                (DlgBtnW * s) / lw, (DlgBtnH * s) / lh);
            Painter.ApplyPaperButton(b);
            Bindings.ButtonSetTextx(b, font, label,
                UiPalette.InkR, UiPalette.InkG, UiPalette.InkB, 255);
            Bindings.ButtonSetTextOffset(b, 0, 2f * s);
            return b;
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
            string typed = input.TakeTypedText();
            if (_ipFocused && _ipInput != null)
            {
                if (input.GetKeyWasPressed(Scancodes.Backspace)) Bindings.InputboxBackspace(_ipInput);
                if (typed.Length > 0)
                {
                    for (int i = 0; i < typed.Length; i++)
                    {
                        char ch = typed[i];
                        if ((ch >= '0' && ch <= '9') || ch == '.') Insert(_ipInput, ch.ToString());
                    }
                }
                else
                {
                    int digit = DigitOf(input);
                    if (digit >= 0) Insert(_ipInput, ((char)('0' + digit)).ToString());
                    else if (input.GetKeyWasPressed(Scancodes.Period)) Insert(_ipInput, ".");
                }
            }
            if (_portFocused && _portInput != null)
            {
                if (input.GetKeyWasPressed(Scancodes.Backspace)) Bindings.InputboxBackspace(_portInput);
                if (typed.Length > 0)
                {
                    for (int i = 0; i < typed.Length; i++)
                        if (typed[i] >= '0' && typed[i] <= '9') Insert(_portInput, typed[i].ToString());
                }
                else
                {
                    int digit = DigitOf(input);
                    if (digit >= 0) Insert(_portInput, ((char)('0' + digit)).ToString());
                }
            }
        }

        private static void Insert(Inputbox box, string s)
        {
            Bindings.InputboxInsert(box, s);
        }

        private static int DigitOf(InputSnapshot input)
        {
            for (int d = 0; d <= 9; d++)
                if (input.GetKeyWasPressed(30 + d)) return d;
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
                        // Blur 只清焦点、不收起键盘：切框时键盘要保持（见 jr2d 的 IME 竞态说明）
                        if (_portInput != null) Bindings.InputboxBlur(_portInput);
                        if (_ipFocused) input.ShowSoftKeyboard();
                        else input.HideSoftKeyboard();
                    }
                    else if (hitPort)
                    {
                        _portFocused = Bindings.InputboxIsPressed(_portInput, input.WindowX, input.WindowY);
                        _ipFocused = false;
                        if (_ipInput != null) Bindings.InputboxBlur(_ipInput);
                        if (_portFocused) input.ShowSoftKeyboard();
                        else input.HideSoftKeyboard();
                    }
                    else
                    {
                        _ipFocused = false;
                        _portFocused = false;
                        input.HideSoftKeyboard();
                        if (_ipInput != null) Bindings.InputboxDefocus(_ipInput);
                        if (_portInput != null) Bindings.InputboxDefocus(_portInput);
                    }

                    if (Hit(_cancel, input)) { CloseDirect(); return; }
                    if (Hit(_connect, input)) { CloseDirect(); DirectConnect(); return; }

                    float s = Scale;
                    float dx = DlgX * s + App.UiOffsetX, dy = DlgY * s;
                    if (input.MouseX < dx || input.MouseX > dx + DlgW * s ||
                        input.MouseY < dy || input.MouseY > dy + DlgH * s)
                        CloseDirect();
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
            // 控件内部存的是 UTF-8 字节，按 UTF-8 整体解码（逐字节 (char) 会破坏多字节字符）
            return Bindings.InputboxGetText(box) ?? "";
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

        /// <summary>关闭直连对话框：清焦点并收起软键盘（否则键盘会悬在大厅上）。</summary>
        private void CloseDirect()
        {
            _directOpened = false;
            _ipFocused = false;
            _portFocused = false;
            App.Input.HideSoftKeyboard();
        }

        public override void Render()
        {
            float s = Scale;
            float w = App.Width;
            float h = App.Height;
            Font f24 = App.Assets.FontBig;
            Font f12 = App.Assets.FontSmall;

            Painter.Fill(App, 0f, 0f, w, h,
                         UiPalette.PaperR, UiPalette.PaperG, UiPalette.PaperB);
            Painter.DrawPaperGrid(App, GameConfig.PixelsPerCell * s, 90);
            Painter.Fill(App, 0f, 0f, w, BandH * s,
                         UiPalette.SlateR, UiPalette.SlateG, UiPalette.SlateB);
            DrawText(f24, "联机大厅", 16f * s, 4f * s,
                     UiPalette.OnDarkR, UiPalette.OnDarkG, UiPalette.OnDarkB);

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
            Painter.Fill(App, _listX + 2f * s, _listY + 2f * s, _listW, _listH,
                         UiPalette.InkR, UiPalette.InkG, UiPalette.InkB, 22);
            Painter.Fill(App, _listX, _listY, _listW, _listH,
                         UiPalette.CardR, UiPalette.CardG, UiPalette.CardB);
            Painter.Stroke(App, _listX, _listY, _listW, _listH,
                           UiPalette.LineR, UiPalette.LineG, UiPalette.LineB);
            Painter.DrawGridRect(App, _listX, _listY, _listW, _listH,
                                 GameConfig.PixelsPerCell * s, 60);

            int maxRows = (int)((_listY + _listH - _rowTop) / _rowPitch);
            if (maxRows < 0) maxRows = 0;
            if (rooms.Count == 0)
            {
                DrawText(f12, "暂无房间", _listX + 12f * s, _listY + _listH * 0.5f - 10f * s,
                    UiPalette.MutedTextR, UiPalette.MutedTextG, UiPalette.MutedTextB);
                return;
            }
            for (int i = 0; i < rooms.Count && i < maxRows; i++)
            {
                float rx = _rowX;
                float ry = _rowTop + _rowPitch * i;
                bool sel = i == _selected;
                Painter.Fill(App, rx + 2f * s, ry + 2f * s, _rowW, _rowH,
                             UiPalette.InkR, UiPalette.InkG, UiPalette.InkB, 30);
                Painter.Fill(App, rx, ry, _rowW, _rowH,
                    sel ? UiPalette.InkR : UiPalette.LineR,
                    sel ? UiPalette.InkG : UiPalette.LineG,
                    sel ? UiPalette.InkB : UiPalette.LineB);
                float bt = sel ? 2.5f * s : 1f * s;
                Painter.Fill(App, rx + bt, ry + bt, _rowW - 2f * bt, _rowH - 2f * bt,
                             UiPalette.CardR, UiPalette.CardG, UiPalette.CardB);
                if (sel) Painter.Fill(App, rx + bt, ry + bt, 4f * s, _rowH - 2f * bt,
                                      UiPalette.AccentR, UiPalette.AccentG, UiPalette.AccentB);

                RoomInfo r = rooms[i];
                DrawText(f12, r.Name, rx + 8f * s, ry + 8f * s,
                    sel ? UiPalette.InkR : UiPalette.TextR,
                    sel ? UiPalette.InkG : UiPalette.TextG,
                    sel ? UiPalette.InkB : UiPalette.TextB);
                DrawText(f12, r.Ip + ":" + r.Port, rx + 8f * s, ry + 24f * s,
                    UiPalette.MutedTextR, UiPalette.MutedTextG, UiPalette.MutedTextB);
                string count = r.Players + "/" + r.MaxPlayers;
                int cw = Bindings.JoyR2dTextMeasureW(App.R2d, f12, count);
                DrawText(f12, count, rx + _rowW - 10f * s - cw, ry + 8f * s,
                    UiPalette.MutedTextR, UiPalette.MutedTextG, UiPalette.MutedTextB);
            }
        }

        private void DrawDetailPanel(float s, float w,
            System.Collections.Generic.IReadOnlyList<RoomInfo> rooms, Font f24, Font f12)
        {
            float px = PanelX * s;
            float py = PanelY * s;
            float pw = w - px - 16f * s;
            float ph = PanelH * s;
            Painter.Fill(App, px + 3f * s, py + 3f * s, pw, ph,
                         UiPalette.InkR, UiPalette.InkG, UiPalette.InkB, 26);
            Painter.Fill(App, px, py, pw, ph,
                         UiPalette.CardR, UiPalette.CardG, UiPalette.CardB);
            Painter.Stroke(App, px, py, pw, ph,
                           UiPalette.LineR, UiPalette.LineG, UiPalette.LineB);
            Painter.DrawGridRect(App, px, py, pw, ph,
                                 GameConfig.PixelsPerCell * s, 60);

            RoomInfo sel = _selected >= 0 && _selected < rooms.Count ? rooms[_selected] : null;
            if (sel != null)
            {
                DrawText(f24, sel.Name, px + 16f * s, py + 12f * s,
                    UiPalette.InkR, UiPalette.InkG, UiPalette.InkB);
                DrawText(f12, "主机  " + sel.Ip + ":" + sel.Port, px + 16f * s, py + 48f * s,
                    UiPalette.TextR, UiPalette.TextG, UiPalette.TextB);
                DrawText(f12, "人数  " + sel.Players + "/" + sel.MaxPlayers, px + 16f * s, py + 80f * s,
                    UiPalette.TextR, UiPalette.TextG, UiPalette.TextB);
                DrawText(f12, "地图  " + sel.MapId, px + 16f * s, py + 112f * s,
                    UiPalette.TextR, UiPalette.TextG, UiPalette.TextB);
            }
            else
                DrawText(f12, "选择左侧房间查看详情", px + 16f * s, py + 24f * s,
                    UiPalette.MutedTextR, UiPalette.MutedTextG, UiPalette.MutedTextB);
            DrawText(f12, "同网段房主开房后自动出现", px + 16f * s, py + 192f * s,
                UiPalette.MutedTextR, UiPalette.MutedTextG, UiPalette.MutedTextB);
        }

        private void DrawDialog(float s, Font f24, Font f12)
        {
            Painter.Fill(App, 0f, 0f, App.Width, App.Height,
                         UiPalette.SlateR, UiPalette.SlateG, UiPalette.SlateB, 120);
            float dx = DlgX * s + App.UiOffsetX, dy = DlgY * s;
            Painter.Fill(App, dx + 3f * s, dy + 3f * s, DlgW * s, DlgH * s,
                         UiPalette.InkR, UiPalette.InkG, UiPalette.InkB, 40);
            Painter.Fill(App, dx, dy, DlgW * s, DlgH * s,
                         UiPalette.CardR, UiPalette.CardG, UiPalette.CardB);
            Painter.Stroke(App, dx, dy, DlgW * s, DlgH * s,
                           UiPalette.LineR, UiPalette.LineG, UiPalette.LineB);
            Painter.DrawGridRect(App, dx, dy, DlgW * s, DlgH * s,
                                 GameConfig.PixelsPerCell * s, 60);

            DrawText(f24, "直连服务器", (DlgX + 16f) * s + App.UiOffsetX, (DlgY + 12f) * s,
                UiPalette.InkR, UiPalette.InkG, UiPalette.InkB);
            DrawText(f12, "IP 地址", (DlgX + 16f) * s + App.UiOffsetX, (DlgY + 48f) * s,
                UiPalette.TextR, UiPalette.TextG, UiPalette.TextB);
            DrawText(f12, "端口", (DlgX + 16f) * s + App.UiOffsetX, (DlgY + 88f) * s,
                UiPalette.TextR, UiPalette.TextG, UiPalette.TextB);
            if (_ipInput != null) Bindings.InputboxDraw(_ipInput);
            if (_portInput != null) Bindings.InputboxDraw(_portInput);
            if (_cancel != null) Bindings.ButtonDraw(_cancel);
            if (_connect != null) Bindings.ButtonDraw(_connect);
        }

        private void DrawText(Font font, string text, float x, float y, int r, int g, int b)
        {
            if (font == null) return;
            Bindings.JtextPrintx(App.R2d, font, text,
                (uint)r, (uint)g, (uint)b, 255u, x, y);
        }

        public override void Destroy()
        {
            App.Input.HideSoftKeyboard();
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
