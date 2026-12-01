using System;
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

        public MenuLayer(GameHost app)
        {
            _app = app;
        }

        private float Scale => _app.Height / 320.0f;

        private void Cell(int i, out float x, out float y, out float w, out float h)
        {
            float s = Scale;
            w = 128.0f * s;
            h = 48.0f * s;
            float gap = 16.0f * s;
            float block = h * 4 + gap * 3;
            float startY = (_app.Height - block) * 0.5f;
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
                bool hover = input.MouseX >= x && input.MouseX <= x + w &&
                             input.MouseY >= y && input.MouseY <= y + h;

                if (justPressed && hover)
                {
                    // 模板必须互斥，否则一次多点会连发（EXIT 最后会退出）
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

                bool hover = _app.Input.MouseX >= x && _app.Input.MouseX <= x + w &&
                             _app.Input.MouseY >= y && _app.Input.MouseY <= y + h;
                bool down = hover && _app.Input.MouseLeft;

                int r = down ? UiPalette.ButtonPressedR : (hover ? UiPalette.ButtonHoverR : UiPalette.CardR);
                int g = down ? UiPalette.ButtonPressedG : (hover ? UiPalette.ButtonHoverG : UiPalette.CardG);
                int b = down ? UiPalette.ButtonPressedB : (hover ? UiPalette.ButtonHoverB : UiPalette.CardB);
                Painter.Fill(_app, x, y, w, h, r, g, b);
                Painter.Stroke(_app, x, y, w, h,
                               UiPalette.InkR, UiPalette.InkG, UiPalette.InkB);
                // 模板 menu_layer.cpp：button_set_textx(..., simhei_font24 = 24px, ...)
                Painter.TextCenter(_app, Labels[i], x + w * 0.5f, y + h * 0.5f + 3.0f * Scale,
                                   big: true, r: UiPalette.InkR, g: UiPalette.InkG, b: UiPalette.InkB);
            }
        }

        public void Destroy() { }
    }
}
