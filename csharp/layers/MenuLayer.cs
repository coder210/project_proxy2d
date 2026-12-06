using System;
using Joy.Api;
using JoyGame.Runtime;

namespace JoyGame.Layers
{
    /// <summary>
    /// 模板 layers/menu_layer.cpp 的 1:1 移植：
    /// 白底黑框四按钮（单人游戏/联机游戏/设置/退出），命中互斥，
    /// 点击时 push_user_event(MENU_EVENT, code)。
    /// 引擎的 r2d 按钮控件未导出给 C#，这里用 Painter 同几何自绘 + InputSnapshot 命中。
    /// </summary>
    internal sealed class MenuLayer
    {
        public const int MenuEvent = 0x2;
        public const int MenuStart = 1;
        public const int MenuOnline = 2;
        public const int MenuSettings = 3;
        public const int MenuExit = 4;

        private static readonly string[] Labels = { "单人游戏", "联机游戏", "设置", "退出" };
        private static readonly int[] Codes = { MenuStart, MenuOnline, MenuSettings, MenuExit };

        private readonly GameHost _app;
        private bool _prevMouseLeft;

        // 模板引擎 button_draw 的显示色：每帧向目标色靠拢 15%，悬停/按下是渐变而不是瞬变。
        private readonly float[] _dispR = { 255f, 255f, 255f, 255f };
        private readonly float[] _dispG = { 255f, 255f, 255f, 255f };
        private readonly float[] _dispB = { 255f, 255f, 255f, 255f };

        public MenuLayer(GameHost app)
        {
            _app = app;
        }

        private float Scale => _app.Height / 320.0f;

        private void Cell(int i, out float x, out float y, out float w, out float h)
        {
            // 模板 menu_layer.cpp：120x44、间距 12、整体垂直居中后再下移 20（按设计稿 480x320）。
            float s = Scale;
            w = 120.0f * s;
            h = 44.0f * s;
            float gap = 12.0f * s;
            float block = h * 4 + gap * 3;
            float startY = (_app.Height - block) * 0.5f + 20.0f * s;
            x = (_app.Width - w) * 0.5f;
            y = startY + (h + gap) * i;
        }

        public void HandleUiEvent(InputSnapshot input)
        {
            bool pressed = input.MouseLeft;
            bool justPressed = input.MouseLeftDown;
            bool justReleased = !pressed && _prevMouseLeft;

            for (int i = 0; i < Labels.Length; i++)
            {
                Cell(i, out float x, out float y, out float w, out float h);
                bool hover = Bindings.Collision2dCheckPointRectangle(input.MouseX, input.MouseY, x, y, w, h);

                if (justPressed && hover)
                {
                    // 模板必须互斥，否则一次多点会连发（EXIT 最后会退出）
                    _app.Audio.PlayUi(UiSoundKind.Click);
                    _app.Scenes.PostUserEvent(MenuEvent, Codes[i]);
                    break;
                }
                if (justReleased) { /* 按下态只在绘制期按 hover/pressed 计算，无需持久 */ }
            }
            _prevMouseLeft = pressed;
        }

        public void Render()
        {
            for (int i = 0; i < Labels.Length; i++)
            {
                Cell(i, out float x, out float y, out float w, out float h);

                bool hover = Bindings.Collision2dCheckPointRectangle(_app.Input.MouseX, _app.Input.MouseY, x, y, w, h);
                bool down = hover && _app.Input.MouseLeft;

                // 模板 UIStyle::applyPaperButton：常态纯白、悬停浅灰蓝、按下更深。
                int tr = down ? UiPalette.ButtonPressedR : (hover ? UiPalette.ButtonHoverR : 255);
                int tg = down ? UiPalette.ButtonPressedG : (hover ? UiPalette.ButtonHoverG : 255);
                int tb = down ? UiPalette.ButtonPressedB : (hover ? UiPalette.ButtonHoverB : 255);
                const float t = 0.15f;
                _dispR[i] += (tr - _dispR[i]) * t;
                _dispG[i] += (tg - _dispG[i]) * t;
                _dispB[i] += (tb - _dispB[i]) * t;
                Painter.Fill(_app, x, y, w, h, (int)_dispR[i], (int)_dispG[i], (int)_dispB[i]);

                // 模板引擎按钮：1px 外框 + 内缩 1px 再描一圈，形成约 2px 黑框。
                Painter.Stroke(_app, x, y, w, h, 0, 0, 0);
                Painter.Stroke(_app, x + 1f, y + 1f, w - 2f, h - 2f, 0, 0, 0);

                // 模板 menu_layer.cpp：font24、纯黑字、文字下沉 3。
                Painter.TextCenter(_app, Labels[i], x + w * 0.5f, y + h * 0.5f + 3.0f * Scale,
                                   big: true, r: 0, g: 0, b: 0);
            }
        }

        public void Destroy() { }
    }
}
