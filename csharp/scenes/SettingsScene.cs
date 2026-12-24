using ProjectProxy2D.Audio;
using ProjectProxy2D.Config;
using ProjectProxy2D.Input;
using ProjectProxy2D.Render;
using R2d = Sloth.R2d.R2dRenderer;
using Scene = Sloth.Scene.Scene;

namespace ProjectProxy2D.Scenes
{
    /// <summary>
    /// 设置主页：只做分类入口，不直接摆控件。
    /// 卡片式清单：每行「分类名 + 说明 + 当前值摘要 + 右箭头」，左侧分类色条；
    /// 返回行与入口行同宽同左边距。网络 / 声音 / 画面 / 按键绑定 四个子场景
    /// 各自承载具体设置，通过 SettingsNavigation + SceneManager 压栈/弹栈实现。
    /// </summary>
    internal sealed class SettingsScene : Scene
    {
        private static readonly string[] Labels = { "网络设置", "声音设置", "画面设置", "按键绑定" };
        private static readonly string[] Subtitles =
        {
            "服务器 IP 与端口", "音乐与音效音量", "全屏与碰撞框", "键盘与手柄按键",
        };
        private static readonly int[] Routes =
        {
            SettingsNavigation.OpenNetwork,
            SettingsNavigation.OpenAudio,
            SettingsNavigation.OpenDisplay,
            SettingsNavigation.OpenBindings,
        };
        // 左侧分类色条（RGB），给清单一点层次，避免清一色。
        private static readonly int[][] Accents =
        {
            new[] { UiPalette.PlayerR, UiPalette.PlayerG, UiPalette.PlayerB },
            new[] { UiPalette.VictoryTitleR, UiPalette.VictoryTitleG, UiPalette.VictoryTitleB },
            new[] { UiPalette.CinnabarR, UiPalette.CinnabarG, UiPalette.CinnabarB },
            new[] { UiPalette.InkR, UiPalette.InkG, UiPalette.InkB },
        };

        // 入口行九宫格底图：常态白底灰线、悬停浅灰紫立体，与全站按钮统一。
        private const string RowNormalPath = "sprites/ui/uipack/extra/button_rectangle_line.png";
        private const string RowHoverPath = "sprites/ui/uipack/grey/button_rectangle_depth_flat.png";
        private const string ArrowIconPath = "sprites/ui/uipack/grey/arrow_basic_e_dark.png";

        private int _hoverRow = -1;
        private bool _backHovered;

        public SettingsScene(GameApp app) : base(app, "Settings") { }

        private float Scale => App.Height / 320.0f;

        /// <summary>统一内容区左右边界：设计稿 480 宽里 left=64、宽 352，左右对称。</summary>
        private static void ContentRect(GameApp app, out float left, out float width)
        {
            float s = app.Height / 320.0f;
            left = app.UiOffsetX + 64.0f * s;
            width = 352.0f * s;
        }

        /// <summary>分类入口行；静态供冒烟测试与场景共用同一套坐标。</summary>
        internal static void EntryCell(GameApp app, int i, out float x, out float y, out float w, out float h)
        {
            float s = app.Height / 320.0f;
            ContentRect(app, out x, out w);
            h = 44.0f * s;
            y = (48.0f + i * 52.0f) * s;
        }

        /// <summary>底部返回行：与入口行同宽同左边距。</summary>
        internal static void BackCell(GameApp app, out float x, out float y, out float w, out float h)
        {
            float s = app.Height / 320.0f;
            ContentRect(app, out x, out w);
            h = 36.0f * s;
            y = 272.0f * s;
        }

        public override void Load()
        {
            Sloth.Host.log("[settings scene] start");
        }

        public override void Update(float dt)
        {
            InputFrame input = App.Input;
            float mx = input.MouseX, my = input.MouseY;
            _hoverRow = HitRow(mx, my);
            BackCell(App, out float bx, out float by, out float bw, out float bh);
            _backHovered = Sloth.Collision.Collision2d.CheckPointRectangle(mx, my, bx, by, bw, bh);

            if (input.MouseLeftDown)
            {
                if (_hoverRow >= 0)
                {
                    App.Audio.PlayUi(UiSoundKind.Click);
                    App.Scenes.PostUserEvent(SettingsNavigation.Event, Routes[_hoverRow]);
                    return;
                }
                if (_backHovered)
                {
                    App.Audio.PlayUi(UiSoundKind.Click);
                    BackToMain();
                    return;
                }
            }
            if (input.GetKeyDown(Scancodes.Escape)) BackToMain();
        }

        private int HitRow(float x, float y)
        {
            for (int i = 0; i < Labels.Length; i++)
            {
                EntryCell(App, i, out float rx, out float ry, out float rw, out float rh);
                if (Sloth.Collision.Collision2d.CheckPointRectangle(x, y, rx, ry, rw, rh)) return i;
            }
            return -1;
        }

        private void BackToMain() =>
            App.Scenes.PostUserEvent(SettingsNavigation.Event, SettingsNavigation.BackToMain);

        public override void Render()
        {
            Painter.Fill(App, 0f, 0f, App.Width, App.Height, 255, 255, 255, 255);
            ContentRect(App, out float left, out float width);

            float titleW = R2d.TextMeasureW(App.R2d, App.Content.FontTitle, "设置");
            UiText.Draw(App, App.Content.FontTitle, "设置", (App.Width - titleW) * 0.5f,
                        10.0f * Scale, 30, 30, 40);
            // 标题下方细分隔线：FontTitle 28px、标题顶 y=10 占据 [10,38]，
            // 线放在 y=42 与标题留出间距，同时位于首行入口 y=48 之上。
            Painter.Fill(App, left, 42.0f * Scale, width, 1.0f * Scale,
                         UiPalette.LineR, UiPalette.LineG, UiPalette.LineB);

            for (int i = 0; i < Labels.Length; i++)
            {
                EntryCell(App, i, out float x, out float y, out float w, out float h);
                DrawEntryRow(i, x, y, w, h);
            }
            BackCell(App, out float bx, out float by, out float bw, out float bh);
            DrawBackRow(bx, by, bw, bh);
        }

        private void DrawEntryRow(int i, float x, float y, float w, float h)
        {
            bool hover = _hoverRow == i;
            // 九宫格底图（常态白底灰线 / 悬停浅灰紫），贴图缺失时退回纯色纸白卡片。
            float s = Scale;
            float slice = 6.0f * s;
            Sloth.R2d.Image rowImg = App.Content.Icon(hover ? RowHoverPath : RowNormalPath);
            if (rowImg != null)
            {
                Painter.DrawImageSliced(App, rowImg, x, y, w, h, slice, slice, slice, slice);
            }
            else
            {
                Painter.Fill(App, x, y, w, h,
                             hover ? UiPalette.ButtonHoverR : UiPalette.PanelFillR,
                             hover ? UiPalette.ButtonHoverG : UiPalette.PanelFillG,
                             hover ? UiPalette.ButtonHoverB : UiPalette.PanelFillB);
                Painter.Stroke(App, x, y, w, h,
                               hover ? UiPalette.SelFrameR : UiPalette.PanelLineR,
                               hover ? UiPalette.SelFrameG : UiPalette.PanelLineG,
                               hover ? UiPalette.SelFrameB : UiPalette.PanelLineB);
            }
            // 左侧分类色条：上下内缩，避免顶到圆角。
            float barPad = 6.0f * s;
            Painter.Fill(App, x + 4.0f * s, y + barPad, 4.0f * s, h - 2.0f * barPad,
                         Accents[i][0], Accents[i][1], Accents[i][2]);

            float tx = x + 16.0f * s;
            UiText.Draw(App, App.Content.FontBig, Labels[i], tx, y + 4.0f * s,
                        UiPalette.DeepInkR, UiPalette.DeepInkG, UiPalette.DeepInkB);
            UiText.Draw(App, App.Content.FontSmall, Subtitles[i], tx, y + 26.0f * s,
                        UiPalette.MutedTextR, UiPalette.MutedTextG, UiPalette.MutedTextB);

            // 右侧当前值摘要 + 深色右箭头图标
            string summary = Summary(i);
            float arrowSize = 14.0f * s;
            float arrowX = x + w - 8.0f * s - arrowSize;
            float sw = R2d.TextMeasureW(App.R2d, App.Content.FontSmall, summary);
            UiText.Draw(App, App.Content.FontSmall, summary,
                        arrowX - sw - 8.0f * s, y + (h - 14.0f * s) * 0.5f,
                        UiPalette.MutedTextR, UiPalette.MutedTextG, UiPalette.MutedTextB);
            Sloth.R2d.Image arrow = App.Content.Icon(ArrowIconPath);
            if (arrow != null)
                Painter.DrawImage(App, arrow, arrowX, y + (h - arrowSize) * 0.5f, arrowSize, arrowSize);
            else
                UiText.Draw(App, App.Content.FontBig, "→", arrowX, y + (h - 24.0f * s) * 0.5f,
                            UiPalette.InkR, UiPalette.InkG, UiPalette.InkB);
        }

        private string Summary(int i)
        {
            SettingsStore s = App.Settings;
            switch (i)
            {
                case 0: return s.ServerIp + ":" + s.ServerPort.ToString(System.Globalization.CultureInfo.InvariantCulture);
                case 1: return "音乐 " + (int)(s.BgmVolume * 100) + "% · 音效 " + (int)(s.SfxVolume * 100) + "%";
                case 2: return (s.Fullscreen ? "全屏" : "窗口") + " · 碰撞" + (s.ShowCollision ? "开" : "关");
                default: return "键盘 / 手柄";
            }
        }

        private void DrawBackRow(float x, float y, float w, float h)
        {
            float s = Scale;
            float slice = 6.0f * s;
            Sloth.R2d.Image rowImg = App.Content.Icon(_backHovered ? RowHoverPath : RowNormalPath);
            if (rowImg != null)
            {
                Painter.DrawImageSliced(App, rowImg, x, y, w, h, slice, slice, slice, slice);
            }
            else
            {
                Painter.Fill(App, x, y, w, h,
                             _backHovered ? UiPalette.ButtonHoverR : UiPalette.CardR,
                             _backHovered ? UiPalette.ButtonHoverG : UiPalette.CardG,
                             _backHovered ? UiPalette.ButtonHoverB : UiPalette.CardB);
                Painter.Stroke(App, x, y, w, h,
                               UiPalette.LineR, UiPalette.LineG, UiPalette.LineB);
            }
            UiText.DrawCentered(App, App.Content.FontBig, "返回", x + w * 0.5f, y + h * 0.5f,
                                UiPalette.TextR, UiPalette.TextG, UiPalette.TextB);
        }

        public override void Destroy() { }
    }
}
