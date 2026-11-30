using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Joy.Api;
using JoyGame.Config;
using JoyGame.Runtime;
using JoyGame.Systems;

namespace JoyGame.Scenes
{
    /// <summary>
    /// 模板 scenes/level_select_scene.cpp/.h 的 C# 移植：
    /// 8 关 Master-Detail 列表、地图可用性探测、迷你地图预览、难度/敌人数、
    /// “制作中”模态提示、滚动列表与键盘/鼠标导航。
    /// LoadingScene 尚未移植，确认按钮先记录选择并打日志。
    /// </summary>
    internal sealed class LevelSelectScene : Scene
    {
        private const int LevelSlotMax = 12;
        private const int MetaCount = 8;

        private const float BandH = 36f;
        private const float ListX = 12f;
        private const float ListY = 44f;
        private const float ListW = 200f;
        private const float ListH = 264f;
        private const float RowH = 50f;
        private const float RowSpacing = 54f;
        private const float PanelX = 224f;
        private const float PanelY = 44f;
        private const float PanelW = 244f;
        private const float PanelH = 264f;
        private const float PreviewX = 232f;
        private const float PreviewY = 52f;
        private const float PreviewW = 228f;
        private const float PreviewH = 140f;

        private static readonly string[] MetaNames =
        {
            "荒野迷城", "寒石遗迹", "幽林深谷", "龙脊荒冢",
            "幽冥龙穴", "熔岩深渊", "霜语冰原", "虚空祭坛",
        };
        private static readonly string[] MetaDescs =
        {
            "开阔原野，篱墙成列，练手入门",
            "石垣交错，迂回周旋",
            "林墙环绕，步步为营",
            "机关密布，险中求胜",
            "巷战兼程，大显身手",
            "测试占位关 · 地图同第 1 关",
            "测试占位关 · 地图同第 1 关",
            "测试占位关 · 地图同第 1 关",
        };

        private readonly GameModeKind _mode;
        private readonly Button[] _buttons = new Button[MetaCount];
        private readonly float[] _baseY = new float[MetaCount];
        private readonly bool[] _ready = new bool[MetaCount];
        private readonly bool[] _previewHas = new bool[MetaCount];
        private readonly int[] _previewW = new int[MetaCount];
        private readonly int[] _previewH = new int[MetaCount];
        private readonly int[] _previewPlayer = new int[MetaCount];
        private readonly char[][] _previewGrid = new char[MetaCount][];

        private Button _confirm;
        private Button _back;
        private Scrollview _view;

        private int _selected;
        private int _hovered = -1;
        private int _pressRow = -1;
        private bool _tipActive;
        private bool _dragging;
        private float _dragLastY;
        private float _dragMoved;
        private bool _scrollConsumed;
        private bool _prevMouseLeft;

        public LevelSelectScene(GameHost app, GameModeKind mode) : base(app, "LevelSelect")
        {
            _mode = mode;
        }

        private float Scale => App.Height / 320.0f;

        private static bool LevelMapAvailable(int level)
        {
            return File.Exists(Path.Combine("levels", "level" + level + ".tmj"));
        }

        private static int LevelEnemyTotal(int level) => 100;

        public override void Load()
        {
            Joy.Host.log("[level select scene] start...");

            _selected = App.SelectedLevel >= 1 && App.SelectedLevel <= MetaCount
                ? App.SelectedLevel - 1 : 0;
            _tipActive = false;

            for (int i = 0; i < MetaCount; i++)
            {
                _ready[i] = LevelMapAvailable(i + 1);
                _previewHas[i] = false;
                _previewW[i] = 0;
                _previewH[i] = 0;
                _previewPlayer[i] = -1;
                _previewGrid[i] = null;
                if (!_ready[i]) continue;

                GameWorld world = GameWorld.Load(i + 1);
                _previewW[i] = world.Width;
                _previewH[i] = world.Height;
                _previewPlayer[i] = world.PlayerCell;
                _previewGrid[i] = (char[])world.Grid.Clone();
                _previewHas[i] = true;
            }

            if (!_ready[_selected])
            {
                for (int i = 0; i < MetaCount; i++)
                {
                    if (_ready[i]) { _selected = i; break; }
                }
            }

            float s = Scale;
            _view = Bindings.ScrollviewCreate(App.R2d, 0f, 0f, 1f, 1f);
            if (_view != null)
            {
                Bindings.ScrollviewSetViewPx(_view, ListX * s, ListY * s, ListW * s, ListH * s);
                Bindings.ScrollviewSetContent(_view, ListW * s,
                    (ListY + 4f + MetaCount * RowSpacing + 8f) * s);
            }

            for (int i = 0; i < MetaCount; i++)
            {
                _baseY[i] = ListY + 4f + i * RowSpacing;
                float cxPx = (ListX + ListW * 0.5f) * s;
                float cyPx = (_baseY[i] + RowH * 0.5f) * s;
                _buttons[i] = Bindings.ButtonCreate(App.R2d,
                    cxPx / App.Width, cyPx / App.Height,
                    (ListW * s) / App.Width, (RowH * s) / App.Height);
                ApplyPaperButton(_buttons[i]);
            }
            ApplyLevelScroll();
            EnsureSelectedVisible();

            {
                float cxPx = App.Width - 82f * s;
                _confirm = Bindings.ButtonCreate(App.R2d,
                    cxPx / App.Width, (286f * s) / App.Height,
                    (116f * s) / App.Width, (32f * s) / App.Height);
                ApplyPaperButton(_confirm);
                Bindings.ButtonSetTextOffset(_confirm, 0, 2f);
                Bindings.ButtonSetTextx(_confirm, App.Assets.FontBig, "开始",
                    Encoding.UTF8.GetByteCount("开始"), 0, 0, 0, 255);
            }
            {
                float cxPx = 280f * s;
                _back = Bindings.ButtonCreate(App.R2d,
                    cxPx / App.Width, (286f * s) / App.Height,
                    (96f * s) / App.Width, (32f * s) / App.Height);
                ApplyPaperButton(_back);
                Bindings.ButtonSetTextOffset(_back, 0, 2f);
                Bindings.ButtonSetTextx(_back, App.Assets.FontBig, "返回",
                    Encoding.UTF8.GetByteCount("返回"), 0, 0, 0, 255);
            }
        }

        private static void ApplyPaperButton(Button btn)
        {
            if (btn == null) return;
            Bindings.ButtonSetNormalColor(btn, 255, 255, 255, 255);
            Bindings.ButtonSetHoverColor(btn, 232, 234, 240, 255);
            Bindings.ButtonSetPressedColor(btn, 214, 217, 227, 255);
        }

        private void ApplyLevelScroll()
        {
            if (_view == null) return;
            float off = Bindings.ScrollviewGetOffsetY(_view);
            for (int i = 0; i < MetaCount; i++)
                if (_buttons[i] != null)
                    Bindings.ButtonSetPosition(_buttons[i], ListX * Scale, _baseY[i] * Scale + off);
        }

        private void EnsureSelectedVisible()
        {
            if (_view == null || _selected < 0 || _selected >= MetaCount) return;
            float s = Scale;
            float off = Bindings.ScrollviewGetOffsetY(_view);
            float viewTop = ListY * s;
            float viewBot = (ListY + ListH) * s;
            float rowTop = _baseY[_selected] * s + off;
            float rowBot = rowTop + RowH * s;
            if (rowTop < viewTop) off += viewTop - rowTop;
            else if (rowBot > viewBot) off -= rowBot - viewBot;
            Bindings.ScrollviewSetOffset(_view, Bindings.ScrollviewGetOffsetX(_view), off);
            ApplyLevelScroll();
        }

        public override void HandleEvent(InputSnapshot input)
        {
            if (_tipActive)
            {
                if (input.AnyKeyDown) _tipActive = false;
                return;
            }

            if (input.GetKeyDown(Scancodes.Escape))
            {
                App.Scenes.RequestTransition(new CharacterSelectScene(App, _mode));
                return;
            }
            if (input.GetKeyDown(Scancodes.Left) || input.GetKeyDown(Scancodes.Up))
            {
                if (_selected > 0) _selected--;
                EnsureSelectedVisible();
                return;
            }
            if (input.GetKeyDown(Scancodes.Right) || input.GetKeyDown(Scancodes.Down))
            {
                if (_selected + 1 < MetaCount) _selected++;
                EnsureSelectedVisible();
                return;
            }
            if (input.GetKeyDown(Scancodes.Return) || input.GetKeyDown(Scancodes.Space))
            {
                Confirm();
            }
        }

        public override void HandleUiEvent(InputSnapshot input)
        {
            bool pressed = input.MouseLeft;
            bool down = input.MouseLeftDown;
            bool released = !pressed && _prevMouseLeft;

            if (_tipActive)
            {
                if (down) _tipActive = false;
                _prevMouseLeft = pressed;
                return;
            }

            HandleScroll(input, down, pressed, released);

            if (down)
            {
                _hovered = -1;
                for (int i = 0; i < MetaCount; i++)
                {
                    if (_buttons[i] != null && Bindings.ButtonIsHovered(_buttons[i], input.WindowX, input.WindowY))
                    {
                        _pressRow = i;
                        _hovered = i;
                        Bindings.ButtonSetPressed(_buttons[i], true);
                        break;
                    }
                }

                if (!_scrollConsumed && _confirm != null &&
                    Bindings.ButtonIsHovered(_confirm, input.WindowX, input.WindowY)) Confirm();
                else if (!_scrollConsumed && _back != null &&
                    Bindings.ButtonIsHovered(_back, input.WindowX, input.WindowY)) GoBack();
            }
            else if (pressed)
            {
                _hovered = -1;
                for (int i = 0; i < MetaCount; i++)
                    if (_buttons[i] != null && Bindings.ButtonIsHovered(_buttons[i], input.WindowX, input.WindowY))
                        _hovered = i;
                if (_confirm != null) Bindings.ButtonIsHovered(_confirm, input.WindowX, input.WindowY);
                if (_back != null) Bindings.ButtonIsHovered(_back, input.WindowX, input.WindowY);
            }

            if (released)
            {
                if (!_scrollConsumed && _pressRow >= 0)
                {
                    Button row = _buttons[_pressRow];
                    if (row != null && Bindings.ButtonIsHovered(row, input.WindowX, input.WindowY))
                        _selected = _pressRow;
                }
                _pressRow = -1;
                for (int i = 0; i < MetaCount; i++) if (_buttons[i] != null) Bindings.ButtonSetPressed(_buttons[i], false);
                if (_confirm != null) Bindings.ButtonSetPressed(_confirm, false);
                if (_back != null) Bindings.ButtonSetPressed(_back, false);
                _scrollConsumed = false;
            }
            _prevMouseLeft = pressed;
        }

        private void HandleScroll(InputSnapshot input, bool down, bool pressed, bool released)
        {
            if (_view == null) return;
            if (down)
            {
                _dragging = Bindings.ScrollviewHit(_view, input.WindowX, input.WindowY);
                _dragLastY = input.MouseY;
                _dragMoved = 0f;
            }
            else if (_dragging && pressed)
            {
                float dy = input.MouseY - _dragLastY;
                _dragLastY = input.MouseY;
                Bindings.ScrollviewSetOffset(_view,
                    Bindings.ScrollviewGetOffsetX(_view),
                    Bindings.ScrollviewGetOffsetY(_view) + dy);
                Bindings.ScrollviewClamp(_view);
                _dragMoved += Math.Abs(dy);
                ApplyLevelScroll();
            }
            else if (released && _dragging)
            {
                _scrollConsumed = _dragMoved > 6f;
                _dragging = false;
            }
        }

        private void Confirm()
        {
            // 模板 level_select_scene.cpp 的真实判定：selected >= 6 时弹“制作中”提示，
            // 即使第 7/8 关地图存在也不允许进入。这里保持 1:1。
            if (_selected < 0 || _selected >= 6 || !_ready[_selected])
            {
                _tipActive = true;
                return;
            }
            App.SelectedLevel = _selected + 1;
            App.Scenes.RequestTransition(new LoadingScene(App, _mode));
        }

        private void GoBack()
        {
            App.Scenes.RequestTransition(new CharacterSelectScene(App, _mode));
        }

        public override void Render()
        {
            float s = Scale;
            Painter.Fill(App, 0f, 0f, App.Width, App.Height, 238, 234, 226);
            Painter.Fill(App, 0f, 0f, App.Width, BandH * s, 40, 40, 48);
            DrawText(App.Assets.FontBig, "选择关卡", 16f * s, 6f * s, 245, 243, 237);

            string charText = "当前角色：" + CharacterCatalog.Get(App.SelectedCharId).Name;
            int charW = Bindings.JoyR2dTextMeasureW(App.R2d, App.Assets.FontSmall,
                charText, Encoding.UTF8.GetByteCount(charText));
            DrawText(App.Assets.FontSmall, charText,
                App.Width - charW - 16f * s, 11f * s, 200, 200, 208);

            ApplyLevelScroll();
            if (_view != null) Bindings.ScrollviewBegin(_view);
            for (int i = 0; i < MetaCount; i++) DrawLevel(i);
            if (_view != null) Bindings.ScrollviewEnd(_view);

            DrawPreviewPanel(_selected);
            if (_confirm != null) Bindings.ButtonDraw(_confirm);
            if (_back != null) Bindings.ButtonDraw(_back);
            if (_tipActive) DrawTip();
        }

        private void DrawLevel(int i)
        {
            bool sel = i == _selected;
            bool hov = i == _hovered;
            bool ready = _ready[i];
            float s = Scale;
            float x = ListX * s;
            float y = _baseY[i] * s + (_view != null ? Bindings.ScrollviewGetOffsetY(_view) : 0f);
            float w = ListW * s;
            float h = RowH * s;

            if (sel) Painter.Fill(App, x + 3f * s, y + 3f * s, w, h, 0, 0, 0, 40);
            Painter.Fill(App, x, y, w, h,
                         sel ? 38 : (hov ? 120 : 176),
                         sel ? 38 : (hov ? 120 : 172),
                         sel ? 46 : (hov ? 128 : 164));
            float bt = sel ? 2.5f * s : (hov ? 1.5f * s : 1f * s);
            Painter.Fill(App, x + bt, y + bt, w - 2f * bt, h - 2f * bt,
                         ready ? 252 : 214, ready ? 250 : 212, ready ? 244 : 206);
            if (sel) Painter.Fill(App, x + bt, y + bt, 4f * s, h - 2f * bt, 200, 60, 50);

            DrawText(App.Assets.FontSmall, (i + 1).ToString("00"),
                     x + 12f * s, y + 16f * s, sel ? 200 : 130, sel ? 60 : 130, sel ? 50 : 138);
            DrawText(App.Assets.FontBig, MetaNames[i], x + 40f * s, y + 8f * s,
                     !ready ? 150 : (sel ? 28 : 40), !ready ? 150 : (sel ? 28 : 40), !ready ? 156 : (sel ? 32 : 45));

            if (!ready)
                DrawText(App.Assets.FontSmall, "制作中", x + w - 46f * s, y + 17f * s, 200, 60, 50);
            else
                Painter.Fill(App, x + w - 15f * s, y + h * 0.5f - 2.5f * s, 5f * s, 5f * s, 120, 150, 110);
        }

        private void DrawPreviewPanel(int index)
        {
            bool valid = index >= 0 && index < MetaCount;
            bool ready = valid && _ready[index];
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
            if (ready) DrawMiniMap(index, vx, vy, vw, vh);
            else
            {
                Painter.Fill(App, vx, vy, vw, vh, 232, 230, 224);
                Painter.Stroke(App, vx, vy, vw, vh, 190, 188, 182);
                Painter.Fill(App, vx, vy, vw, vh, 20, 20, 26, 140);
                string t = "地图制作中";
                DrawText(App.Assets.FontBig, t,
                         vx + (vw - t.Length * 24f * s) * 0.5f, vy + vh * 0.5f - 12f * s,
                         245, 243, 237);
            }
            if (!valid) return;

            DrawText(App.Assets.FontBig, MetaNames[index], (PanelX + 8f) * s, 200f * s,
                     ready ? 28 : 150, ready ? 28 : 150, ready ? 32 : 156);
            DrawText(App.Assets.FontSmall, MetaDescs[index], (PanelX + 8f) * s, 226f * s,
                     ready ? 90 : 168, ready ? 90 : 168, ready ? 98 : 174);

            float metaX = (PanelX + 8f) * s;
            if (ready)
            {
                DrawDifficulty(index, metaX, 246f * s);
                DrawText(App.Assets.FontSmall, "敌人 " + LevelEnemyTotal(index + 1),
                         metaX + 70f * s, 244f * s, 110, 110, 118);
            }
            else
                DrawText(App.Assets.FontSmall, "地图制作中，暂不可进入",
                         metaX, 245f * s, 200, 60, 50);
        }

        private void DrawDifficulty(int i, float startX, float y)
        {
            int diff = 1 + i / 2;
            if (diff > 5) diff = 5;
            float s = Scale;
            float pip = 9f * s;
            float gap = 4f * s;
            for (int k = 0; k < 5; k++)
            {
                Painter.Fill(App, startX + k * (pip + gap), y, pip, pip,
                             k < diff ? 210 : 200, k < diff ? 150 : 200, k < diff ? 60 : 206);
            }
        }

        private void DrawMiniMap(int i, float mx, float my, float mw, float mh)
        {
            Painter.Fill(App, mx, my, mw, mh, 232, 230, 224);
            if (!_previewHas[i] || _previewW[i] <= 0 || _previewH[i] <= 0)
            {
                Painter.Stroke(App, mx, my, mw, mh, 190, 188, 182);
                return;
            }
            int w = _previewW[i];
            int h = _previewH[i];
            float cell = mh / h;
            if (cell * w > mw) cell = mw / w;
            float ox = mx + (mw - cell * w) * 0.5f;
            float oy = my + (mh - cell * h) * 0.5f;
            char[] grid = _previewGrid[i];
            for (int yy = 0; yy < h; yy++)
            {
                for (int xx = 0; xx < w; xx++)
                {
                    if (grid[yy * w + xx] != '#') continue;
                    Painter.Fill(App, ox + xx * cell, oy + yy * cell, cell + 0.5f, cell + 0.5f, 60, 60, 68);
                }
            }
            int pc = _previewPlayer[i];
            if (pc >= 0 && pc < w * h)
            {
                int px = pc % w;
                int py = pc / w;
                float sz = cell * 0.6f;
                Painter.Fill(App,
                    ox + px * cell + (cell - sz) * 0.5f,
                    oy + py * cell + (cell - sz) * 0.5f,
                    sz, sz, 200, 60, 50);
            }
            Painter.Stroke(App, mx, my, mw, mh, 150, 148, 142);
        }

        private void DrawTip()
        {
            float s = Scale;
            Painter.Fill(App, 0f, 0f, App.Width, App.Height, 20, 20, 26, 120);
            float bw = 230f * s;
            float bh = 86f * s;
            float bx = (App.Width - bw) * 0.5f;
            float by = (App.Height - bh) * 0.5f;
            Painter.Fill(App, bx, by, bw, bh, 248, 246, 240);
            Painter.Stroke(App, bx, by, bw, bh, 40, 40, 45);

            string title = "此关正在制作中";
            string sub = "请改选其他关卡，或稍后再来";
            DrawText(App.Assets.FontBig, title,
                     bx + (bw - title.Length * 24f * s) * 0.5f, by + 22f * s, 200, 60, 50);
            DrawText(App.Assets.FontSmall, sub,
                     bx + (bw - sub.Length * 12f * s) * 0.5f, by + 56f * s, 110, 110, 118);
        }

        private void DrawText(Font font, string text, float x, float y, int r, int g, int b)
        {
            if (font == null) return;
            Bindings.JtextPrintx(App.R2d, font, text, Encoding.UTF8.GetByteCount(text),
                (uint)r, (uint)g, (uint)b, 255u, x, y);
        }

        public override void Destroy()
        {
            Free(_view, Bindings.ScrollviewDestroy);
            Free(_confirm, Bindings.ButtonDestroy);
            Free(_back, Bindings.ButtonDestroy);
            for (int i = 0; i < MetaCount; i++) Free(_buttons[i], Bindings.ButtonDestroy);
        }

        private static void Free<T>(T obj, Action<T> destroy)
        {
            if (obj == null) return;
            GC.SuppressFinalize(obj);
            destroy(obj);
        }
    }
}
