using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ProjectProxy2D.Config;
using ProjectProxy2D.World;
using ProjectProxy2D.Audio;
using ProjectProxy2D.Input;
using ProjectProxy2D.Render;
using Button = Sloth.R2d.Button;
using Font = Sloth.R2d.Font;
using R2d = Sloth.R2d.R2dRenderer;
using Scrollview = Sloth.R2d.Scrollview;
using Scene = Sloth.Scene.Scene;

namespace ProjectProxy2D.Scenes
{
    /// <summary>
    /// 模板 scenes/level_select_scene.cpp/.h 的 C# 移植：
    /// 8 关 Master-Detail 列表、地图可用性探测、迷你地图预览、难度/敌人数、
    /// “制作中”模态提示、滚动列表与键盘/鼠标导航。
    /// 确认按钮进入 LoadingScene，返回按钮回到 CharacterSelectScene。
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
        private int _layoutWidth;

        public LevelSelectScene(GameApp app, GameModeKind mode) : base(app, "LevelSelect")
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
            Sloth.Host.log("[level select scene] start...");

            _layoutWidth = App.Width;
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

                LevelMap world = LevelMap.Load(i + 1);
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
            _view = Sloth.R2d.Scrollview.Create(App.R2d, 0f, 0f, 1f, 1f);

            for (int i = 0; i < MetaCount; i++)
            {
                _baseY[i] = ListY + i * RowSpacing;
                _buttons[i] = Sloth.R2d.Button.Create(App.R2d, 0.5f, 0.5f, 0.1f, 0.1f);
                ApplyPaperButton(_buttons[i]);
            }

            _confirm = Sloth.R2d.Button.Create(App.R2d, 0.5f, 0.5f, 0.1f, 0.1f);
            ApplyPaperButton(_confirm);
            Sloth.R2d.Button.SetTextOffset(_confirm, 0, 2f);
            Sloth.R2d.Button.SetTextx(_confirm, App.Content.FontBig, "开始",
                0, 0, 0, 255);

            _back = Sloth.R2d.Button.Create(App.R2d, 0.5f, 0.5f, 0.1f, 0.1f);
            ApplyPaperButton(_back);
            Sloth.R2d.Button.SetTextOffset(_back, 0, 2f);
            Sloth.R2d.Button.SetTextx(_back, App.Content.FontBig, "返回",
                0, 0, 0, 255);

            ApplyLayout();
        }

        public override void Relayout()
        {
            if (_layoutWidth == App.Width) return;
            _layoutWidth = App.Width;
            ApplyLayout();
        }

        /// <summary>
        /// 所有保留控件的布局集中在这里：Button.SetPosition/SetSize 用的是像素坐标，
        /// 必须在逻辑宽度变化后重设，否则 Painter 绘制会跟着新宽度走、按钮和滚动条
        /// 却停在 Load 时的旧坐标。
        /// </summary>
        private void ApplyLayout()
        {
            float s = Scale;

            if (_view != null)
            {
                Sloth.R2d.Scrollview.SetViewPx(_view, ListX * s + App.UiOffsetX, ListY * s, ListW * s, ListH * s);
                Sloth.R2d.Scrollview.SetContent(_view, ListW * s,
                    (ListY + MetaCount * RowSpacing + 8f) * s);
            }

            for (int i = 0; i < MetaCount; i++)
            {
                if (_buttons[i] == null) continue;
                Sloth.R2d.Button.SetSize(_buttons[i], ListW * s, RowH * s);
            }

            Sloth.R2d.Button.SetSize(_confirm, 116f * s, 32f * s);
            Sloth.R2d.Button.SetSize(_back, 96f * s, 32f * s);

            // Button.Create 创建时给的是归一化中心；SetPosition 收的是左上角像素坐标。
            float confirmCx = App.Width - 82f * s;
            float confirmCy = 286f * s;
            Sloth.R2d.Button.SetPosition(_confirm,
                confirmCx - 116f * s * 0.5f, confirmCy - 32f * s * 0.5f);

            float backCx = 280f * s + App.UiOffsetX;
            float backCy = 286f * s;
            Sloth.R2d.Button.SetPosition(_back,
                backCx - 96f * s * 0.5f, backCy - 32f * s * 0.5f);

            ApplyLevelScroll();
            EnsureSelectedVisible();
        }

        private static void ApplyPaperButton(Button btn)
        {
            if (btn == null) return;
            // 模板 UIStyle::applyPaperButton：常态纯白，悬停/按下为浅灰蓝。
            Sloth.R2d.Button.SetNormalColor(btn, 255, 255, 255, 255);
            Sloth.R2d.Button.SetHoverColor(btn, UiPalette.ButtonHoverR, UiPalette.ButtonHoverG, UiPalette.ButtonHoverB, 255);
            Sloth.R2d.Button.SetPressedColor(btn, UiPalette.ButtonPressedR, UiPalette.ButtonPressedG, UiPalette.ButtonPressedB, 255);
        }

        private void ApplyLevelScroll()
        {
            if (_view == null) return;
            float off = Sloth.R2d.Scrollview.GetOffsetY(_view);
            for (int i = 0; i < MetaCount; i++)
                if (_buttons[i] != null)
                    Sloth.R2d.Button.SetPosition(_buttons[i], ListX * Scale + App.UiOffsetX, _baseY[i] * Scale + off);
        }

        private void EnsureSelectedVisible()
        {
            if (_view == null || _selected < 0 || _selected >= MetaCount) return;
            float s = Scale;
            float off = Sloth.R2d.Scrollview.GetOffsetY(_view);
            float viewTop = ListY * s;
            float viewBot = (ListY + ListH) * s;
            float rowTop = _baseY[_selected] * s + off;
            float rowBot = rowTop + RowH * s;
            if (rowTop < viewTop) off += viewTop - rowTop;
            else if (rowBot > viewBot) off -= rowBot - viewBot;
            Sloth.R2d.Scrollview.SetOffset(_view, Sloth.R2d.Scrollview.GetOffsetX(_view), off);
            ApplyLevelScroll();
        }

        public override void HandleEvent(InputFrame input)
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

        public override void HandleUiEvent(InputFrame input)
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
                    if (_buttons[i] != null && Sloth.R2d.Button.IsHovered(_buttons[i], input.WindowX, input.WindowY))
                    {
                        _pressRow = i;
                        _hovered = i;
                        Sloth.R2d.Button.SetPressed(_buttons[i], true);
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
            else if (pressed)
            {
                _hovered = -1;
                for (int i = 0; i < MetaCount; i++)
                    if (_buttons[i] != null && Sloth.R2d.Button.IsHovered(_buttons[i], input.WindowX, input.WindowY))
                        _hovered = i;
                if (_confirm != null) Sloth.R2d.Button.IsHovered(_confirm, input.WindowX, input.WindowY);
                if (_back != null) Sloth.R2d.Button.IsHovered(_back, input.WindowX, input.WindowY);
            }

            if (released)
            {
                if (!_scrollConsumed && _pressRow >= 0)
                {
                    Button row = _buttons[_pressRow];
                    if (row != null && Sloth.R2d.Button.IsHovered(row, input.WindowX, input.WindowY))
                    {
                        App.Audio.PlayUi(UiSoundKind.Click);
                        _selected = _pressRow;
                    }
                }
                _pressRow = -1;
                for (int i = 0; i < MetaCount; i++) if (_buttons[i] != null) Sloth.R2d.Button.SetPressed(_buttons[i], false);
                if (_confirm != null) Sloth.R2d.Button.SetPressed(_confirm, false);
                if (_back != null) Sloth.R2d.Button.SetPressed(_back, false);
                _scrollConsumed = false;
            }
            _prevMouseLeft = pressed;
        }

        private void HandleScroll(InputFrame input, bool down, bool pressed, bool released)
        {
            if (_view == null) return;
            if (down)
            {
                _dragging = Sloth.R2d.Scrollview.Hit(_view, input.WindowX, input.WindowY);
                _dragLastY = input.MouseY;
                _dragMoved = 0f;
            }
            else if (_dragging && pressed)
            {
                float dy = input.MouseY - _dragLastY;
                _dragLastY = input.MouseY;
                Sloth.R2d.Scrollview.SetOffset(_view,
                    Sloth.R2d.Scrollview.GetOffsetX(_view),
                    Sloth.R2d.Scrollview.GetOffsetY(_view) + dy);
                Sloth.R2d.Scrollview.Clamp(_view);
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
            // 模板 level_select_scene.cpp：米色纸底 + 顶部墨色标题带。
            Painter.Fill(App, 0f, 0f, App.Width, App.Height,
                         UiPalette.PageBeigeR, UiPalette.PageBeigeG, UiPalette.PageBeigeB);
            Painter.Fill(App, 0f, 0f, App.Width, BandH * s,
                         UiPalette.SlateR, UiPalette.SlateG, UiPalette.SlateB);
            DrawText(App.Content.FontBig, "选择关卡", 16f * s, 6f * s, UiPalette.OnDarkR, UiPalette.OnDarkG, UiPalette.OnDarkB);

            string charText = "当前角色：" + CharacterCatalog.Get(App.SelectedCharId).Name;
            int charW = Sloth.R2d.R2dRenderer.TextMeasureW(App.R2d, App.Content.FontSmall, charText);
            DrawText(App.Content.FontSmall, charText,
                App.Width - charW - 16f * s, 11f * s,
                200, 200, 208);

            ApplyLevelScroll();
            if (_view != null) Sloth.R2d.Scrollview.Begin(_view);
            for (int i = 0; i < MetaCount; i++) DrawLevel(i);
            if (_view != null) Sloth.R2d.Scrollview.End(_view);

            DrawPreviewPanel(_selected);
            if (_confirm != null) Sloth.R2d.Button.Draw(_confirm);
            if (_back != null) Sloth.R2d.Button.Draw(_back);
            if (_tipActive) DrawTip();
        }

        private void DrawLevel(int i)
        {
            bool sel = i == _selected;
            bool hov = i == _hovered;
            bool ready = _ready[i];
            float s = Scale;
            float x = ListX * s + App.UiOffsetX;
            float y = _baseY[i] * s + (_view != null ? Sloth.R2d.Scrollview.GetOffsetY(_view) : 0f);
            float w = ListW * s;
            float h = RowH * s;

            if (sel) Painter.Fill(App, x + 3f * s, y + 3f * s, w, h, 0, 0, 0, 40);
            Painter.Fill(App, x, y, w, h,
                         sel ? UiPalette.SelFrameR : (hov ? UiPalette.RowHoverR : UiPalette.RowLineR),
                         sel ? UiPalette.SelFrameG : (hov ? UiPalette.RowHoverG : UiPalette.RowLineG),
                         sel ? UiPalette.SelFrameB : (hov ? UiPalette.RowHoverB : UiPalette.RowLineB));
            float bt = sel ? 2.5f * s : (hov ? 1.5f * s : 1f * s);
            Painter.Fill(App, x + bt, y + bt, w - 2f * bt, h - 2f * bt,
                         ready ? UiPalette.CardR : UiPalette.CardDimR,
                         ready ? UiPalette.CardG : UiPalette.CardDimG,
                         ready ? UiPalette.CardB : UiPalette.CardDimB);
            // 选中朱砂左边条（模板 200,60,50）。
            if (sel) Painter.Fill(App, x + bt, y + bt, 4f * s, h - 2f * bt,
                                  UiPalette.CinnabarR, UiPalette.CinnabarG, UiPalette.CinnabarB);

            DrawText(App.Content.FontSmall, (i + 1).ToString("00"),
                     x + 12f * s, y + 16f * s,
                     sel ? UiPalette.CinnabarR : 130,
                     sel ? UiPalette.CinnabarG : 130,
                     sel ? UiPalette.CinnabarB : 138);
            DrawText(App.Content.FontBig, MetaNames[i], x + 40f * s, y + 8f * s,
                     !ready ? 150 : (sel ? UiPalette.DeepInkR : UiPalette.DeepInk2R),
                     !ready ? 150 : (sel ? UiPalette.DeepInkG : UiPalette.DeepInk2G),
                     !ready ? 156 : (sel ? UiPalette.DeepInkB : UiPalette.DeepInk2B));

            if (!ready)
                DrawText(App.Content.FontSmall, "制作中", x + w - 46f * s, y + 17f * s,
                         UiPalette.CinnabarR, UiPalette.CinnabarG, UiPalette.CinnabarB);
            else
                Painter.Fill(App, x + w - 15f * s, y + h * 0.5f - 2.5f * s, 5f * s, 5f * s,
                             120, 150, 110);
        }

        private void DrawPreviewPanel(int index)
        {
            bool valid = index >= 0 && index < MetaCount;
            bool ready = valid && _ready[index];
            float s = Scale;
            float px = PanelX * s + App.UiOffsetX;
            float py = PanelY * s;
            float pw = App.Width - px - 12f * s;
            if (pw < PanelW * s) pw = PanelW * s;
            float ph = PanelH * s;

            Painter.Fill(App, px + 3f * s, py + 3f * s, pw, ph, 0, 0, 0, 26);
            Painter.Fill(App, px, py, pw, ph,
                         UiPalette.PanelFillR, UiPalette.PanelFillG, UiPalette.PanelFillB);
            Painter.Stroke(App, px, py, pw, ph,
                           UiPalette.PanelLineR, UiPalette.PanelLineG, UiPalette.PanelLineB);

            float vx = PreviewX * s + App.UiOffsetX;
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
                DrawText(App.Content.FontBig, t,
                         vx + (vw - t.Length * 24f * s) * 0.5f, vy + vh * 0.5f - 12f * s,
                         UiPalette.OnDarkR, UiPalette.OnDarkG, UiPalette.OnDarkB);
            }
            if (!valid) return;

            float tx = (PanelX + 8f) * s + App.UiOffsetX;
            DrawText(App.Content.FontBig, MetaNames[index], tx, 200f * s,
                     ready ? UiPalette.DeepInkR : 150,
                     ready ? UiPalette.DeepInkG : 150,
                     ready ? UiPalette.DeepInkB : 156);
            DrawText(App.Content.FontSmall, MetaDescs[index], tx, 226f * s,
                     ready ? UiPalette.SubInkR : 168,
                     ready ? UiPalette.SubInkG : 168,
                     ready ? UiPalette.SubInkB : 174);

            float metaX = tx;
            if (ready)
            {
                DrawDifficulty(index, metaX, 246f * s);
                DrawText(App.Content.FontSmall, "敌人 " + LevelEnemyTotal(index + 1),
                         metaX + 70f * s, 244f * s,
                         UiPalette.MutedTextR, UiPalette.MutedTextG, UiPalette.MutedTextB);
            }
            else
                DrawText(App.Content.FontSmall, "地图制作中，暂不可进入",
                         metaX, 245f * s,
                         UiPalette.CinnabarR, UiPalette.CinnabarG, UiPalette.CinnabarB);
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
                             k < diff ? 210 : 200,
                             k < diff ? 150 : 200,
                             k < diff ? 60 : 206);
            }
        }

        private void DrawMiniMap(int i, float mx, float my, float mw, float mh)
        {
            if (!_previewHas[i] || _previewW[i] <= 0 || _previewH[i] <= 0)
            {
                // 模板 draw_mini_map：无预览时居中问号 + 灰描边。
                DrawText(App.Content.FontBig, "?", mx + mw * 0.5f - 12f * Scale,
                         my + mh * 0.5f - 12f * Scale, 150, 150, 156);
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
                    Painter.Fill(App, ox + xx * cell, oy + yy * cell, cell + 0.5f, cell + 0.5f,
                                 60, 60, 68);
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
                    sz, sz, UiPalette.CinnabarR, UiPalette.CinnabarG, UiPalette.CinnabarB);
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
            DrawText(App.Content.FontBig, title,
                     bx + (bw - title.Length * 24f * s) * 0.5f, by + 22f * s,
                     UiPalette.CinnabarR, UiPalette.CinnabarG, UiPalette.CinnabarB);
            DrawText(App.Content.FontSmall, sub,
                     bx + (bw - sub.Length * 12f * s) * 0.5f, by + 56f * s,
                     UiPalette.MutedTextR, UiPalette.MutedTextG, UiPalette.MutedTextB);
        }

        private void DrawText(Font font, string text, float x, float y, int r, int g, int b)
        {
            if (font == null) return;
            Sloth.R2d.Text.Printx(App.R2d, font, text,
                (uint)r, (uint)g, (uint)b, 255u, x, y);
        }

        public override void Destroy()
        {
            Free(_view, Sloth.R2d.Scrollview.Destroy);
            Free(_confirm, Sloth.R2d.Button.Destroy);
            Free(_back, Sloth.R2d.Button.Destroy);
            for (int i = 0; i < MetaCount; i++) Free(_buttons[i], Sloth.R2d.Button.Destroy);
        }

        private static void Free<T>(T obj, Action<T> destroy)
        {
            if (obj == null) return;
            GC.SuppressFinalize(obj);
            destroy(obj);
        }
    }
}
