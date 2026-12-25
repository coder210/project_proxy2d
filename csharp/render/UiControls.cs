using System;
using ProjectProxy2D.Input;
using ProjectProxy2D.Scenes;
using Button = Sloth.R2d.Button;
using Font = Sloth.R2d.Font;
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
}
