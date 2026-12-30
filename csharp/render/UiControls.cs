using System;
using ProjectProxy2D.Audio;
using ProjectProxy2D.Input;
using ProjectProxy2D.Scenes;
using Button = Sloth.R2d.Button;
using Font = Sloth.R2d.Font;
using Image = Sloth.R2d.Image;
using R2d = Sloth.R2d.R2dRenderer;

namespace ProjectProxy2D.Render
{
    /// <summary>
    /// 设置类场景共用的坐标口径：设计稿 480×320，高度固定 320，
    /// 宽度按窗口宽高比自适应，480 设计稿居中偏移 App.UiOffsetX。
    /// 所有布局函数返回逻辑像素矩形，控件创建时再换算成归一化中心/尺寸。
    /// </summary>
    internal static class UiLayout
    {
        public const float DesignWidth = 480f;
        public const float DesignHeight = 320f;

        public static float Scale(GameApp app) => app.Height / DesignHeight;

        /// <summary>把逻辑像素矩形换算成 Button.Create 需要的归一化中心 + 宽高比。</summary>
        public static void NormalizeRect(GameApp app, float x, float y, float w, float h,
                                         out float cx, out float cy, out float wf, out float hf)
        {
            cx = (x + w * 0.5f) / app.Width;
            cy = (y + h * 0.5f) / app.Height;
            wf = w / app.Width;
            hf = h / app.Height;
        }

        /// <summary>两列栅格：col 0 = 标签，col 1 = 控件；与旧 SettingsScene.Cell 口径一致。</summary>
        public static void Cell(GameApp app, int row, int col,
                                out float x, out float y, out float w, out float h)
        {
            float s = Scale(app);
            float labelX = 32.0f * s, fieldX = 176.0f * s;
            float labelW = 128.0f * s, fieldW = 272.0f * s;
            float pad = 8.0f * s;
            if (col == 0) { x = app.UiOffsetX + labelX + pad; w = labelW - 2.0f * pad; }
            else { x = app.UiOffsetX + fieldX + pad; w = fieldW - 2.0f * pad; }
            y = 32.0f * s + row * 40.0f * s + pad;
            h = 24.0f * s;
        }

        /// <summary>
        /// 底部并排两按钮：false = 左「恢复默认」，true = 右「返回」。
        /// 与内容区 [24,456] 左右对齐、等宽居中对称，中间留 16 间距：
        /// 左 [24,232]、右 [248,456]，整组中心 240，与卡片面板对齐。
        /// 四个设置子场景（含按键绑定）共用此口径。
        /// </summary>
        public static void BottomButton(GameApp app, bool right,
                                        out float x, out float y, out float w, out float h)
        {
            float s = Scale(app);
            float contentLeft = 24.0f * s;
            float contentW = 432.0f * s;
            float gap = 16.0f * s;
            w = (contentW - gap) * 0.5f;
            h = 34.0f * s;
            y = 276.0f * s;
            x = app.UiOffsetX + contentLeft + (right ? w + gap : 0f);
        }
    }

    /// <summary>
    /// 统一纸白风格按钮：创建 / 命中 / 悬停 / 释放 / 重排 / 绘制 / 销毁一处收敛，
    /// 消除各页各写一遍三态配色和 GC.SuppressFinalize 的重复。
    /// 外接矩形用逻辑像素，命中传窗口坐标（引擎控件内部换算）。
    /// </summary>
    internal sealed class UiButton
    {
        private readonly GameApp _app;
        private Button _btn;

        public UiButton(GameApp app, float x, float y, float w, float h, string text)
        {
            _app = app;
            UiLayout.NormalizeRect(app, x, y, w, h, out float cx, out float cy, out float wf, out float hf);
            _btn = Button.Create(app.R2d, cx, cy, wf, hf);
            Painter.ApplyTexturedButton(app, _btn);
            // 按钮 34px、纹理上下约 2px 圆角边，文字用 FontBig(24px) 垂直居中即可，
            // 不再额外下移 3px，避免文字压到/超出底图下边缘。
            Button.SetTextOffset(_btn, 0, 0f);
            Button.SetTextx(_btn, app.Content.FontBig, text,
                UiPalette.DeepInkR, UiPalette.DeepInkG, UiPalette.DeepInkB, 255);
        }

        /// <summary>切换态按钮刷新文案（如「全屏：开/关」）。</summary>
        public void SetText(string text)
        {
            if (_btn == null) return;
            Button.SetTextx(_btn, _app.Content.FontBig, text,
                UiPalette.DeepInkR, UiPalette.DeepInkG, UiPalette.DeepInkB, 255);
        }

        public void Relayout(float x, float y, float w, float h)
        {
            if (_btn == null) return;
            Button.SetPosition(_btn, x, y);
            Button.SetSize(_btn, w, h);
        }

        public bool Hit(InputFrame input) => _btn != null && Button.IsPressed(_btn, input.WindowX, input.WindowY);

        public void UpdateHover(InputFrame input)
        {
            if (_btn != null) Button.IsHovered(_btn, input.WindowX, input.WindowY);
        }

        public void Release()
        {
            if (_btn != null) Button.SetPressed(_btn, false);
        }

        public void Draw()
        {
            if (_btn != null) Button.Draw(_btn);
        }

        public void Destroy()
        {
            if (_btn == null) return;
            GC.SuppressFinalize(_btn);
            Button.Destroy(_btn);
            _btn = null;
        }
    }

    /// <summary>场景共用的文字绘制辅助：支持居中、测高、滑块百分比。</summary>
    internal static class UiText
    {
        public static float TextHeight(GameApp app, Font font, string text)
        {
            if (font == null || string.IsNullOrEmpty(text)) return 0f;
            return R2d.TextMeasureH(app.R2d, font, text);
        }

        public static void Draw(GameApp app, Font font, string text, float x, float y,
                                int r, int g, int b)
        {
            if (font == null) return;
            Sloth.R2d.Text.Printx(app.R2d, font, text,
                                  (uint)r, (uint)g, (uint)b, 255u, x, y);
        }

        public static void DrawCentered(GameApp app, Font font, string text, float cx, float cy,
                                        int r, int g, int b)
        {
            if (font == null || string.IsNullOrEmpty(text)) return;
            float tw = R2d.TextMeasureW(app.R2d, font, text);
            float th = TextHeight(app, font, text);
            Draw(app, font, text, cx - tw * 0.5f, cy - th * 0.5f, r, g, b);
        }

        public static void DrawPercent(GameApp app, Font font, float value, float rightX, float cy)
        {
            string text = ((int)(value * 100.0f)).ToString(System.Globalization.CultureInfo.InvariantCulture) + "%";
            int tw = R2d.TextMeasureW(app.R2d, font, text);
            float th = TextHeight(app, font, text);
            Draw(app, font, text, rightX - tw, cy - th * 0.5f, 50, 50, 60);
        }
    }

    /// <summary>
    /// 自绘音量滑条（声音设置页、暂停设置页共用）：与按钮同款 depth 九宫格轨道 +
    /// 圆形 thumb + 线稿墨色填充，按 5% 一档吸附（20 档），跨档播轻反馈音。
    /// 外接矩形用逻辑像素，命中/拖拽用逻辑坐标（input.MouseX/MouseY）。
    /// </summary>
    internal sealed class UiVolumeSlider
    {
        public const int StepCount = 20;
        /// <summary>设计稿像素：thumb 圆形按钮直径、轨道高度、热区上下余量。</summary>
        public const float ThumbD = 24.0f;
        public const float TrackH = 14.0f;
        private const float HitPad = 7.0f;
        private const float Slice = 4.0f;

        public const string GrooveTexturePath =
            "sprites/ui/uipack/grey/button_rectangle_depth_line.png";
        public const string ThumbTexturePath =
            "sprites/ui/uipack/grey/button_round_depth_line.png";
        public const string ThumbHoverTexturePath =
            "sprites/ui/uipack/grey/button_round_depth_border.png";

        private readonly GameApp _app;
        private float _value;
        private bool _dragging;
        private bool _hover;

        public UiVolumeSlider(GameApp app, float initial)
        {
            _app = app;
            _value = Clamp01(initial);
        }

        public float Value => _value;

        public void SetValue(float value) => _value = Clamp01(value);
        public void SetPressed(bool pressed) => _dragging = pressed;

        /// <summary>热区命中：覆盖轨道上下各留余量，方便触摸抓取。</summary>
        public bool HitTest(float x, float y, float w, float h, float mx, float my, float s)
        {
            float pad = HitPad * s;
            return mx >= x - pad && mx <= x + w + pad &&
                   my >= y - pad && my <= y + h + pad;
        }

        /// <summary>返回本帧是否命中/正在拖拽本滑条（供多滑条场景决定捕获权）。</summary>
        public bool IsHovered => _hover;
        public bool IsDragging => _dragging;

        /// <summary>在 hit 命中时捕获按压并按指针横坐标吸附到 5% 档位；跨档播 Tap。</summary>
        public void OnPress(float x, float w, float mx, float s)
        {
            _dragging = true;
            ApplyPointer(x, w, mx, s);
        }

        /// <summary>拖拽期间即便指针略移出热区也继续跟随。</summary>
        public void OnDrag(float x, float w, float mx, float s)
        {
            if (_dragging) ApplyPointer(x, w, mx, s);
        }

        public void UpdateHover(float x, float y, float w, float h, float mx, float my, float s)
        {
            _hover = HitTest(x, y, w, h, mx, my, s);
        }

        private void ApplyPointer(float x, float w, float mx, float s)
        {
            float thumb = ThumbD * s;
            float centerMin = x + thumb * 0.5f;
            float centerMax = x + w - thumb * 0.5f;
            float t = centerMax > centerMin
                ? Clamp01((mx - centerMin) / (centerMax - centerMin))
                : 0f;
            int step = (int)Math.Floor(t * StepCount + 0.5f);
            float value = step / (float)StepCount;
            if (Math.Abs(value - _value) < 0.0001f) return;

            bool crossed = step != StepOf(_value);
            _value = value;
            if (crossed) _app.Audio.PlayUi(UiSoundKind.Tap);
        }

        public static int StepOf(float value) =>
            (int)Math.Floor(Clamp01(value) * StepCount + 0.5f);

        public void Draw(float x, float y, float w, float h)
        {
            float s = _app.Height / UiLayout.DesignHeight;
            float thumb = ThumbD * s;
            float cy = y + h * 0.5f;
            float centerMin = x + thumb * 0.5f;
            float centerMax = x + w - thumb * 0.5f;
            float thumbCx = centerMin + Clamp01(_value) * (centerMax - centerMin);

            // 轨道：与按钮同款 depth 九宫格底图（白底灰线 + 底部厚度边），带立体感。
            Image groove = _app.Content.Icon(GrooveTexturePath);
            float slice = Slice * s;
            if (groove != null)
                Painter.DrawImageSliced(_app, groove, x, y, w, h, slice, slice, slice, slice);
            else
            {
                Painter.Fill(_app, x, y, w, h, UiPalette.CardR, UiPalette.CardG, UiPalette.CardB);
                Painter.Stroke(_app, x, y, w, h, UiPalette.LineR, UiPalette.LineG, UiPalette.LineB);
            }

            // 已填充段：内缩到轨道内腔，露出底部厚度边；用线稿墨色贴合黑白线稿画风。
            float fillW = thumbCx - x;
            if (fillW > 3.0f * s)
            {
                float insetL = 2.0f * s;
                float insetT = 2.0f * s;
                float insetB = 3.0f * s;
                Painter.Fill(_app, x + insetL, y + insetT, fillW - insetL, h - insetT - insetB,
                             UiPalette.InkR, UiPalette.InkG, UiPalette.InkB);
            }

            // 圆形 thumb：常态/悬停按压两张 round_depth 贴图，去掉引擎默认黑色方框。
            bool active = _dragging || _hover;
            Image knob = _app.Content.Icon(active ? ThumbHoverTexturePath : ThumbTexturePath);
            float kx = thumbCx - thumb * 0.5f;
            float ky = cy - thumb * 0.5f;
            if (knob != null)
                Painter.DrawImage(_app, knob, kx, ky, thumb, thumb);
            else
            {
                Painter.Fill(_app, kx, ky, thumb, thumb,
                             active ? UiPalette.ButtonHoverR : UiPalette.CardR,
                             active ? UiPalette.ButtonHoverG : UiPalette.CardG,
                             active ? UiPalette.ButtonHoverB : UiPalette.CardB);
                Painter.Stroke(_app, kx, ky, thumb, thumb,
                               UiPalette.PanelLineR, UiPalette.PanelLineG, UiPalette.PanelLineB);
            }
        }

        private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
    }
}
