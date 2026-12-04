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
        // 全部按 16px 网格对齐，视觉语言与游戏场景地图一致。
        private const float BandH = 32f;
        private const float ListX = 16f;
        private const float ListY = 48f;
        private const float ListW = 144f;
        private const float ListH = 256f;
        private const float RowH = 48f;
        private const float RowSpacing = 64f;
        private const float PanelX = 176f;
        private const float PanelY = 48f;
        private const float PanelW = 288f;
        private const float PanelH = 256f;
        private const float PreviewX = 192f;
        private const float PreviewY = 64f;
        private const float PreviewW = 256f;
        private const float PreviewH = 128f;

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
                Bindings.ScrollviewSetViewPx(_cardView, ListX * s + App.UiOffsetX, ListY * s, ListW * s, ListH * s);
                Bindings.ScrollviewSetContent(_cardView, ListW * s,
                    (ListY + n * RowSpacing + 8f) * s);
            }

            for (int i = 0; i < n; i++)
            {
                float cxPx = (ListX + ListW * 0.5f) * s + App.UiOffsetX;
                float cyPx = (ListY + i * RowSpacing + RowH * 0.5f) * s;
                _cards[i] = Bindings.ButtonCreate(App.R2d, cxPx / lw, cyPx / lh,
                    (ListW * s) / lw, (RowH * s) / lh);
                ApplyPaperButton(_cards[i]);
                _cardX[i] = ListX * s + App.UiOffsetX;
                _cardY[i] = (ListY + i * RowSpacing) * s;
            }
            ApplyCardScroll();

            _selected = App.SelectedCharId >= 0 && App.SelectedCharId < n ? App.SelectedCharId : 0;
            EnsureSelectedVisible();

            float ixPx = lw - 144f * s;
            _nickname = Bindings.InputboxCreate(App.R2d, ixPx / lw, (4f * s) / lh,
                (128f * s) / lw, (24f * s) / lh, font24);
            Bindings.InputboxSetText(_nickname, App.SelectedNickname);

            float cx = lw - 80f * s;
            _confirm = Bindings.ButtonCreate(App.R2d, cx / lw, (286f * s) / lh,
                (112f * s) / lw, (32f * s) / lh);
            ApplyPaperButton(_confirm);
            Bindings.ButtonSetTextOffset(_confirm, 0, 3f * s);
            Bindings.ButtonSetTextx(_confirm, font24, "开始游戏",
                UiPalette.InkR, UiPalette.InkG, UiPalette.InkB, 255);

            cx = 224f * s + App.UiOffsetX;
            _back = Bindings.ButtonCreate(App.R2d, cx / lw, (286f * s) / lh,
                (96f * s) / lw, (32f * s) / lh);
            ApplyPaperButton(_back);
            Bindings.ButtonSetTextOffset(_back, 0, 3f * s);
            Bindings.ButtonSetTextx(_back, font24, "返回",
                UiPalette.InkR, UiPalette.InkG, UiPalette.InkB, 255);
        }

        private static void ApplyPaperButton(Button btn)
        {
            if (btn == null) return;
            Bindings.ButtonSetNormalColor(btn, UiPalette.CardR, UiPalette.CardG, UiPalette.CardB, 255);
            Bindings.ButtonSetHoverColor(btn, UiPalette.ButtonHoverR, UiPalette.ButtonHoverG, UiPalette.ButtonHoverB, 255);
            Bindings.ButtonSetPressedColor(btn, UiPalette.ButtonPressedR, UiPalette.ButtonPressedG, UiPalette.ButtonPressedB, 255);
        }

        private void ApplyCardScroll()
        {
            if (_cardView == null) return;
            float off = Bindings.ScrollviewGetOffsetY(_cardView);
            int n = Math.Min(CharacterCatalog.All.Count, MaxCharacters);
            for (int i = 0; i < n; i++)
            {
                _cardY[i] = (ListY + i * RowSpacing) * Scale + off;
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
            float rowTop = (ListY + _selected * RowSpacing) * s + off;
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
                if (_nicknameFocused) input.ShowSoftKeyboard();
                else
                {
                    Bindings.InputboxDefocus(_nickname);
                    input.HideSoftKeyboard();
                }
            }
            if (!_nicknameFocused) return;

            if (input.GetKeyWasPressed(Scancodes.Backspace))
                Bindings.InputboxBackspace(_nickname);

            // 软键盘/IME：安卓没有可轮询的字符按键，只能读本帧提交的文字。
            string typed = input.TakeTypedText();
            if (typed.Length > 0)
            {
                StringBuilder sb = new StringBuilder(typed.Length);
                for (int i = 0; i < typed.Length; i++)
                    if (typed[i] >= ' ' && typed[i] != '\x7f') sb.Append(typed[i]);
                if (sb.Length > 0) Bindings.InputboxInsert(_nickname, sb.ToString());
                return;
            }

            for (int sc = 4; sc <= 29; sc++)
            {
                if (!input.GetKeyWasPressed(sc)) continue;
                string s = ((char)('a' + (sc - 4))).ToString();
                Bindings.InputboxInsert(_nickname, s);
            }
            for (int d = 0; d <= 9; d++)
            {
                if (!input.GetKeyWasPressed(30 + d)) continue;
                string s = ((char)('0' + d)).ToString();
                Bindings.InputboxInsert(_nickname, s);
            }
            if (input.GetKeyWasPressed(Scancodes.Space))
                Bindings.InputboxInsert(_nickname, " ");
        }

        private void Confirm()
        {
            // 输入框里存的是 UTF-8 字节，必须整体按 UTF-8 解码；
            // 逐字节 (char) 转换会把中文拆成 U+00E7 之类，存回去再编码就成乱码。
            string nick = (Bindings.InputboxGetText(_nickname) ?? string.Empty).TrimStart(' ', '\t');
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

            Painter.Fill(App, 0f, 0f, w, h,
                         UiPalette.PaperR, UiPalette.PaperG, UiPalette.PaperB);
            // 与游戏场景同尺寸的地图网格，让菜单页不是纯表单底。
            Painter.DrawPaperGrid(App, GameConfig.PixelsPerCell * s, 90);
            Painter.Fill(App, 0f, 0f, w, BandH * s,
                         UiPalette.SlateR, UiPalette.SlateG, UiPalette.SlateB, 220);
            DrawText(App.Assets.FontBig, "选择角色", 16f * s, 6f * s, UiPalette.OnDarkR, UiPalette.OnDarkG, UiPalette.OnDarkB);
            DrawText(App.Assets.FontBig, "昵称", 288f * s, 8f * s, UiPalette.OnDarkR, UiPalette.OnDarkG, UiPalette.OnDarkB);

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

            if (sel) Painter.Fill(App, x + 3f * s, y + 3f * s, w, h,
                                  UiPalette.InkR, UiPalette.InkG, UiPalette.InkB, 40);
            Painter.Fill(App, x, y, w, h,
                         sel ? UiPalette.InkR : (hov ? UiPalette.MutedTextR : UiPalette.LineR),
                         sel ? UiPalette.InkG : (hov ? UiPalette.MutedTextG : UiPalette.LineG),
                         sel ? UiPalette.InkB : (hov ? UiPalette.MutedTextB : UiPalette.LineB));
            float bt = sel ? 2.5f * s : (hov ? 1.5f * s : 1f * s);
            Painter.Fill(App, x + bt, y + bt, w - 2f * bt, h - 2f * bt,
                         UiPalette.CardR, UiPalette.CardG, UiPalette.CardB);
            // 选中标记改成墨绿墙块，避免卡通红条。
            if (sel) Painter.Fill(App, x + bt, y + bt, 4f * s, h - 2f * bt,
                                  UiPalette.InkR, UiPalette.InkG, UiPalette.InkB);

            float th = 32f * s;
            float tx = x + 8f * s;
            float ty = y + (h - th) * 0.5f;
            Painter.Fill(App, tx, ty, th, th,
                         UiPalette.PaperR, UiPalette.PaperG, UiPalette.PaperB);
            Painter.Stroke(App, tx, ty, th, th,
                           UiPalette.InkR, UiPalette.InkG, UiPalette.InkB, 120);
            DrawAvatar(cd, tx + th * 0.5f, ty + th * 0.5f, 28f);

            DrawText(App.Assets.FontBig, cd.Name, x + 48f * s, y + (h - 24f * s) * 0.5f,
                     sel ? UiPalette.InkR : UiPalette.TextR,
                     sel ? UiPalette.InkG : UiPalette.TextG,
                     sel ? UiPalette.InkB : UiPalette.TextB);

            int cr = (int)((cd.Color >> 16) & 0xFF);
            int cg = (int)((cd.Color >> 8) & 0xFF);
            int cb = (int)(cd.Color & 0xFF);
            Painter.Fill(App, x + w - 16f * s, y + h * 0.5f - 4f * s, 8f * s, 8f * s, cr, cg, cb);
        }

        private void DrawPreviewPanel(int index)
        {
            int n = Math.Min(CharacterCatalog.All.Count, MaxCharacters);
            if (index < 0 || index >= n) return;
            CharacterDef cd = CharacterCatalog.Get(index);
            float s = Scale;
            float px = PanelX * s + App.UiOffsetX;
            float py = PanelY * s;
            float pw = App.Width - px - 16f * s;
            if (pw < PanelW * s) pw = PanelW * s;
            float ph = PanelH * s;

            Painter.Fill(App, px + 3f * s, py + 3f * s, pw, ph,
                         UiPalette.InkR, UiPalette.InkG, UiPalette.InkB, 26);
            Painter.Fill(App, px, py, pw, ph,
                         UiPalette.CardR, UiPalette.CardG, UiPalette.CardB);
            Painter.Stroke(App, px, py, pw, ph,
                           UiPalette.InkR, UiPalette.InkG, UiPalette.InkB, 120);

            float vx = PreviewX * s + App.UiOffsetX;
            float vy = PreviewY * s;
            float vw = px + pw - 16f * s - vx;
            if (vw < PreviewW * s) vw = PreviewW * s;
            float vh = PreviewH * s;
            Painter.Fill(App, vx, vy, vw, vh,
                         UiPalette.PaperR, UiPalette.PaperG, UiPalette.PaperB);
            // 预览区也按 16px 网格切分，角色立绘只占一个小格，避免卡通感。
            Painter.DrawGridRect(App, vx, vy, vw, vh, GameConfig.PixelsPerCell * s, 90);
            Painter.Stroke(App, vx, vy, vw, vh,
                           UiPalette.InkR, UiPalette.InkG, UiPalette.InkB, 120);

            int cr = (int)((cd.Color >> 16) & 0xFF);
            int cg = (int)((cd.Color >> 8) & 0xFF);
            int cb = (int)(cd.Color & 0xFF);
            Painter.Fill(App, vx, vy, 8f * s, vh,
                         UiPalette.InkR, UiPalette.InkG, UiPalette.InkB);
            Painter.Fill(App, vx + 16f * s, vy + 16f * s, 8f * s, 8f * s, cr, cg, cb);
            DrawAvatar(cd, vx + vw * 0.5f, vy + vh * 0.5f, 64f);

            DrawText(App.Assets.FontBig, cd.Name, (PanelX + 16f) * s + App.UiOffsetX, 200f * s,
                     UiPalette.InkR, UiPalette.InkG, UiPalette.InkB);
            DrawText(App.Assets.FontSmall, "血量 " + cd.MaxHp.ToString(CultureInfo.InvariantCulture),
                     (PanelX + 16f) * s + App.UiOffsetX, 224f * s,
                     UiPalette.TextR, UiPalette.TextG, UiPalette.TextB);
            DrawText(App.Assets.FontSmall,
                     "移速 " + cd.MoveSpeed.ToString("0.0", CultureInfo.InvariantCulture) + " m/s",
                     (PanelX + 144f) * s + App.UiOffsetX, 224f * s,
                     UiPalette.TextR, UiPalette.TextG, UiPalette.TextB);

            WeaponDef wd = string.IsNullOrEmpty(cd.Weapon) ? null : WeaponCatalog.FindByName(cd.Weapon);
            DrawText(App.Assets.FontSmall, "武器 " + (wd != null ? wd.Name : "空手"),
                     (PanelX + 16f) * s + App.UiOffsetX, 240f * s,
                     UiPalette.TextR, UiPalette.TextG, UiPalette.TextB);
            DrawText(App.Assets.FontSmall, "定位 " + RoleText(cd, wd),
                     (PanelX + 16f) * s + App.UiOffsetX, 256f * s,
                     UiPalette.MutedTextR, UiPalette.MutedTextG, UiPalette.MutedTextB);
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
            Bindings.JtextPrintx(App.R2d, font, text,
                (uint)r, (uint)g, (uint)b, 255u, x, y);
        }

        public override void Destroy()
        {
            App.Input.HideSoftKeyboard();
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
