using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ProjectProxy2D.Config;
using ProjectProxy2D.Audio;
using ProjectProxy2D.Input;
using ProjectProxy2D.Render;
using Button = Sloth.R2d.Button;
using Font = Sloth.R2d.Font;
using Image = Sloth.R2d.Image;
using Inputbox = Sloth.R2d.Inputbox;
using R2d = Sloth.R2d.R2dRenderer;
using Scrollview = Sloth.R2d.Scrollview;
using Scene = Sloth.Scene.Scene;

namespace ProjectProxy2D.Scenes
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
    /// 确认按钮按模式进入 LoadingScene（客户端）或 LevelSelectScene（其余）。
    /// </summary>
    internal sealed class CharacterSelectScene : Scene
    {
        private const int MaxCharacters = 16;
        // 全部按 16px 网格对齐，视觉语言与游戏场景地图一致。
        private const float BandH = 44f;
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
        private HeldWeaponRenderer _weaponRenderer;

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
        private int _layoutWidth;

        public CharacterSelectScene(GameApp app, GameModeKind mode) : base(app, "CharSelect")
        {
            _mode = mode;
        }

        private float Scale => App.Height / 320.0f;

        public override void Load()
        {
            Sloth.Host.log("[character select scene] start...");
            Font font24 = App.Content.FontBig;
            _weaponRenderer = new HeldWeaponRenderer(App);
            int n = Math.Min(CharacterCatalog.All.Count, MaxCharacters);
            _layoutWidth = App.Width;

            _cardView = Sloth.R2d.Scrollview.Create(App.R2d, 0f, 0f, 1f, 1f);

            for (int i = 0; i < n; i++)
            {
                // 卡片由 DrawCard 手绘（含头像/名字/色块），Button 只用于尺寸与命中检测。
                _cards[i] = Sloth.R2d.Button.Create(App.R2d, 0.5f, 0.5f, 0.1f, 0.1f);
            }

            _selected = App.SelectedCharId >= 0 && App.SelectedCharId < n ? App.SelectedCharId : 0;

            _confirm = Sloth.R2d.Button.Create(App.R2d, 0.5f, 0.5f, 0.1f, 0.1f);
            Painter.ApplyTexturedButton(App, _confirm);
            Sloth.R2d.Button.SetTextOffset(_confirm, 0, 3f * Scale);
            Sloth.R2d.Button.SetTextx(_confirm, font24, "开始游戏", 0, 0, 0, 255);

            _back = Sloth.R2d.Button.Create(App.R2d, 0.5f, 0.5f, 0.1f, 0.1f);
            Painter.ApplyTexturedButton(App, _back);
            Sloth.R2d.Button.SetTextOffset(_back, 0, 3f * Scale);
            Sloth.R2d.Button.SetTextx(_back, font24, "返回", 0, 0, 0, 255);

            ApplyLayout(App.SelectedNickname, false);
        }

        public override void Relayout()
        {
            if (_layoutWidth == App.Width) return;
            _layoutWidth = App.Width;

            // Inputbox 没有重定位接口，只能按新宽度重建；先保留文本与焦点。
            string nickname = App.SelectedNickname;
            bool focused = false;
            if (_nickname != null)
            {
                nickname = Sloth.R2d.Inputbox.GetText(_nickname) ?? nickname;
                focused = Sloth.R2d.Inputbox.IsFocused(_nickname);
            }
            ApplyLayout(nickname, focused);
            _nicknameFocused = focused;
        }

        /// <summary>所有保留控件按当前逻辑宽度重新布局；昵称框在此重建。</summary>
        private void ApplyLayout(string nickname, bool nicknameFocused)
        {
            float s = Scale;
            float lw = App.Width;
            float lh = App.Height;
            Font font24 = App.Content.FontBig;
            int n = Math.Min(CharacterCatalog.All.Count, MaxCharacters);

            if (_cardView != null)
            {
                Sloth.R2d.Scrollview.SetViewPx(_cardView, ListX * s + App.UiOffsetX, ListY * s, ListW * s, ListH * s);
                Sloth.R2d.Scrollview.SetContent(_cardView, ListW * s,
                    (ListY + n * RowSpacing + 8f) * s);
            }

            for (int i = 0; i < n; i++)
            {
                if (_cards[i] == null) continue;
                Sloth.R2d.Button.SetSize(_cards[i], ListW * s, RowH * s);
            }

            if (_nickname != null)
            {
                Free(_nickname, Sloth.R2d.Inputbox.Destroy);
                _nickname = null;
            }
            float ixPx = lw - 150f * s;
            _nickname = Sloth.R2d.Inputbox.Create(App.R2d, ixPx / lw, (5f * s) / lh,
                (126f * s) / lw, (34f * s) / lh, font24);
            Painter.ApplyStyledField(App, _nickname);
            Sloth.R2d.Inputbox.SetText(_nickname, nickname ?? string.Empty);
            if (nicknameFocused) Sloth.R2d.Inputbox.Focus(_nickname);

            Sloth.R2d.Button.SetSize(_confirm, 116f * s, 32f * s);
            Sloth.R2d.Button.SetSize(_back, 96f * s, 32f * s);

            float confirmCx = lw - 82f * s;
            Sloth.R2d.Button.SetPosition(_confirm,
                confirmCx - 116f * s * 0.5f, 286f * s - 32f * s * 0.5f);
            float backCx = 230f * s + App.UiOffsetX;
            Sloth.R2d.Button.SetPosition(_back,
                backCx - 96f * s * 0.5f, 286f * s - 32f * s * 0.5f);

            ApplyCardScroll();
            EnsureSelectedVisible();
        }

        private void ApplyCardScroll()
        {
            if (_cardView == null) return;
            float off = Sloth.R2d.Scrollview.GetOffsetY(_cardView);
            float s = Scale;
            int n = Math.Min(CharacterCatalog.All.Count, MaxCharacters);
            for (int i = 0; i < n; i++)
            {
                _cardX[i] = ListX * s + App.UiOffsetX;
                _cardY[i] = (ListY + i * RowSpacing) * s + off;
                if (_cards[i] != null) Sloth.R2d.Button.SetPosition(_cards[i], _cardX[i], _cardY[i]);
            }
        }

        private void EnsureSelectedVisible()
        {
            if (_cardView == null) return;
            int n = Math.Min(CharacterCatalog.All.Count, MaxCharacters);
            if (_selected < 0 || _selected >= n) return;

            float s = Scale;
            float off = Sloth.R2d.Scrollview.GetOffsetY(_cardView);
            float viewTop = ListY * s;
            float viewBot = (ListY + ListH) * s;
            float rowTop = (ListY + _selected * RowSpacing) * s + off;
            float rowBot = rowTop + RowH * s;
            if (rowTop < viewTop) off += viewTop - rowTop;
            else if (rowBot > viewBot) off -= rowBot - viewBot;
            Sloth.R2d.Scrollview.SetOffset(_cardView, 0f, off);
            Sloth.R2d.Scrollview.Clamp(_cardView);
            ApplyCardScroll();
        }

        public override void HandleUiEvent(InputFrame input)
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
                    if (_cards[i] != null && Sloth.R2d.Button.IsHovered(_cards[i], input.WindowX, input.WindowY))
                    {
                        _hovered = i;
                        _pressRow = i;
                        Sloth.R2d.Button.SetPressed(_cards[i], true);
                        break;
                    }
                }

                if (!_scrollConsumed && _confirm != null &&
                    Sloth.R2d.Button.IsHovered(_confirm, input.WindowX, input.WindowY))
                {
                    App.Audio.PlayUi(UiSoundKind.Click);
                    Confirm();
                }
                else if (!_scrollConsumed && _back != null &&
                    Sloth.R2d.Button.IsHovered(_back, input.WindowX, input.WindowY))
                {
                    App.Audio.PlayUi(UiSoundKind.Click);
                    GoBack();
                }
            }

            if (released)
            {
                if (!_scrollConsumed && _pressRow >= 0)
                {
                    Button card = _cards[_pressRow];
                    if (card != null && Sloth.R2d.Button.IsHovered(card, input.WindowX, input.WindowY))
                    {
                        App.Audio.PlayUi(UiSoundKind.Click);
                        _selected = _pressRow;
                        App.SelectedCharId = _selected;
                    }
                }
                _pressRow = -1;
                for (int i = 0; i < n; i++) if (_cards[i] != null) Sloth.R2d.Button.SetPressed(_cards[i], false);
                if (_confirm != null) Sloth.R2d.Button.SetPressed(_confirm, false);
                if (_back != null) Sloth.R2d.Button.SetPressed(_back, false);
                _scrollConsumed = false;
            }

            if (!down && pressed)
            {
                _hovered = -1;
                for (int i = 0; i < n; i++)
                    if (_cards[i] != null && Sloth.R2d.Button.IsHovered(_cards[i], input.WindowX, input.WindowY))
                        _hovered = i;
                if (_confirm != null) Sloth.R2d.Button.IsHovered(_confirm, input.WindowX, input.WindowY);
                if (_back != null) Sloth.R2d.Button.IsHovered(_back, input.WindowX, input.WindowY);
            }
            _prevMouseLeft = pressed;
        }

        private void HandleScroll(InputFrame input, bool down, bool pressed, bool released)
        {
            if (_cardView == null) return;
            if (down)
            {
                _scrollDragging = Sloth.R2d.Scrollview.Hit(_cardView, input.WindowX, input.WindowY);
                _dragLastY = input.MouseY;
                _dragMoved = 0f;
            }
            else if (_scrollDragging && pressed)
            {
                float dy = input.MouseY - _dragLastY;
                _dragLastY = input.MouseY;
                float off = Sloth.R2d.Scrollview.GetOffsetY(_cardView) + dy;
                Sloth.R2d.Scrollview.SetOffset(_cardView, 0f, off);
                Sloth.R2d.Scrollview.Clamp(_cardView);
                _dragMoved += Math.Abs(dy);
                ApplyCardScroll();
            }
            else if (released && _scrollDragging)
            {
                _scrollConsumed = _dragMoved > 6f;
                _scrollDragging = false;
            }
        }

        private void HandleNickname(InputFrame input, bool down)
        {
            if (_nickname == null) return;
            if (down)
            {
                _nicknameFocused = Sloth.R2d.Inputbox.IsPressed(_nickname, input.WindowX, input.WindowY);
                if (_nicknameFocused) input.ShowSoftKeyboard();
                else
                {
                    Sloth.R2d.Inputbox.Defocus(_nickname);
                    input.HideSoftKeyboard();
                }
            }
            if (!_nicknameFocused) return;

            // 软键盘/IME：安卓没有可轮询的字符按键，桌面系统输入法也只通过
            // SDL_EVENT_TEXT_INPUT 提交上屏文字，统一读本帧提交的文字。
            string typed = input.TakeTypedText();
            if (typed.Length > 0)
            {
                StringBuilder sb = new StringBuilder(typed.Length);
                for (int i = 0; i < typed.Length; i++)
                    if (typed[i] >= ' ' && typed[i] != '\x7f') sb.Append(typed[i]);
                if (sb.Length > 0) Sloth.R2d.Inputbox.Insert(_nickname, sb.ToString());
                return;
            }
            // 桌面输入法拼写期间（拼音未上屏）按键属于组合输入，不能走下面兜底插字母/删字。
            if (input.IsComposing) return;

            if (input.GetKeyWasPressed(Scancodes.Backspace))
                Sloth.R2d.Inputbox.Backspace(_nickname);

            for (int sc = 4; sc <= 29; sc++)
            {
                if (!input.GetKeyWasPressed(sc)) continue;
                string s = ((char)('a' + (sc - 4))).ToString();
                Sloth.R2d.Inputbox.Insert(_nickname, s);
            }
            for (int d = 0; d <= 9; d++)
            {
                // 注意：SDLK 数字键 1..9 对应 scancode 30..38，0 是 39，不能直接用 30+d。
                if (!input.GetKeyWasPressed(Scancodes.DigitKey(d))) continue;
                string s = ((char)('0' + d)).ToString();
                Sloth.R2d.Inputbox.Insert(_nickname, s);
            }
            if (input.GetKeyWasPressed(Scancodes.Space))
                Sloth.R2d.Inputbox.Insert(_nickname, " ");
        }

        private void Confirm()
        {
            // 输入框里存的是 UTF-8 字节，必须整体按 UTF-8 解码；
            // 逐字节 (char) 转换会把中文拆成 U+00E7 之类，存回去再编码就成乱码。
            string nick = (Sloth.R2d.Inputbox.GetText(_nickname) ?? string.Empty).TrimStart(' ', '\t');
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
                Sloth.Host.log("[charselect] mode=" + _mode + " -> Online (no transition stub)");
        }

        public override void Render()
        {
            float s = Scale;
            float w = App.Width;
            float h = App.Height;

            // 模板 character_select_scene.cpp：米色纸底 + 顶部墨色标题带。
            Painter.Fill(App, 0f, 0f, w, h,
                         UiPalette.PageBeigeR, UiPalette.PageBeigeG, UiPalette.PageBeigeB);
            Painter.Fill(App, 0f, 0f, w, BandH * s,
                         UiPalette.SlateR, UiPalette.SlateG, UiPalette.SlateB);
            DrawText(App.Content.FontBig, "选择角色", 16f * s, 10f * s, UiPalette.OnDarkR, UiPalette.OnDarkG, UiPalette.OnDarkB);
            DrawText(App.Content.FontBig, "昵称", 278f * s, 10f * s, UiPalette.OnDarkR, UiPalette.OnDarkG, UiPalette.OnDarkB);

            if (_nickname != null) Sloth.R2d.Inputbox.Draw(_nickname);

            ApplyCardScroll();
            if (_cardView != null) Sloth.R2d.Scrollview.Begin(_cardView);
            int n = Math.Min(CharacterCatalog.All.Count, MaxCharacters);
            for (int i = 0; i < n; i++) DrawCard(i);
            if (_cardView != null) Sloth.R2d.Scrollview.End(_cardView);

            DrawPreviewPanel(_selected);
            if (_confirm != null) Sloth.R2d.Button.Draw(_confirm);
            if (_back != null) Sloth.R2d.Button.Draw(_back);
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

            // 与设置页入口行、按钮共用同一套 uipack 九宫格底图：
            // 常态平薄描边、悬停/选中浅灰紫带底部厚度，贴图缺失时退回纯色卡片。
            float slice = 6f * s;
            string cardTex = (sel || hov) ? Painter.ButtonHoverTexturePath : Painter.ButtonTexturePath;
            Image cardImg = App.Content.Icon(cardTex);
            if (cardImg != null)
            {
                Painter.DrawImageSliced(App, cardImg, x, y, w, h, slice, slice, slice, slice);
            }
            else
            {
                Painter.Fill(App, x, y, w, h,
                             UiPalette.CardR, UiPalette.CardG, UiPalette.CardB);
                Painter.Stroke(App, x, y, w, h,
                               sel ? UiPalette.SelFrameR : (hov ? UiPalette.RowHoverR : UiPalette.RowLineR),
                               sel ? UiPalette.SelFrameG : (hov ? UiPalette.RowHoverG : UiPalette.RowLineG),
                               sel ? UiPalette.SelFrameB : (hov ? UiPalette.RowHoverB : UiPalette.RowLineB));
            }
            if (sel)
            {
                float barPad = 6f * s;
                Painter.Fill(App, x + 4f * s, y + barPad, 4f * s, h - 2f * barPad,
                             UiPalette.CinnabarR, UiPalette.CinnabarG, UiPalette.CinnabarB);
            }

            float th = 34f * s;
            float tx = x + 10f * s;
            float ty = y + (h - th) * 0.5f;
            DrawInsetBox(Painter.FieldTexturePath, tx, ty, th, th, 236, 232, 224, 150, 146, 138);
            DrawAvatar(cd, tx + th * 0.5f, ty + th * 0.5f, 30f);

            DrawText(App.Content.FontBig, cd.Name, x + 54f * s, y + (h - 24f * s) * 0.5f,
                     sel ? UiPalette.DeepInkR : UiPalette.DeepInk2R,
                     sel ? UiPalette.DeepInkG : UiPalette.DeepInk2G,
                     sel ? UiPalette.DeepInkB : UiPalette.DeepInk2B);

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
            float px = PanelX * s + App.UiOffsetX;
            float py = PanelY * s;
            float pw = App.Width - px - 12f * s;
            if (pw < PanelW * s) pw = PanelW * s;
            float ph = PanelH * s;

            float slice = 6f * s;
            Image panelImg = App.Content.Icon(Painter.ButtonTexturePath);
            if (panelImg != null)
            {
                Painter.DrawImageSliced(App, panelImg, px, py, pw, ph, slice, slice, slice, slice);
            }
            else
            {
                Painter.Fill(App, px, py, pw, ph,
                             UiPalette.PanelFillR, UiPalette.PanelFillG, UiPalette.PanelFillB);
                Painter.Stroke(App, px, py, pw, ph,
                               UiPalette.PanelLineR, UiPalette.PanelLineG, UiPalette.PanelLineB);
            }

            float vx = PreviewX * s + App.UiOffsetX;
            float vy = PreviewY * s;
            float vw = px + pw - 8f * s - vx;
            if (vw < PreviewW * s) vw = PreviewW * s;
            float vh = PreviewH * s;
            DrawInsetBox(Painter.FieldTexturePath, vx, vy, vw, vh, 236, 232, 224, 190, 186, 178);

            int cr = (int)((cd.Color >> 16) & 0xFF);
            int cg = (int)((cd.Color >> 8) & 0xFF);
            int cb = (int)(cd.Color & 0xFF);
            float previewBarPad = 6f * s;
            Painter.Fill(App, vx, vy + previewBarPad, 4f * s, vh - 2f * previewBarPad, cr, cg, cb);
            DrawAvatar(cd, vx + vw * 0.5f, vy + vh * 0.5f, 88f);
            // 大立绘按战斗待机姿势把武器握在身前（角色朝左）。
            DrawWeapon(cd, vx + vw * 0.5f, vy + vh * 0.5f, 88f);

            float tx = (PanelX + 8f) * s + App.UiOffsetX;
            DrawText(App.Content.FontBig, cd.Name, tx, 190f * s,
                     UiPalette.DeepInkR, UiPalette.DeepInkG, UiPalette.DeepInkB);
            DrawText(App.Content.FontSmall, "血量 " + cd.MaxHp.ToString(CultureInfo.InvariantCulture),
                     tx, 222f * s,
                     UiPalette.SubInkR, UiPalette.SubInkG, UiPalette.SubInkB);
            DrawText(App.Content.FontSmall,
                     "移速 " + cd.MoveSpeed.ToString("0.0", CultureInfo.InvariantCulture) + " m/s",
                     (PanelX + 126f) * s + App.UiOffsetX, 222f * s,
                     UiPalette.SubInkR, UiPalette.SubInkG, UiPalette.SubInkB);

            WeaponDef wd = string.IsNullOrEmpty(cd.Weapon) ? null : WeaponCatalog.FindByName(cd.Weapon);
            DrawText(App.Content.FontSmall, "武器 " + (wd != null ? wd.Name : "空手"),
                     tx, 240f * s,
                     UiPalette.SubInkR, UiPalette.SubInkG, UiPalette.SubInkB);
            DrawText(App.Content.FontSmall, "定位 " + RoleText(cd, wd),
                     tx, 254f * s,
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
            Image img = GetImage(path);
            if (img == null) return;
            float ih = Sloth.R2d.R2dRenderer.GetImageSizeH(img);
            if (ih <= 0f) return;
            float baseScale = Scale;
            float scale = designH * baseScale / ih;
            Sloth.R2d.R2dRenderer.ImageDrawExScalar(img, 0f, 0f, ih, ih,
                cx, cy, 0f, scale, scale, ih * 0.5f, ih * 0.5f);
        }

        /// <summary>
        /// 在角色立绘上叠画其固定武器：缩放/握距与角色帧同基准（帧高 = 1 米），
        /// 姿态取战斗待机；角色素材朝左，所以朝向角取 180°。
        /// </summary>
        private void DrawWeapon(CharacterDef cd, float cx, float cy, float designH)
        {
            if (_weaponRenderer == null) return;
            WeaponDef wd = string.IsNullOrEmpty(cd.Weapon) ? null : WeaponCatalog.FindByName(cd.Weapon);
            if (wd == null) return;

            string path = cd.AnimPath("idle");
            if (string.IsNullOrEmpty(path)) return;
            Image avatar = GetImage(path);
            if (avatar == null) return;
            float ih = Sloth.R2d.R2dRenderer.GetImageSizeH(avatar);
            if (ih <= 0f) return;

            float scale = designH * Scale / ih;   // 与 DrawAvatar 同一换算
            float pixelsPerMeter = scale * ih;    // 帧高视为 1 米
            // 近战武器的握点本身推得较远，立绘里收回来贴住身体；弓保持原握距。
            float kindReach = wd.Kind == 0 ? 1f : 0.62f;
            // 近战武器统一放大到约 0.9 的有效占格，避免长剑/匕首相对角色显得过小。
            float scaleMul = wd.Kind == 0 ? 1f : Math.Clamp(0.90f / wd.HoldScale, 1f, 2f);
            _weaponRenderer.DrawPreview(cd, wd, cx, cy, scale, pixelsPerMeter, 180f,
                                        kindReach, scaleMul, true);
        }

        private Image GetImage(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            Image img;
            if (!_images.TryGetValue(path, out img))
            {
                try { img = Sloth.R2d.Image.Create(App.R2d, path); }
                catch (InvalidOperationException) { img = null; }
                _images[path] = img;
            }
            return img;
        }

        /// <summary>头像/立绘内嵌底框：与输入框共用 uipack 细线圆角底图，贴图缺失时退回纯色描边。</summary>
        private void DrawInsetBox(string path, float x, float y, float w, float h,
                                  int fillR, int fillG, int fillB, int lineR, int lineG, int lineB)
        {
            Image img = App.Content.Icon(path);
            float slice = 6f * Scale;
            if (img != null)
            {
                Painter.DrawImageSliced(App, img, x, y, w, h, slice, slice, slice, slice);
            }
            else
            {
                Painter.Fill(App, x, y, w, h, fillR, fillG, fillB);
                Painter.Stroke(App, x, y, w, h, lineR, lineG, lineB);
            }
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
            if (_weaponRenderer != null)
            {
                _weaponRenderer.Destroy();
                _weaponRenderer = null;
            }
            Free(_cardView, Sloth.R2d.Scrollview.Destroy);
            Free(_nickname, Sloth.R2d.Inputbox.Destroy);
            Free(_confirm, Sloth.R2d.Button.Destroy);
            Free(_back, Sloth.R2d.Button.Destroy);
            for (int i = 0; i < MaxCharacters; i++) Free(_cards[i], Sloth.R2d.Button.Destroy);
            foreach (Image img in _images.Values) Free(img, Sloth.R2d.Image.Destroy);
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
