using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Joy.Api;
using JoyGame.Config;
using JoyGame.Runtime;

namespace JoyGame.Scenes
{
    internal enum GameModeKind
    {
        Single = 0,
        Host = 1,
        Client = 2,
        Server = 3,
    }

    /// <summary>
    /// 模板 scenes/character_select_scene.cpp/.h 的 C# 移植：
    /// 左侧可滚动角色列表 + 右侧大立绘/属性详情 + 昵称输入框 + 开始/返回按钮。
    /// 后续场景（LevelSelect / Loading / Online）尚未移植，确认按钮先记录选择并打日志。
    /// </summary>
    internal sealed class CharacterSelectScene : Scene
    {
        private const int MaxCharacters = 16;
        private const float BandH = 36f;
        private const float ListX = 12f;
        private const float ListY = 44f;
        private const float ListW = 150f;
        private const float ListH = 264f;
        private const float RowH = 56f;
        private const float RowSpacing = 62f;
        private const float PanelX = 174f;
        private const float PanelY = 44f;
        private const float PanelW = 294f;
        private const float PanelH = 264f;
        private const float PreviewX = 182f;
        private const float PreviewY = 52f;
        private const float PreviewW = 278f;
        private const float PreviewH = 130f;

        private readonly GameModeKind _mode;
        private readonly Button[] _cards = new Button[MaxCharacters];
        private readonly float[] _cardX = new float[MaxCharacters];
        private readonly float[] _cardY = new float[MaxCharacters];
        private readonly Dictionary<string, Image> _images = new Dictionary<string, Image>();

        private Button _confirm;
        private Button _back;
        private Inputbox _nickname;
        private Scrollview _cardView;

        private int _selected;
        private int _hovered = -1;
        private int _pressRow = -1;
        private bool _scrollDragging;
        private float _dragLastY;
        private float _dragMoved;
        private bool _scrollConsumed;
        private bool _prevMouseLeft;
        private bool _nicknameFocused;

        public CharacterSelectScene(GameHost app, GameModeKind mode) : base(app, "CharSelect")
        {
            _mode = mode;
        }

        private float Scale => App.Height / 320.0f;

        public override void Load()
        {
            Joy.Host.log("[character select scene] start...");
            Font font24 = App.Assets.FontBig;
            int n = Math.Min(CharacterCatalog.All.Count, MaxCharacters);
            float s = Scale;
            float lw = App.Width;
            float lh = App.Height;

            _cardView = Bindings.ScrollviewCreate(App.R2d, 0f, 0f, 1f, 1f);
            if (_cardView != null)
            {
                Bindings.ScrollviewSetViewPx(_cardView, ListX * s, ListY * s, ListW * s, ListH * s);
                Bindings.ScrollviewSetContent(_cardView, ListW * s,
                    (ListY + 4f + n * RowSpacing + 8f) * s);
            }

            for (int i = 0; i < n; i++)
            {
                float cxPx = (ListX + ListW * 0.5f) * s;
                float cyPx = (ListY + 4f + i * RowSpacing + RowH * 0.5f) * s;
                _cards[i] = Bindings.ButtonCreate(App.R2d, cxPx / lw, cyPx / lh,
                    (ListW * s) / lw, (RowH * s) / lh);
                ApplyPaperButton(_cards[i]);
                _cardX[i] = ListX * s;
                _cardY[i] = (ListY + 4f + i * RowSpacing) * s;
            }
            ApplyCardScroll();

            _selected = App.SelectedCharId >= 0 && App.SelectedCharId < n ? App.SelectedCharId : 0;
            EnsureSelectedVisible();

            float ixPx = lw - 150f * s;
            _nickname = Bindings.InputboxCreate(App.R2d, ixPx / lw, (8f * s) / lh,
                (126f * s) / lw, (24f * s) / lh, font24);
            Bindings.InputboxSetText(_nickname, App.SelectedNickname);

            float cx = lw - 82f * s;
            _confirm = Bindings.ButtonCreate(App.R2d, cx / lw, (286f * s) / lh,
                (116f * s) / lw, (32f * s) / lh);
            ApplyPaperButton(_confirm);
            Bindings.ButtonSetTextOffset(_confirm, 0, 3f * s);
            Bindings.ButtonSetTextx(_confirm, font24, "开始游戏",
                Encoding.UTF8.GetByteCount("开始游戏"), 0, 0, 0, 255);

            cx = 230f * s;
            _back = Bindings.ButtonCreate(App.R2d, cx / lw, (286f * s) / lh,
                (96f * s) / lw, (32f * s) / lh);
            ApplyPaperButton(_back);
            Bindings.ButtonSetTextOffset(_back, 0, 3f * s);
            Bindings.ButtonSetTextx(_back, font24, "返回",
                Encoding.UTF8.GetByteCount("返回"), 0, 0, 0, 255);
        }

        private static void ApplyPaperButton(Button btn)
        {
            if (btn == null) return;
            Bindings.ButtonSetNormalColor(btn, 255, 255, 255, 255);
            Bindings.ButtonSetHoverColor(btn, 232, 234, 240, 255);
            Bindings.ButtonSetPressedColor(btn, 214, 217, 227, 255);
        }

        private void ApplyCardScroll()
        {
            if (_cardView == null) return;
            float off = Bindings.ScrollviewGetOffsetY(_cardView);
            int n = Math.Min(CharacterCatalog.All.Count, MaxCharacters);
            for (int i = 0; i < n; i++)
            {
                _cardY[i] = (ListY + 4f + i * RowSpacing) * Scale + off;
                if (_cards[i] != null) Bindings.ButtonSetPosition(_cards[i], _cardX[i], _cardY[i]);
            }
        }

        private void EnsureSelectedVisible()
        {
            if (_cardView == null) return;
            int n = Math.Min(CharacterCatalog.All.Count, MaxCharacters);
            if (_selected < 0 || _selected >= n) return;

            float s = Scale;
            float off = Bindings.ScrollviewGetOffsetY(_cardView);
            float viewTop = ListY * s;
            float viewBot = (ListY + ListH) * s;
            float rowTop = (ListY + 4f + _selected * RowSpacing) * s + off;
            float rowBot = rowTop + RowH * s;
            if (rowTop < viewTop) off += viewTop - rowTop;
            else if (rowBot > viewBot) off -= rowBot - viewBot;
            Bindings.ScrollviewSetOffset(_cardView, 0f, off);
            Bindings.ScrollviewClamp(_cardView);
            ApplyCardScroll();
        }

        public override void HandleUiEvent(InputSnapshot input)
        {
            bool pressed = input.MouseLeft;
            bool down = input.MouseLeftDown;
            bool released = !pressed && _prevMouseLeft;

            HandleScroll(input, down, pressed, released);
            HandleNickname(input, down);

            int n = Math.Min(CharacterCatalog.All.Count, MaxCharacters);
            if (down)
            {
                _hovered = -1;
                for (int i = 0; i < n; i++)
                {
                    if (_cards[i] != null && Bindings.ButtonIsHovered(_cards[i], input.WindowX, input.WindowY))
                    {
                        _hovered = i;
                        _pressRow = i;
                        Bindings.ButtonSetPressed(_cards[i], true);
                        break;
                    }
                }

                if (!_scrollConsumed && _confirm != null &&
                    Bindings.ButtonIsHovered(_confirm, input.WindowX, input.WindowY)) Confirm();
                else if (!_scrollConsumed && _back != null &&
                    Bindings.ButtonIsHovered(_back, input.WindowX, input.WindowY)) GoBack();
            }

            if (released)
            {
                if (!_scrollConsumed && _pressRow >= 0)
                {
                    Button card = _cards[_pressRow];
                    if (card != null && Bindings.ButtonIsHovered(card, input.WindowX, input.WindowY))
                    {
                        _selected = _pressRow;
                        App.SelectedCharId = _selected;
                    }
                }
                _pressRow = -1;
                for (int i = 0; i < n; i++) if (_cards[i] != null) Bindings.ButtonSetPressed(_cards[i], false);
                if (_confirm != null) Bindings.ButtonSetPressed(_confirm, false);
                if (_back != null) Bindings.ButtonSetPressed(_back, false);
                _scrollConsumed = false;
            }

            if (!down && pressed)
            {
                _hovered = -1;
                for (int i = 0; i < n; i++)
                    if (_cards[i] != null && Bindings.ButtonIsHovered(_cards[i], input.WindowX, input.WindowY))
                        _hovered = i;
                if (_confirm != null) Bindings.ButtonIsHovered(_confirm, input.WindowX, input.WindowY);
                if (_back != null) Bindings.ButtonIsHovered(_back, input.WindowX, input.WindowY);
            }
            _prevMouseLeft = pressed;
        }

        private void HandleScroll(InputSnapshot input, bool down, bool pressed, bool released)
        {
            if (_cardView == null) return;
            if (down)
            {
                _scrollDragging = Bindings.ScrollviewHit(_cardView, input.WindowX, input.WindowY);
                _dragLastY = input.MouseY;
                _dragMoved = 0f;
            }
            else if (_scrollDragging && pressed)
            {
                float dy = input.MouseY - _dragLastY;
                _dragLastY = input.MouseY;
                float off = Bindings.ScrollviewGetOffsetY(_cardView) + dy;
                Bindings.ScrollviewSetOffset(_cardView, 0f, off);
                Bindings.ScrollviewClamp(_cardView);
                _dragMoved += Math.Abs(dy);
                ApplyCardScroll();
            }
            else if (released && _scrollDragging)
            {
                _scrollConsumed = _dragMoved > 6f;
                _scrollDragging = false;
            }
        }

        private void HandleNickname(InputSnapshot input, bool down)
        {
            if (_nickname == null) return;
            if (down)
            {
                _nicknameFocused = Bindings.InputboxIsPressed(_nickname, input.WindowX, input.WindowY);
                if (!_nicknameFocused) Bindings.InputboxDefocus(_nickname);
            }
            if (!_nicknameFocused) return;

            if (input.GetKeyDown(Scancodes.Backspace))
                Bindings.InputboxBackspace(_nickname);

            for (int sc = 4; sc <= 29; sc++)
            {
                if (!input.GetKeyDown(sc)) continue;
                string s = ((char)('a' + (sc - 4))).ToString();
                Bindings.InputboxInsert(_nickname, s, s.Length);
            }
            for (int d = 0; d <= 9; d++)
            {
                if (!input.GetKeyDown(30 + d)) continue;
                string s = ((char)('0' + d)).ToString();
                Bindings.InputboxInsert(_nickname, s, s.Length);
            }
            if (input.GetKeyDown(Scancodes.Space))
                Bindings.InputboxInsert(_nickname, " ", 1);
        }

        private void Confirm()
        {
            int len = Bindings.JoyR2dInputboxGetTextLen(_nickname);
            var sb = new StringBuilder(len);
            for (int i = 0; i < len; i++) sb.Append((char)Bindings.JoyR2dInputboxGetTextAt(_nickname, i));
            string nick = sb.ToString().TrimStart(' ', '\t');
            if (nick.Length == 0) nick = "玩家";
            App.SelectedNickname = nick;
            App.SelectedCharId = _selected;

            // 模板：客户端跳过选关直接进 Loading；其余进 LevelSelect。
            if (_mode == GameModeKind.Client)
                App.Scenes.RequestTransition(new LoadingScene(App, _mode));
            else
                App.Scenes.RequestTransition(new LevelSelectScene(App, _mode));
        }

        private void GoBack()
        {
            if (_mode == GameModeKind.Single)
                App.Scenes.RequestTransition(new MainScene(App));
            else
                Joy.Host.log("[charselect] mode=" + _mode + " -> Online (not ported yet)");
        }

        public override void Render()
        {
            float s = Scale;
            float w = App.Width;
            float h = App.Height;

            Painter.Fill(App, 0f, 0f, w, h, 238, 234, 226);
            Painter.Fill(App, 0f, 0f, w, BandH * s, 40, 40, 48);
            DrawText(App.Assets.FontBig, "选择角色", 16f * s, 6f * s, 245, 243, 237);
            DrawText(App.Assets.FontBig, "昵称", 278f * s, 8f * s, 245, 243, 237);

            if (_nickname != null) Bindings.InputboxDraw(_nickname);

            ApplyCardScroll();
            if (_cardView != null) Bindings.ScrollviewBegin(_cardView);
            int n = Math.Min(CharacterCatalog.All.Count, MaxCharacters);
            for (int i = 0; i < n; i++) DrawCard(i);
            if (_cardView != null) Bindings.ScrollviewEnd(_cardView);

            DrawPreviewPanel(_selected);
            if (_confirm != null) Bindings.ButtonDraw(_confirm);
            if (_back != null) Bindings.ButtonDraw(_back);
        }

        private void DrawCard(int i)
        {
            CharacterDef cd = CharacterCatalog.Get(i);
            float s = Scale;
            float x = _cardX[i];
            float y = _cardY[i];
            float w = ListW * s;
            float h = RowH * s;
            bool sel = i == _selected;
            bool hov = i == _hovered;

            if (sel) Painter.Fill(App, x + 3f * s, y + 3f * s, w, h, 0, 0, 0, 40);
            Painter.Fill(App, x, y, w, h,
                         sel ? 38 : (hov ? 120 : 176),
                         sel ? 38 : (hov ? 120 : 172),
                         sel ? 46 : (hov ? 128 : 164));
            float bt = sel ? 2.5f * s : (hov ? 1.5f * s : 1f * s);
            Painter.Fill(App, x + bt, y + bt, w - 2f * bt, h - 2f * bt, 252, 250, 244);
            if (sel) Painter.Fill(App, x + bt, y + bt, 4f * s, h - 2f * bt, 200, 60, 50);

            float th = 34f * s;
            float tx = x + 10f * s;
            float ty = y + (h - th) * 0.5f;
            Painter.Fill(App, tx, ty, th, th, 236, 232, 224);
            Painter.Stroke(App, tx, ty, th, th, 150, 146, 138);
            DrawAvatar(cd, tx + th * 0.5f, ty + th * 0.5f, 30f);

            DrawText(App.Assets.FontBig, cd.Name, x + 54f * s, y + (h - 24f * s) * 0.5f,
                     sel ? 28 : 40, sel ? 28 : 40, sel ? 32 : 45);

            int cr = (int)((cd.Color >> 16) & 0xFF);
            int cg = (int)((cd.Color >> 8) & 0xFF);
            int cb = (int)(cd.Color & 0xFF);
            Painter.Fill(App, x + w - 14f * s, y + h * 0.5f - 3f * s, 6f * s, 6f * s, cr, cg, cb);
        }

        private void DrawPreviewPanel(int index)
        {
            int n = Math.Min(CharacterCatalog.All.Count, MaxCharacters);
            if (index < 0 || index >= n) return;
            CharacterDef cd = CharacterCatalog.Get(index);
            float s = Scale;
            float px = PanelX * s;
            float py = PanelY * s;
            float pw = App.Width - px - 12f * s;
            if (pw < PanelW * s) pw = PanelW * s;
            float ph = PanelH * s;

            Painter.Fill(App, px + 3f * s, py + 3f * s, pw, ph, 0, 0, 0, 26);
            Painter.Fill(App, px, py, pw, ph, 250, 248, 242);
            Painter.Stroke(App, px, py, pw, ph, 150, 146, 138);

            float vx = PreviewX * s;
            float vy = PreviewY * s;
            float vw = px + pw - 8f * s - vx;
            if (vw < PreviewW * s) vw = PreviewW * s;
            float vh = PreviewH * s;
            Painter.Fill(App, vx, vy, vw, vh, 236, 232, 224);
            Painter.Stroke(App, vx, vy, vw, vh, 190, 186, 178);

            int cr = (int)((cd.Color >> 16) & 0xFF);
            int cg = (int)((cd.Color >> 8) & 0xFF);
            int cb = (int)(cd.Color & 0xFF);
            Painter.Fill(App, vx, vy, 4f * s, vh, cr, cg, cb);
            DrawAvatar(cd, vx + vw * 0.5f, vy + vh * 0.5f, 88f);

            DrawText(App.Assets.FontBig, cd.Name, (PanelX + 8f) * s, 190f * s, 28, 28, 32);
            DrawText(App.Assets.FontSmall, "血量 " + cd.MaxHp.ToString(CultureInfo.InvariantCulture),
                     (PanelX + 8f) * s, 222f * s, 90, 90, 98);
            DrawText(App.Assets.FontSmall,
                     "移速 " + cd.MoveSpeed.ToString("0.0", CultureInfo.InvariantCulture) + " m/s",
                     (PanelX + 126f) * s, 222f * s, 90, 90, 98);

            WeaponDef wd = string.IsNullOrEmpty(cd.Weapon) ? null : WeaponCatalog.FindByName(cd.Weapon);
            DrawText(App.Assets.FontSmall, "武器 " + (wd != null ? wd.Name : "空手"),
                     (PanelX + 8f) * s, 240f * s, 90, 90, 98);
            DrawText(App.Assets.FontSmall, "定位 " + RoleText(cd, wd),
                     (PanelX + 8f) * s, 254f * s, 110, 110, 118);
        }

        private static string RoleText(CharacterDef cd, WeaponDef wd)
        {
            if (wd == null) return "空手";
            if (wd.Kind == 1) return cd.MaxHp >= 120 ? "近战 · 重装" : "近战 · 均衡";
            return cd.MoveSpeed >= 6.0f ? "远程 · 游走" : "远程 · 输出";
        }

        private void DrawAvatar(CharacterDef cd, float cx, float cy, float designH)
        {
            string path = cd.AnimPath("idle");
            if (string.IsNullOrEmpty(path)) return;
            Image img;
            if (!_images.TryGetValue(path, out img))
            {
                try { img = Bindings.ImageCreate(App.R2d, path); }
                catch (InvalidOperationException) { img = null; }
                _images[path] = img;
            }
            if (img == null) return;
            float ih = Bindings.JoyR2dGetImageSizeH(img);
            if (ih <= 0f) return;
            float baseScale = Scale;
            float scale = designH * baseScale / ih;
            Bindings.JoyR2dImageDrawExScalar(img, 0f, 0f, ih, ih,
                cx, cy, 0f, scale, scale, ih * 0.5f, ih * 0.5f);
        }

        private void DrawText(Font font, string text, float x, float y, int r, int g, int b)
        {
            if (font == null) return;
            Bindings.JtextPrintx(App.R2d, font, text, Encoding.UTF8.GetByteCount(text),
                (uint)r, (uint)g, (uint)b, 255u, x, y);
        }

        public override void Destroy()
        {
            Free(_cardView, Bindings.ScrollviewDestroy);
            Free(_nickname, Bindings.InputboxDestroy);
            Free(_confirm, Bindings.ButtonDestroy);
            Free(_back, Bindings.ButtonDestroy);
            for (int i = 0; i < MaxCharacters; i++) Free(_cards[i], Bindings.ButtonDestroy);
            foreach (Image img in _images.Values) Free(img, Bindings.ImageDestroy);
            _images.Clear();
        }

        private static void Free<T>(T obj, Action<T> destroy)
        {
            if (obj == null) return;
            GC.SuppressFinalize(obj);
            destroy(obj);
        }
    }
}
