using System;
using ProjectProxy2D.Audio;
using ProjectProxy2D.Config;
using ProjectProxy2D.Input;
using ProjectProxy2D.Render;
using Image = Sloth.R2d.Image;

namespace ProjectProxy2D.Scenes
{
    /// <summary>
    /// 「声音设置」子场景：音乐 / 音效音量滑条，改动即写 settings.cfg 并同步音频。
    /// 滑条为 C# 自绘（与按钮/输入框同一套 uipack 九宫格贴图，不用引擎默认纯色+黑边 Slider），
    /// 交互按 5% 一档吸附（20 档），跨档播轻反馈音，形成开源音量条常见的刻度阻尼手感。
    /// </summary>
    internal sealed class AudioSettingsScene : SettingsSubScene
    {
        /// <summary>音量档位数：20 档 = 每档 5%。</summary>
        public const int StepCount = 20;
        /// <summary>设计稿像素：thumb 圆形按钮直径，与单元格行高 24 对齐。</summary>
        internal const float ThumbD = 24.0f;
        /// <summary>设计稿像素：滑条轨道高度。</summary>
        private const float TrackH = 14.0f;
        /// <summary>设计稿像素：轨道左右边界。收拢右侧死白并借用标签右侧空白，
        /// 让轨道尽量长；右端 380 与右对齐的 "100%"（宽约 48、贴 440）留 12px 间隙，
        /// 左端 120 与「音乐/音效」标签（宽约 48、起 40）留 32px 间距。</summary>
        private const float TrackLeft = 120.0f;
        private const float TrackRight = 380.0f;
        /// <summary>设计稿像素：两行整体下移，与标题（底边约 y=40）拉开呼吸空间。</summary>
        private const float RowOffsetY = 24.0f;

        /// <summary>轨道底图：与按钮同款的带底部厚度九宫格，赋予立体感（不再是平薄的细线输入框底图）。</summary>
        public const string SliderGrooveTexturePath =
            "sprites/ui/uipack/grey/button_rectangle_depth_line.png";
        public const string SliderThumbTexturePath =
            "sprites/ui/uipack/grey/button_round_depth_line.png";
        public const string SliderThumbHoverTexturePath =
            "sprites/ui/uipack/grey/button_round_depth_border.png";

        private float _bgmValue;
        private float _sfxValue;
        // 当前按压/拖拽中的滑条：-1 无、0 音乐、1 音效；-2 表示尚未初始化。
        private int _drag = -1;
        private int _hover = -1;
        private bool _prevMouseLeft;

        public AudioSettingsScene(GameApp app) : base(app, "AudioSettings") { }

        protected override string Title => "声音设置";

        /// <summary>
        /// 轨道矩形：按设计稿左右边界铺开，垂直居中于行单元格；
        /// 与百分比文字同用 col1 的垂直口径，冒烟测试也用本方法定位点击点。
        /// </summary>
        internal static void SliderRect(GameApp app, int row,
                                        out float x, out float y, out float w, out float h)
        {
            UiLayout.Cell(app, row, 1, out float _, out float cy, out float _, out float ch);
            float s = app.Height / UiLayout.DesignHeight;
            h = TrackH * s;
            x = app.UiOffsetX + TrackLeft * s;
            y = cy + RowOffsetY * s + (ch - h) * 0.5f;
            w = (TrackRight - TrackLeft) * s;
        }

        /// <summary>本页单元格：在公共两列栅格基础上整体下移 RowOffsetY，标签/滑块/百分比统一口径。</summary>
        private static void RowCell(GameApp app, int row, int col,
                                    out float x, out float y, out float w, out float h)
        {
            UiLayout.Cell(app, row, col, out x, out y, out w, out h);
            y += RowOffsetY * (app.Height / UiLayout.DesignHeight);
        }

        private float ThumbDia => ThumbD * Scale;

        protected override void OnLoad()
        {
            _bgmValue = Clamp01(App.Settings.BgmVolume);
            _sfxValue = Clamp01(App.Settings.SfxVolume);
        }

        protected override bool OnUpdate(InputFrame input, bool click)
        {
            bool held = input.MouseLeft;
            bool released = !held && _prevMouseLeft;
            float mx = input.MouseX;
            float my = input.MouseY;

            _hover = -1;
            for (int row = 0; row < 2; row++)
            {
                if (HitTest(App, row, mx, my)) { _hover = row; break; }
            }

            if (click)
            {
                int hit = _hover;
                _drag = hit;
                if (hit >= 0) ApplyPointer(hit, mx);
            }
            else if (held && _drag >= 0)
            {
                // 拖拽期间即便指针短暂移出热区也继续跟随，音量夹在 [0,1]。
                ApplyPointer(_drag, mx);
            }
            if (released) _drag = -1;

            _prevMouseLeft = held;
            SyncSettings();
            return false;
        }

        protected override void OnRelease() => _drag = -1;

        /// <summary>行内热区：覆盖轨道上下各留一点余量，方便触摸抓取，不含右侧百分比文字。</summary>
        private static bool HitTest(GameApp app, int row, float mx, float my)
        {
            SliderRect(app, row, out float x, out float y, out float w, out float h);
            float s = app.Height / UiLayout.DesignHeight;
            float pad = 7.0f * s;
            return mx >= x - pad && mx <= x + w + pad &&
                   my >= y - pad && my <= y + h + pad;
        }

        /// <summary>把指针横坐标换算成 5% 吸附后的音量；跨档时播轻反馈音。</summary>
        private void ApplyPointer(int row, float mx)
        {
            SliderRect(App, row, out float x, out float y, out float w, out float h);
            float thumb = ThumbD * Scale;
            float centerMin = x + thumb * 0.5f;
            float centerMax = x + w - thumb * 0.5f;
            float t = centerMax > centerMin
                ? Clamp01((mx - centerMin) / (centerMax - centerMin))
                : 0f;
            int step = (int)Math.Floor(t * StepCount + 0.5f);
            float value = step / (float)StepCount;
            float cur = row == 0 ? _bgmValue : _sfxValue;
            if (Math.Abs(value - cur) < 0.0001f) return;

            bool crossed = step != StepOf(cur);
            if (row == 0) _bgmValue = value;
            else _sfxValue = value;
            if (crossed) App.Audio.PlayUi(UiSoundKind.Tap);
        }

        private static int StepOf(float value) =>
            (int)Math.Floor(Clamp01(value) * StepCount + 0.5f);

        private void SyncSettings()
        {
            SettingsStore s = App.Settings;
            bool changed = false;
            if (Math.Abs(_bgmValue - s.BgmVolume) > 0.0001f)
            {
                s.BgmVolume = _bgmValue;
                App.Audio.SetBgmVolume(_bgmValue);
                changed = true;
            }
            if (Math.Abs(_sfxValue - s.SfxVolume) > 0.0001f)
            {
                s.SfxVolume = _sfxValue;
                App.Audio.SetSfxVolume(_sfxValue);
                changed = true;
            }
            if (changed) s.Save();
        }

        protected override void OnResetDefaults()
        {
            _bgmValue = 0.5f;
            _sfxValue = 1.0f;
            _drag = -1;
            App.Settings.BgmVolume = 0.5f;
            App.Settings.SfxVolume = 1.0f;
            App.Audio.SetBgmVolume(0.5f);
            App.Audio.SetSfxVolume(1.0f);
            App.Settings.Save();
        }

        protected override void OnRender()
        {
            RowCell(App, 0, 0, out float lx, out float ly, out float lw, out float lh);
            DrawLabel("音乐", lx, ly, lh);
            RowCell(App, 1, 0, out lx, out ly, out lw, out lh);
            DrawLabel("音效", lx, ly, lh);

            DrawSlider(0, _bgmValue);
            DrawSlider(1, _sfxValue);
            // 百分比画在滑块条外的右侧预留区，右对齐到 col1 右边缘；垂直中心与同行标签、滑块对齐。
            RowCell(App, 0, 1, out float cx, out float cy, out float w, out float h);
            UiText.DrawPercent(App, App.Content.FontBig, _bgmValue,
                               cx + w, cy + h * 0.5f);
            RowCell(App, 1, 1, out cx, out cy, out w, out h);
            UiText.DrawPercent(App, App.Content.FontBig, _sfxValue,
                               cx + w, cy + h * 0.5f);
        }

        private void DrawSlider(int row, float value)
        {
            SliderRect(App, row, out float x, out float y, out float w, out float h);
            float s = Scale;
            float thumb = ThumbDia;
            float cy = y + h * 0.5f;
            float centerMin = x + thumb * 0.5f;
            float centerMax = x + w - thumb * 0.5f;
            float thumbCx = centerMin + Clamp01(value) * (centerMax - centerMin);

            // 轨道：与按钮同款的 depth 九宫格底图（白底灰线 + 底部厚度边），带立体感；
            // slice 取 4px，保留圆角与底部厚度，不被 14px 高度压扁。
            Image groove = App.Content.Icon(SliderGrooveTexturePath);
            float slice = 4.0f * s;
            if (groove != null)
                Painter.DrawImageSliced(App, groove, x, y, w, h, slice, slice, slice, slice);
            else
            {
                Painter.Fill(App, x, y, w, h, UiPalette.CardR, UiPalette.CardG, UiPalette.CardB);
                Painter.Stroke(App, x, y, w, h, UiPalette.LineR, UiPalette.LineG, UiPalette.LineB);
            }

            // 已填充段：内缩到轨道内腔，上/左留白避开圆角、下多留一点露出底部厚度边；
            // 用线稿墨色（地图墙体/描边同色），保持黑白线稿 + 灰阶画风。
            float fillW = thumbCx - x;
            if (fillW > 3.0f * s)
            {
                float insetL = 2.0f * s;
                float insetT = 2.0f * s;
                float insetB = 3.0f * s;
                Painter.Fill(App, x + insetL, y + insetT, fillW - insetL, h - insetT - insetB,
                             UiPalette.InkR, UiPalette.InkG, UiPalette.InkB);
            }

            // 圆形 thumb：常态/悬停按压两张 round_depth 贴图，去掉引擎默认黑色方框。
            bool active = _drag == row || _hover == row;
            Image knob = App.Content.Icon(active
                ? SliderThumbHoverTexturePath : SliderThumbTexturePath);
            float kx = thumbCx - thumb * 0.5f;
            float ky = cy - thumb * 0.5f;
            if (knob != null)
                Painter.DrawImage(App, knob, kx, ky, thumb, thumb);
            else
            {
                Painter.Fill(App, kx, ky, thumb, thumb,
                             active ? UiPalette.ButtonHoverR : UiPalette.CardR,
                             active ? UiPalette.ButtonHoverG : UiPalette.CardG,
                             active ? UiPalette.ButtonHoverB : UiPalette.CardB);
                Painter.Stroke(App, kx, ky, thumb, thumb,
                               UiPalette.PanelLineR, UiPalette.PanelLineG, UiPalette.PanelLineB);
            }
        }

        private void DrawLabel(string label, float x, float y, float h)
        {
            float th = UiText.TextHeight(App, App.Content.FontBig, label);
            UiText.Draw(App, App.Content.FontBig, label, x, y + (h - th) * 0.5f, 50, 50, 60);
        }

        private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
    }
}
