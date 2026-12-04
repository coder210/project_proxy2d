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

        // 全部按 16px 网格对齐，视觉语言与游戏场景地图一致。
        private const float BandH = 32f;
        private const float ListX = 16f;
        private const float ListY = 48f;
        private const float ListW = 192f;
        private const float ListH = 256f;
        private const float RowH = 48f;
        private const float RowSpacing = 64f;
        private const float PanelX = 224f;
        private const float PanelY = 48f;
        private const float PanelW = 240f;
        private const float PanelH = 256f;
        private const float PreviewX = 240f;
        private const float PreviewY = 64f;
        private const float PreviewW = 208f;
        private const float PreviewH = 128f;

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
            return File.Exists(AssetPaths.Resolve(Path.Combine("levels", "level" + level + ".tmj")));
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
                Bindings.ScrollviewSetViewPx(_view, ListX * s + App.UiOffsetX, ListY * s, ListW * s, ListH * s);
                Bindings.ScrollviewSetContent(_view, ListW * s,
                    (ListY + MetaCount * RowSpacing + 8f) * s);
            }

            for (int i = 0; i < MetaCount; i++)
            {
                _baseY[i] = ListY + i * RowSpacing;
                float cxPx = (ListX + ListW * 0.5f) * s + App.UiOffsetX;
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
                    UiPalette.InkR, UiPalette.InkG, UiPalette.InkB, 255);
            }
            {
                float cxPx = 280f * s + App.UiOffsetX;
                _back = Bindings.ButtonCreate(App.R2d,
                    cxPx / App.Width, (286f * s) / App.Height,
                    (96f * s) / App.Width, (32f * s) / App.Height);
                ApplyPaperButton(_back);
                Bindings.ButtonSetTextOffset(_back, 0, 2f);
                Bindings.ButtonSetTextx(_back, App.Assets.FontBig, "返回",
                    UiPalette.InkR, UiPalette.InkG, UiPalette.InkB, 255);
            }
        }

        private static void ApplyPaperButton(Button btn)
        {
            if (btn == null) return;
            Bindings.ButtonSetNormalColor(btn, UiPalette.CardR, UiPalette.CardG, UiPalette.CardB, 255);
            Bindings.ButtonSetHoverColor(btn, UiPalette.ButtonHoverR, UiPalette.ButtonHoverG, UiPalette.ButtonHoverB, 255);
            Bindings.ButtonSetPressedColor(btn, UiPalette.ButtonPressedR, UiPalette.ButtonPressedG, UiPalette.ButtonPressedB, 255);
        }

        private void ApplyLevelScroll()
        {
            if (_view == null) return;
            float off = Bindings.ScrollviewGetOffsetY(_view);
            for (int i = 0; i < MetaCount; i++)
                if (_buttons[i] != null)
                    Bindings.ButtonSetPosition(_buttons[i], ListX * Scale + App.UiOffsetX, _baseY[i] * Scale + off);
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
            Painter.Fill(App, 0f, 0f, App.Width, App.Height,
                         UiPalette.PaperR, UiPalette.PaperG, UiPalette.PaperB);
            // 与游戏场景同尺寸的地图网格，让菜单页不是纯表单底。
            Painter.DrawPaperGrid(App, GameConfig.PixelsPerCell * s, 90);
            Painter.Fill(App, 0f, 0f, App.Width, BandH * s,
                         UiPalette.SlateR, UiPalette.SlateG, UiPalette.SlateB, 220);
            DrawText(App.Assets.FontBig, "选择关卡", 16f * s, 6f * s, UiPalette.OnDarkR, UiPalette.OnDarkG, UiPalette.OnDarkB);

            string charText = "当前角色：" + CharacterCatalog.Get(App.SelectedCharId).Name;
            int charW = Bindings.JoyR2dTextMeasureW(App.R2d, App.Assets.FontSmall, charText);
            DrawText(App.Assets.FontSmall, charText,
                App.Width - charW - 16f * s, 11f * s,
                UiPalette.MutedTextR, UiPalette.MutedTextG, UiPalette.MutedTextB);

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
            float x = ListX * s + App.UiOffsetX;
            float y = _baseY[i] * s + (_view != null ? Bindings.ScrollviewGetOffsetY(_view) : 0f);
            float w = ListW * s;
            float h = RowH * s;

            if (sel) Painter.Fill(App, x + 3f * s, y + 3f * s, w, h,
                                  UiPalette.InkR, UiPalette.InkG, UiPalette.InkB, 40);
            Painter.Fill(App, x, y, w, h,
                         sel ? UiPalette.InkR : (hov ? UiPalette.MutedTextR : UiPalette.LineR),
                         sel ? UiPalette.InkG : (hov ? UiPalette.MutedTextG : UiPalette.LineG),
                         sel ? UiPalette.InkB : (hov ? UiPalette.MutedTextB : UiPalette.LineB));
            float bt = sel ? 2.5f * s : (hov ? 1.5f * s : 1f * s);
            Painter.Fill(App, x + bt, y + bt, w - 2f * bt, h - 2f * bt,
                         ready ? UiPalette.CardR : UiPalette.PaperR,
                         ready ? UiPalette.CardG : UiPalette.PaperG,
                         ready ? UiPalette.CardB : UiPalette.PaperB);
            // 选中标记改成墨绿墙块，避免卡通红条。
            if (sel) Painter.Fill(App, x + bt, y + bt, 4f * s, h - 2f * bt,
                                  UiPalette.InkR, UiPalette.InkG, UiPalette.InkB);

            DrawText(App.Assets.FontSmall, (i + 1).ToString("00"),
                     x + 8f * s, y + 16f * s,
                     sel ? UiPalette.InkR : UiPalette.MutedTextR,
                     sel ? UiPalette.InkG : UiPalette.MutedTextG,
                     sel ? UiPalette.InkB : UiPalette.MutedTextB);
            DrawText(App.Assets.FontBig, MetaNames[i], x + 48f * s, y + 8f * s,
                     !ready ? UiPalette.MutedTextR : (sel ? UiPalette.InkR : UiPalette.TextR),
                     !ready ? UiPalette.MutedTextG : (sel ? UiPalette.InkG : UiPalette.TextG),
                     !ready ? UiPalette.MutedTextB : (sel ? UiPalette.InkB : UiPalette.TextB));

            if (!ready)
                DrawText(App.Assets.FontSmall, "制作中", x + w - 56f * s, y + 16f * s,
                         UiPalette.AccentR, UiPalette.AccentG, UiPalette.AccentB);
            else
                Painter.Fill(App, x + w - 16f * s, y + h * 0.5f - 4f * s, 8f * s, 8f * s,
                             UiPalette.InkR, UiPalette.InkG, UiPalette.InkB);
        }

        private void DrawPreviewPanel(int index)
        {
            bool valid = index >= 0 && index < MetaCount;
            bool ready = valid && _ready[index];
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
            if (ready) DrawMiniMap(index, vx, vy, vw, vh);
            else
            {
                Painter.Fill(App, vx, vy, vw, vh,
                             UiPalette.PaperR, UiPalette.PaperG, UiPalette.PaperB);
                Painter.DrawGridRect(App, vx, vy, vw, vh, GameConfig.PixelsPerCell * s, 90);
                Painter.Stroke(App, vx, vy, vw, vh,
                               UiPalette.InkR, UiPalette.InkG, UiPalette.InkB, 120);
                Painter.Fill(App, vx, vy, vw, vh,
                             UiPalette.SlateR, UiPalette.SlateG, UiPalette.SlateB, 140);
                string t = "地图制作中";
                DrawText(App.Assets.FontBig, t,
                         vx + (vw - t.Length * 24f * s) * 0.5f, vy + vh * 0.5f - 12f * s,
                         UiPalette.OnDarkR, UiPalette.OnDarkG, UiPalette.OnDarkB);
            }
            if (!valid) return;

            DrawText(App.Assets.FontBig, MetaNames[index], (PanelX + 16f) * s + App.UiOffsetX, 200f * s,
                     ready ? UiPalette.InkR : UiPalette.MutedTextR,
                     ready ? UiPalette.InkG : UiPalette.MutedTextG,
                     ready ? UiPalette.InkB : UiPalette.MutedTextB);
            DrawText(App.Assets.FontSmall, MetaDescs[index], (PanelX + 16f) * s + App.UiOffsetX, 224f * s,
                     ready ? UiPalette.TextR : 168, ready ? UiPalette.TextG : 168, ready ? UiPalette.TextB : 174);

            float metaX = (PanelX + 16f) * s + App.UiOffsetX;
            if (ready)
            {
                DrawDifficulty(index, metaX, 240f * s);
                DrawText(App.Assets.FontSmall, "敌人 " + LevelEnemyTotal(index + 1),
                         metaX + 112f * s, 240f * s,
                         UiPalette.MutedTextR, UiPalette.MutedTextG, UiPalette.MutedTextB);
            }
            else
                DrawText(App.Assets.FontSmall, "地图制作中，暂不可进入",
                         metaX, 240f * s,
                         UiPalette.AccentR, UiPalette.AccentG, UiPalette.AccentB);
        }

        private void DrawDifficulty(int i, float startX, float y)
        {
            int diff = 1 + i / 2;
            if (diff > 5) diff = 5;
            float s = Scale;
            float pip = 8f * s;
            float gap = 8f * s;
            for (int k = 0; k < 5; k++)
            {
                Painter.Fill(App, startX + k * (pip + gap), y, pip, pip,
                             k < diff ? UiPalette.InkR : UiPalette.LineR,
                             k < diff ? UiPalette.InkG : UiPalette.LineG,
                             k < diff ? UiPalette.InkB : UiPalette.LineB);
            }
        }

        private void DrawMiniMap(int i, float mx, float my, float mw, float mh)
        {
            Painter.Fill(App, mx, my, mw, mh,
                         UiPalette.PaperR, UiPalette.PaperG, UiPalette.PaperB);
            if (!_previewHas[i] || _previewW[i] <= 0 || _previewH[i] <= 0)
            {
                Painter.Stroke(App, mx, my, mw, mh,
                               UiPalette.LineR, UiPalette.LineG, UiPalette.LineB);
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
                    Painter.Fill(App, ox + xx * cell, oy + yy * cell, cell + 0.5f, cell + 0.5f,
                                 UiPalette.InkR, UiPalette.InkG, UiPalette.InkB);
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
                    sz, sz, UiPalette.PlayerR, UiPalette.PlayerG, UiPalette.PlayerB);
            }
            Painter.Stroke(App, mx, my, mw, mh,
                           UiPalette.LineR, UiPalette.LineG, UiPalette.LineB);
        }

        private void DrawTip()
        {
            float s = Scale;
            Painter.Fill(App, 0f, 0f, App.Width, App.Height,
                         UiPalette.SlateR, UiPalette.SlateG, UiPalette.SlateB, 120);
            float bw = 230f * s;
            float bh = 86f * s;
            float bx = (App.Width - bw) * 0.5f;
            float by = (App.Height - bh) * 0.5f;
            Painter.Fill(App, bx, by, bw, bh,
                         UiPalette.PaperR, UiPalette.PaperG, UiPalette.PaperB);
            Painter.Stroke(App, bx, by, bw, bh,
                           UiPalette.InkR, UiPalette.InkG, UiPalette.InkB);

            string title = "此关正在制作中";
            string sub = "请改选其他关卡，或稍后再来";
            DrawText(App.Assets.FontBig, title,
                     bx + (bw - title.Length * 24f * s) * 0.5f, by + 22f * s,
                     UiPalette.AccentR, UiPalette.AccentG, UiPalette.AccentB);
            DrawText(App.Assets.FontSmall, sub,
                     bx + (bw - sub.Length * 12f * s) * 0.5f, by + 56f * s,
                     UiPalette.MutedTextR, UiPalette.MutedTextG, UiPalette.MutedTextB);
        }

        private void DrawText(Font font, string text, float x, float y, int r, int g, int b)
        {
            if (font == null) return;
            Bindings.JtextPrintx(App.R2d, font, text,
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
