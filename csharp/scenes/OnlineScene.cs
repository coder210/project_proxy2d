using System;
using ProjectProxy2D.Config;
using ProjectProxy2D.Audio;
using ProjectProxy2D.Input;
using ProjectProxy2D.Net;
using ProjectProxy2D.Render;
using Button = Sloth.R2d.Button;
using Font = Sloth.R2d.Font;
using Inputbox = Sloth.R2d.Inputbox;
using R2d = Sloth.R2d.R2dRenderer;
using Scene = Sloth.Scene.Scene;

namespace ProjectProxy2D.Scenes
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

        // 以下常量与模板 online_scene.cpp 的布局常量一一对应。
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
        private const float BtnY = 278f;
        private const float BtnH = 34f;
        private const float BtnW = 108f;
        private const float BtnGap = 6f;
        private const float BtnStart = 20f;
        private const float DOpenW = 68f;
        private const float DOpenH = 30f;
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
        private const float DlgBtnH = 34f;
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
        private int _lastRoomCount = -1;
        private int _layoutWidth;

        private float _listX, _listY, _listW, _listH;
        private float _rowX, _rowW, _rowTop, _rowH, _rowPitch;

        public OnlineScene(GameApp app) : base(app, "Online") { }

        private float Scale => App.Height / 320.0f;

        private void Layout()
        {
            float s = Scale;
            _listX = ListX * s + App.UiOffsetX;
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
            Sloth.Host.log("[lobby] start...");
            LanDiscovery.Get().Start();

            _layoutWidth = App.Width;
            CreateControls();
            Layout();
        }

        public override void Relayout()
        {
            if (_layoutWidth == App.Width) return;
            _layoutWidth = App.Width;

            string ipText = _ipInput != null
                ? Sloth.R2d.Inputbox.GetText(_ipInput) : App.Settings.ServerIp;
            string portText = _portInput != null
                ? Sloth.R2d.Inputbox.GetText(_portInput)
                : App.Settings.ServerPort.ToString(System.Globalization.CultureInfo.InvariantCulture);
            bool ipFocused = _ipFocused;
            bool portFocused = _portFocused;

            DestroyControls();
            CreateControls();
            Layout();
            _prevMouseLeft = false;

            Sloth.R2d.Inputbox.SetText(_ipInput, ipText ?? App.Settings.ServerIp);
            Sloth.R2d.Inputbox.SetText(_portInput, portText ?? string.Empty);
            _ipFocused = ipFocused;
            _portFocused = portFocused;
            if (ipFocused) Sloth.R2d.Inputbox.Focus(_ipInput);
            if (portFocused) Sloth.R2d.Inputbox.Focus(_portInput);
        }

        private void CreateControls()
        {
            float s = Scale;
            float lw = App.Width;
            float lh = App.Height;
            Font f24 = App.Content.FontBig;
            Font f12 = App.Content.FontSmall;

            // 四个底部按钮风格统一，均为纸白按钮。
            _create = MakeBottomButton("创建房间", 0, f24, s, lw, lh, false);
            _join = MakeBottomButton("加入房间", 1, f24, s, lw, lh, false);
            _refresh = MakeBottomButton("刷新", 2, f24, s, lw, lh, false);
            _back = MakeBottomButton("返回", 3, f24, s, lw, lh, false);

            float cx = (lw / s - DOpenRight) * s;
            _directOpen = Sloth.R2d.Button.Create(App.R2d, cx / lw, (18f * s) / lh,
                (DOpenW * s) / lw, (DOpenH * s) / lh);
            Painter.ApplyTexturedButton(App, _directOpen);
            Sloth.R2d.Button.SetTextx(_directOpen, f12, "直连",
                UiPalette.DeepInkR, UiPalette.DeepInkG, UiPalette.DeepInkB, 255);
            Sloth.R2d.Button.SetTextOffset(_directOpen, 0, 0f);

            _ipInput = Sloth.R2d.Inputbox.Create(App.R2d,
                (DlgIpX * s + App.UiOffsetX) / lw, (DlgIpY * s) / lh,
                (DlgIpW * s) / lw, (DlgRowH * s) / lh, f12);
            Sloth.R2d.Inputbox.SetText(_ipInput, App.Settings.ServerIp);

            _portInput = Sloth.R2d.Inputbox.Create(App.R2d,
                (DlgPortX * s + App.UiOffsetX) / lw, (DlgPortY * s) / lh,
                (DlgPortW * s) / lw, (DlgRowH * s) / lh, f12);
            Sloth.R2d.Inputbox.SetText(_portInput,
                App.Settings.ServerPort.ToString(System.Globalization.CultureInfo.InvariantCulture));

            _cancel = MakeDialogButton(DlgCancelX, "取消", f24, s, lw, lh, false);
            _connect = MakeDialogButton(DlgConnectX, "连接", f24, s, lw, lh, true);
        }

        private Button MakeBottomButton(string label, int index, Font font,
            float s, float lw, float lh, bool dark)
        {
            float cx = BtnStart + (BtnW + BtnGap) * index + BtnW * 0.5f + App.UiOffsetX;
            float cy = BtnY + BtnH * 0.5f;
            Button b = Sloth.R2d.Button.Create(App.R2d,
                (cx * s) / lw, (cy * s) / lh, (BtnW * s) / lw, (BtnH * s) / lh);
            if (dark) PaintDarkButton(b, font, label);
            else PaintPaperButton(b, font, label);
            // 按钮高 34px、九宫格底图上下约 2px 圆角边，24px 文字垂直居中即可，不再下沉。
            Sloth.R2d.Button.SetTextOffset(b, 0, 0f);
            return b;
        }

        private Button MakeDialogButton(float designX, string label, Font font,
            float s, float lw, float lh, bool dark)
        {
            Button b = Sloth.R2d.Button.Create(App.R2d,
                (designX * s + App.UiOffsetX) / lw, (DlgBtnY * s) / lh,
                (DlgBtnW * s) / lw, (DlgBtnH * s) / lh);
            if (dark) PaintDarkButton(b, font, label);
            else PaintPaperButton(b, font, label);
            Sloth.R2d.Button.SetTextOffset(b, 0, 0f);
            return b;
        }

        /// <summary>模板深色主按钮：40/64/24 三态 + 米白文字（font24），同样使用九宫格底图着色。</summary>
        private void PaintDarkButton(Button b, Font font, string label)
        {
            Sloth.R2d.Button.SetNormalColor(b, 40, 40, 48, 255);
            Sloth.R2d.Button.SetHoverColor(b, 64, 64, 74, 255);
            Sloth.R2d.Button.SetPressedColor(b, 24, 24, 30, 255);
            Sloth.R2d.Button.SetTextx(b, font, label, 245, 243, 237, 255);
            Painter.ApplyButtonTexture(App, b);
        }

        /// <summary>模板纸白按钮：白/浅灰蓝三态 + 深墨文字，九宫格底图着色。</summary>
        private void PaintPaperButton(Button b, Font font, string label)
        {
            Painter.ApplyTexturedButton(App, b);
            Sloth.R2d.Button.SetTextx(b, font, label,
                UiPalette.DeepInkR, UiPalette.DeepInkG, UiPalette.DeepInkB, 255);
        }

        public override void Update(float dt)
        {
            LanDiscovery.Get().Update();
            var rooms = LanDiscovery.Get().Rooms;
            // 房间数量变化时打一条日志，方便排查广播/收包是否正常（每秒心跳不刷屏）。
            if (rooms.Count != _lastRoomCount)
            {
                _lastRoomCount = rooms.Count;
                Sloth.Host.log("[lobby] rooms=" + rooms.Count);
            }
            if (_selected >= rooms.Count) _selected = rooms.Count - 1;
            if (_selected < 0 && rooms.Count > 0) _selected = 0;

            if (!App.Input.IsComposing && App.Input.GetKeyDown(Scancodes.Escape))
                App.Scenes.Change(new MainScene(App));

            if (_directOpened) HandleTyping();
        }

        private void HandleTyping()
        {
            InputFrame input = App.Input;
            string typed = input.TakeTypedText();
            if (typed.Length == 0 && input.IsComposing) return;
            if (_ipFocused && _ipInput != null)
            {
                if (input.GetKeyWasPressed(Scancodes.Backspace)) Sloth.R2d.Inputbox.Backspace(_ipInput);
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
                if (input.GetKeyWasPressed(Scancodes.Backspace)) Sloth.R2d.Inputbox.Backspace(_portInput);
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
            Sloth.R2d.Inputbox.Insert(box, s);
        }

        private static int DigitOf(InputFrame input)
        {
            for (int d = 0; d <= 9; d++)
                if (input.GetKeyWasPressed(Scancodes.DigitKey(d))) return d;
            return -1;
        }

        public override void HandleUiEvent(InputFrame input)
        {
            bool down = input.MouseLeftDown;
            bool pressed = input.MouseLeft;
            bool released = !pressed && _prevMouseLeft;

            if (_directOpened)
            {
                if (down)
                {
                    bool hitIp = _ipInput != null && Sloth.R2d.Inputbox.IsHovered(_ipInput, input.WindowX, input.WindowY);
                    bool hitPort = _portInput != null && Sloth.R2d.Inputbox.IsHovered(_portInput, input.WindowX, input.WindowY);
                    if (hitIp)
                    {
                        _ipFocused = Sloth.R2d.Inputbox.IsPressed(_ipInput, input.WindowX, input.WindowY);
                        _portFocused = false;
                        // Blur 只清焦点、不收起键盘：切框时键盘要保持（见 jr2d 的 IME 竞态说明）
                        if (_portInput != null) Sloth.R2d.Inputbox.Blur(_portInput);
                        if (_ipFocused) { input.ShowSoftKeyboard(); App.Audio.PlayUi(UiSoundKind.Tap); }
                        else input.HideSoftKeyboard();
                    }
                    else if (hitPort)
                    {
                        _portFocused = Sloth.R2d.Inputbox.IsPressed(_portInput, input.WindowX, input.WindowY);
                        _ipFocused = false;
                        if (_ipInput != null) Sloth.R2d.Inputbox.Blur(_ipInput);
                        if (_portFocused) { input.ShowSoftKeyboard(); App.Audio.PlayUi(UiSoundKind.Tap); }
                        else input.HideSoftKeyboard();
                    }
                    else
                    {
                        _ipFocused = false;
                        _portFocused = false;
                        input.HideSoftKeyboard();
                        if (_ipInput != null) Sloth.R2d.Inputbox.Defocus(_ipInput);
                        if (_portInput != null) Sloth.R2d.Inputbox.Defocus(_portInput);
                    }

                    if (Hit(_cancel, input))
                    {
                        App.Audio.PlayUi(UiSoundKind.Click);
                        CloseDirect();
                        return;
                    }
                    if (Hit(_connect, input))
                    {
                        App.Audio.PlayUi(UiSoundKind.Click);
                        CloseDirect();
                        DirectConnect();
                        return;
                    }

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
                {
                    App.Audio.PlayUi(UiSoundKind.Click);
                    App.Scenes.PostUserEvent(OnlineEvent, OnlineHost);
                }
                else if (Hit(_join, input))
                {
                    App.Audio.PlayUi(UiSoundKind.Click);
                    JoinSelected();
                }
                else if (Hit(_refresh, input))
                {
                    App.Audio.PlayUi(UiSoundKind.Click);
                    LanDiscovery.Get().Update();
                }
                else if (Hit(_directOpen, input))
                {
                    App.Audio.PlayUi(UiSoundKind.Click);
                    _directOpened = true;
                }
                else if (Hit(_back, input))
                {
                    App.Audio.PlayUi(UiSoundKind.Click);
                    App.Scenes.PostUserEvent(OnlineEvent, OnlineBack);
                }
                else SelectRoomAt(input);
            }
            if (released) ClearPressed();
            HoverAll(input);
            _prevMouseLeft = pressed;
        }

        private static bool Hit(Button btn, InputFrame input)
        {
            return btn != null && Sloth.R2d.Button.IsHovered(btn, input.WindowX, input.WindowY);
        }

        private void HoverAll(InputFrame input)
        {
            if (_create != null) Sloth.R2d.Button.IsHovered(_create, input.WindowX, input.WindowY);
            if (_join != null) Sloth.R2d.Button.IsHovered(_join, input.WindowX, input.WindowY);
            if (_refresh != null) Sloth.R2d.Button.IsHovered(_refresh, input.WindowX, input.WindowY);
            if (_back != null) Sloth.R2d.Button.IsHovered(_back, input.WindowX, input.WindowY);
            if (_directOpen != null) Sloth.R2d.Button.IsHovered(_directOpen, input.WindowX, input.WindowY);
            if (_cancel != null) Sloth.R2d.Button.IsHovered(_cancel, input.WindowX, input.WindowY);
            if (_connect != null) Sloth.R2d.Button.IsHovered(_connect, input.WindowX, input.WindowY);
        }

        private void ClearPressed()
        {
            if (_create != null) Sloth.R2d.Button.SetPressed(_create, false);
            if (_join != null) Sloth.R2d.Button.SetPressed(_join, false);
            if (_refresh != null) Sloth.R2d.Button.SetPressed(_refresh, false);
            if (_back != null) Sloth.R2d.Button.SetPressed(_back, false);
            if (_directOpen != null) Sloth.R2d.Button.SetPressed(_directOpen, false);
            if (_cancel != null) Sloth.R2d.Button.SetPressed(_cancel, false);
            if (_connect != null) Sloth.R2d.Button.SetPressed(_connect, false);
        }

        private void SelectRoomAt(InputFrame input)
        {
            Layout();
            var rooms = LanDiscovery.Get().Rooms;
            int maxRows = (int)(( _listY + _listH - _rowTop) / _rowPitch);
            if (maxRows < 0) maxRows = 0;
            if (input.MouseX < _rowX || input.MouseX > _rowX + _rowW ||
                input.MouseY < _rowTop || input.MouseY > _rowTop + _rowPitch * maxRows) return;
            int idx = (int)((input.MouseY - _rowTop) / _rowPitch);
            if (idx >= 0 && idx < maxRows && idx < rooms.Count)
            {
                if (_selected != idx) App.Audio.PlayUi(UiSoundKind.Click);
                _selected = idx;
            }
        }

        private static string GetInputText(Inputbox box)
        {
            if (box == null) return "";
            // 控件内部存的是 UTF-8 字节，按 UTF-8 整体解码（逐字节 (char) 会破坏多字节字符）
            return Sloth.R2d.Inputbox.GetText(box) ?? "";
        }

        private void JoinSelected()
        {
            var rooms = LanDiscovery.Get().Rooms;
            if (_selected < 0 || _selected >= rooms.Count)
            {
                Sloth.Host.log("[lobby] no room selected");
                return;
            }
            RoomInfo r = rooms[_selected];
            App.Settings.ServerIp = r.Ip;
            App.Settings.ServerPort = r.Port;
            // 地图由房主决定，客户端必须用同一张地图才能确定性锁步。
            if (r.MapId > 0) App.SelectedLevel = r.MapId;
            App.Settings.Save();
            Sloth.Host.log("[lobby] join " + App.Settings.ServerIp + ":" + App.Settings.ServerPort);
            App.Scenes.PostUserEvent(OnlineEvent, OnlineClient);
        }

        private void DirectConnect()
        {
            string ip = GetInputText(_ipInput);
            string portText = GetInputText(_portInput);
            if (!int.TryParse(portText, out int port) || ip.Length == 0 || port <= 0 || port > 65535)
            {
                Sloth.Host.log("[lobby] direct connect invalid ip/port");
                return;
            }
            App.Settings.ServerIp = ip;
            App.Settings.ServerPort = port;
            App.Settings.Save();
            _directOpened = false;
            Sloth.Host.log("[lobby] direct connect " + ip + ":" + port);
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
            Font f24 = App.Content.FontBig;
            Font f12 = App.Content.FontSmall;

            // 模板 online_scene.cpp：米色纸底 + 顶部墨色标题带（文字 y=6）。
            Painter.Fill(App, 0f, 0f, w, h,
                         UiPalette.PageBeigeR, UiPalette.PageBeigeG, UiPalette.PageBeigeB);
            Painter.Fill(App, 0f, 0f, w, BandH * s,
                         UiPalette.SlateR, UiPalette.SlateG, UiPalette.SlateB);
            DrawText(f24, "联机大厅", 16f * s, 6f * s,
                     UiPalette.OnDarkR, UiPalette.OnDarkG, UiPalette.OnDarkB);

            Layout();
            var rooms = LanDiscovery.Get().Rooms;
            DrawRoomList(s, rooms, f12);
            DrawDetailPanel(s, w, rooms, f24, f12);

            if (_directOpen != null) Sloth.R2d.Button.Draw(_directOpen);
            if (_create != null) Sloth.R2d.Button.Draw(_create);
            if (_join != null) Sloth.R2d.Button.Draw(_join);
            if (_refresh != null) Sloth.R2d.Button.Draw(_refresh);
            if (_back != null) Sloth.R2d.Button.Draw(_back);

            if (_directOpened) DrawDialog(s, f24, f12);
        }

        private void DrawRoomList(float s, System.Collections.Generic.IReadOnlyList<RoomInfo> rooms, Font f12)
        {
            Painter.Fill(App, _listX + 2f * s, _listY + 2f * s, _listW, _listH, 0, 0, 0, 22);
            Painter.Fill(App, _listX, _listY, _listW, _listH,
                         UiPalette.PanelFillR, UiPalette.PanelFillG, UiPalette.PanelFillB);
            Painter.Stroke(App, _listX, _listY, _listW, _listH,
                           UiPalette.PanelLineR, UiPalette.PanelLineG, UiPalette.PanelLineB);

            int maxRows = (int)((_listY + _listH - _rowTop) / _rowPitch);
            if (maxRows < 0) maxRows = 0;
            if (rooms.Count == 0)
            {
                DrawText(f12, "暂无房间", _listX + 12f * s, _listY + _listH * 0.5f - 10f * s,
                    UiPalette.HintInkR, UiPalette.HintInkG, UiPalette.HintInkB);
                return;
            }
            for (int i = 0; i < rooms.Count && i < maxRows; i++)
            {
                float rx = _rowX;
                float ry = _rowTop + _rowPitch * i;
                bool sel = i == _selected;
                Painter.Fill(App, rx + 2f * s, ry + 2f * s, _rowW, _rowH, 0, 0, 0, 30);
                Painter.Fill(App, rx, ry, _rowW, _rowH,
                    sel ? UiPalette.SelFrameR : UiPalette.RowLineR,
                    sel ? UiPalette.SelFrameG : UiPalette.RowLineG,
                    sel ? UiPalette.SelFrameB : UiPalette.RowLineB);
                float bt = sel ? 2.5f * s : 1f * s;
                Painter.Fill(App, rx + bt, ry + bt, _rowW - 2f * bt, _rowH - 2f * bt,
                             UiPalette.CardR, UiPalette.CardG, UiPalette.CardB);
                if (sel) Painter.Fill(App, rx + bt, ry + bt, 4f * s, _rowH - 2f * bt,
                                      UiPalette.CinnabarR, UiPalette.CinnabarG, UiPalette.CinnabarB);

                RoomInfo r = rooms[i];
                DrawText(f12, r.Name, rx + 12f * s, ry + 5f * s,
                    sel ? UiPalette.DeepInkR : UiPalette.DeepInk2R,
                    sel ? UiPalette.DeepInkG : UiPalette.DeepInk2G,
                    sel ? UiPalette.DeepInkB : UiPalette.DeepInk2B);
                DrawText(f12, r.Ip + ":" + r.Port, rx + 12f * s, ry + 24f * s,
                    UiPalette.MetaInkR, UiPalette.MetaInkG, UiPalette.MetaInkB);
                string count = r.Players + "/" + r.MaxPlayers;
                int cw = Sloth.R2d.R2dRenderer.TextMeasureW(App.R2d, f12, count);
                DrawText(f12, count, rx + _rowW - 10f * s - cw, ry + 5f * s,
                    UiPalette.MetaInkR, UiPalette.MetaInkG, UiPalette.MetaInkB);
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
            Painter.Fill(App, px, py, pw, ph,
                         UiPalette.PanelFillR, UiPalette.PanelFillG, UiPalette.PanelFillB);
            Painter.Stroke(App, px, py, pw, ph,
                           UiPalette.PanelLineR, UiPalette.PanelLineG, UiPalette.PanelLineB);

            RoomInfo sel = _selected >= 0 && _selected < rooms.Count ? rooms[_selected] : null;
            if (sel != null)
            {
                DrawText(f24, sel.Name, px + 10f * s, py + 10f * s,
                    UiPalette.DeepInkR, UiPalette.DeepInkG, UiPalette.DeepInkB);
                DrawText(f12, "主机  " + sel.Ip + ":" + sel.Port, px + 10f * s, py + 48f * s,
                    UiPalette.SubInkR, UiPalette.SubInkG, UiPalette.SubInkB);
                DrawText(f12, "人数  " + sel.Players + "/" + sel.MaxPlayers, px + 10f * s, py + 68f * s,
                    UiPalette.SubInkR, UiPalette.SubInkG, UiPalette.SubInkB);
                DrawText(f12, "地图  " + sel.MapId, px + 10f * s, py + 88f * s,
                    UiPalette.SubInkR, UiPalette.SubInkG, UiPalette.SubInkB);
            }
            else
                DrawText(f12, "选择左侧房间查看详情", px + 10f * s, py + 20f * s,
                    UiPalette.HintInkR, UiPalette.HintInkG, UiPalette.HintInkB);
            DrawText(f12, "同网段房主开房后自动出现", px + 10f * s, py + 190f * s,
                UiPalette.TipInkR, UiPalette.TipInkG, UiPalette.TipInkB);
        }

        private void DrawDialog(float s, Font f24, Font f12)
        {
            Painter.Fill(App, 0f, 0f, App.Width, App.Height, 0, 0, 0, 120);
            float dx = DlgX * s + App.UiOffsetX, dy = DlgY * s;
            Painter.Fill(App, dx + 3f * s, dy + 3f * s, DlgW * s, DlgH * s, 0, 0, 0, 40);
            Painter.Fill(App, dx, dy, DlgW * s, DlgH * s,
                         UiPalette.PanelFillR, UiPalette.PanelFillG, UiPalette.PanelFillB);
            Painter.Stroke(App, dx, dy, DlgW * s, DlgH * s,
                           UiPalette.PanelLineR, UiPalette.PanelLineG, UiPalette.PanelLineB);

            DrawText(f24, "直连服务器", (DlgX + 16f) * s + App.UiOffsetX, (DlgY + 12f) * s,
                UiPalette.DeepInkR, UiPalette.DeepInkG, UiPalette.DeepInkB);
            DrawText(f12, "IP 地址", (DlgX + 16f) * s + App.UiOffsetX, (DlgY + 49f) * s,
                UiPalette.SubInkR, UiPalette.SubInkG, UiPalette.SubInkB);
            DrawText(f12, "端口", (DlgX + 16f) * s + App.UiOffsetX, (DlgY + 87f) * s,
                UiPalette.SubInkR, UiPalette.SubInkG, UiPalette.SubInkB);
            if (_ipInput != null) Sloth.R2d.Inputbox.Draw(_ipInput);
            if (_portInput != null) Sloth.R2d.Inputbox.Draw(_portInput);
            if (_cancel != null) Sloth.R2d.Button.Draw(_cancel);
            if (_connect != null) Sloth.R2d.Button.Draw(_connect);
        }

        private void DrawText(Font font, string text, float x, float y, int r, int g, int b)
        {
            if (font == null) return;
            Sloth.R2d.Text.Printx(App.R2d, font, text,
                (uint)r, (uint)g, (uint)b, 255u, x, y);
        }

        public override void Destroy()
        {
            App.Input.HideSoftKeyboard();
            LanDiscovery.Get().Stop();
            DestroyControls();
        }

        private void DestroyControls()
        {
            Free(_create, Sloth.R2d.Button.Destroy);
            Free(_join, Sloth.R2d.Button.Destroy);
            Free(_refresh, Sloth.R2d.Button.Destroy);
            Free(_back, Sloth.R2d.Button.Destroy);
            Free(_directOpen, Sloth.R2d.Button.Destroy);
            Free(_cancel, Sloth.R2d.Button.Destroy);
            Free(_connect, Sloth.R2d.Button.Destroy);
            Free(_ipInput, Sloth.R2d.Inputbox.Destroy);
            Free(_portInput, Sloth.R2d.Inputbox.Destroy);
            _create = null;
            _join = null;
            _refresh = null;
            _back = null;
            _directOpen = null;
            _cancel = null;
            _connect = null;
            _ipInput = null;
            _portInput = null;
        }

        private static void Free<T>(T obj, Action<T> destroy)
        {
            if (obj == null) return;
            GC.SuppressFinalize(obj);
            destroy(obj);
        }
    }
}
