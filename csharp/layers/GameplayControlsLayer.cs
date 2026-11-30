using System;
using JoyGame.Net;
using JoyGame.Runtime;

namespace JoyGame.Layers
{
    /// <summary>
    /// 模板 layers/gameplay_controls_layer.cpp 的 C# 自绘版本：
    /// 左下八向摇杆（同时提供移动方向与瞄准角）+ 右下攻击键（按住连续攻击）。
    /// C# 绑定未导出 joystick_create/get_direction，因此用 Painter + InputSnapshot 实现。
    /// 所有触摸命中用逻辑坐标，绘制也用逻辑坐标；与键盘共享 GameplayInputState。
    /// </summary>
    internal sealed class GameplayControlsLayer
    {
        private const float StickRadiusDesign = 72f;
        private const float StickMarginDesign = 9.6f;
        private const float StickBottomDesign = 24f;
        private const float AttackSizeDesign = 64f;
        private const float AttackRightDesign = 4f;
        private const float AttackBottomDesign = 6f;

        private readonly GameHost _app;
        private readonly GameplayInputState _input;

        private bool _stickDragging;
        private bool _attackHeld;
        private bool _prevMouseLeft;
        private float _nubX;
        private float _nubY;

        private float Scale => _app.Height / 320.0f;

        private float StickRadius => StickRadiusDesign * Scale;

        private float StickX => StickRadius + StickMarginDesign * Scale;

        private float StickY => _app.Height - StickRadius - StickBottomDesign * Scale;

        private float AttackSize => AttackSizeDesign * Scale;

        private float AttackX => _app.Width - AttackSize - AttackRightDesign * Scale;

        private float AttackY => _app.Height - AttackSize - AttackBottomDesign * Scale;

        public GameplayControlsLayer(GameHost app, GameplayInputState input)
        {
            _app = app;
            _input = input;
        }

        /// <summary>
        /// 与模板HandleEvent相同的语义：攻击键优先，摇杆仅在半径内激活；
        /// 攻击按下置位、任意松手清位；摇杆每次移动先清四方向再重建。
        /// </summary>
        public void HandleUiEvent(InputSnapshot input)
        {
            float mx = input.MouseX;
            float my = input.MouseY;
            bool pressed = input.MouseLeft;
            bool justPressed = input.MouseLeftDown;
            bool justReleased = !pressed && _prevMouseLeft;

            if (justPressed)
            {
                if (InRect(mx, my, AttackX, AttackY, AttackSize, AttackSize))
                {
                    _attackHeld = true;
                    _input.SetTouchAttack(true);
                }
                else if (InCircle(mx, my, StickX, StickY, StickRadius))
                {
                    _stickDragging = true;
                    UpdateStick(mx, my);
                }
            }
            else if (pressed && _stickDragging)
            {
                UpdateStick(mx, my);
            }

            if (justReleased)
            {
                // 模板：无论在哪松开都清攻击位，避免残留导致“一直打”。
                if (_attackHeld)
                {
                    _attackHeld = false;
                    _input.SetTouchAttack(false);
                }
                if (_stickDragging)
                {
                    _stickDragging = false;
                    _input.ClearStickDirections();
                    _nubX = 0f;
                    _nubY = 0f;
                    // 瞄准角保持锁存，仍可朝最后方向开火。
                }
            }

            _prevMouseLeft = pressed;
        }

        private void UpdateStick(float mx, float my)
        {
            float dx = (mx - StickX) / StickRadius;
            float dy = (my - StickY) / StickRadius;
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len > 1f)
            {
                dx /= len;
                dy /= len;
                len = 1f;
            }
            _nubX = dx;
            _nubY = dy;
            _input.SetStick(dx, dy, len);
        }

        private static bool InRect(float x, float y, float rx, float ry, float w, float h)
        {
            return x >= rx && x <= rx + w && y >= ry && y <= ry + h;
        }

        private static bool InCircle(float x, float y, float cx, float cy, float radius)
        {
            float dx = x - cx;
            float dy = y - cy;
            return dx * dx + dy * dy <= radius * radius;
        }

        public void Render()
        {
            float s = Scale;
            float cx = StickX;
            float cy = StickY;
            float r = StickRadius;

            // 键盘方向同步到摇杆显示（模板 Render 的 set_vector 等价），触摸时不覆盖。
            float showX = _nubX;
            float showY = _nubY;
            if (!_stickDragging)
            {
                int kb = _input.KeyboardMask;
                showX = 0f;
                showY = 0f;
                if ((kb & Protocol.InputRight) != 0) showX += 1f;
                if ((kb & Protocol.InputLeft) != 0) showX -= 1f;
                if ((kb & Protocol.InputDown) != 0) showY += 1f;
                if ((kb & Protocol.InputUp) != 0) showY -= 1f;
                if (showX != 0f || showY != 0f)
                {
                    float len = (float)Math.Sqrt(showX * showX + showY * showY);
                    showX /= len;
                    showY /= len;
                }
            }

            // 模板 joy_r2d_joystick_draw：底图铺满直径 2*radius，摇杆头直径 0.8*radius，
            // 头中心按方向偏移 radius（不再用旧自绘的 0.62*radius/18px 固定头）。
            if (_app.Assets.JoystickPadImage != null)
            {
                Painter.Sprite(_app, _app.Assets.JoystickPadImage, cx, cy, r * 2f,
                               226, 226, 232);
            }
            else
            {
                DrawDisk(cx, cy, r, 226, 226, 232, 210, 2.5f * s);
                DrawRing(cx, cy, r, 80, 82, 90, 230);
                DrawRing(cx, cy, r * 0.62f, 150, 150, 158, 140);
                Painter.Line(_app, cx - r * 0.55f, cy, cx + r * 0.55f, cy, 170, 170, 178, 130);
                Painter.Line(_app, cx, cy - r * 0.55f, cx, cy + r * 0.55f, 170, 170, 178, 130);
            }

            float nubR = r * 0.4f;
            float nx = cx + showX * r;
            float ny = cy + showY * r;
            if (_app.Assets.JoystickNubImage != null)
            {
                Painter.Sprite(_app, _app.Assets.JoystickNubImage, nx, ny, nubR * 2f,
                               70, 74, 82);
            }
            else
            {
                DrawDisk(nx, ny, nubR, 70, 74, 82, 245, 3f * s);
                DrawRing(nx, ny, nubR, 30, 32, 38, 255);
            }

            float ax = AttackX + AttackSize * 0.5f;
            float ay = AttackY + AttackSize * 0.5f;
            float ar = AttackSize * 0.5f;
            bool attackPressed = _attackHeld || (_input.KeyboardMask & Protocol.InputAttack) != 0;
            if (attackPressed && _app.Assets.AttackButtonHighlightImage != null)
            {
                Painter.Sprite(_app, _app.Assets.AttackButtonHighlightImage, ax, ay, AttackSize,
                               210, 212, 218);
            }
            else if (_app.Assets.AttackButtonImage != null)
            {
                Painter.Sprite(_app, _app.Assets.AttackButtonImage, ax, ay, AttackSize,
                               248, 246, 240);
            }
            else
            {
                DrawDisk(ax, ay, ar,
                         attackPressed ? 210 : 248,
                         attackPressed ? 212 : 246,
                         attackPressed ? 218 : 240, 245, 3f * s);
                DrawRing(ax, ay, ar, 40, 40, 45, 255);
                DrawRing(ax, ay, ar - 3f * s, 90, 90, 98, 170);
            }
            Painter.TextCenter(_app, "攻", ax, ay + 3f * s,
                               big: true, r: 20, g: 20, b: 25);
        }

        private void DrawDisk(float cx, float cy, float radius,
                              int r, int g, int b, int a, float step)
        {
            if (step <= 0f) step = 3f;
            for (float rr = radius; rr > 0f; rr -= step)
                DrawRing(cx, cy, rr, r, g, b, a);
        }

        private void DrawRing(float cx, float cy, float radius,
                              int r, int g, int b, int a)
        {
            const int Segments = 32;
            for (int i = 0; i < Segments; i++)
            {
                double a1 = i * 2.0 * Math.PI / Segments;
                double a2 = (i + 1) * 2.0 * Math.PI / Segments;
                Painter.Line(_app,
                             cx + (float)(Math.Cos(a1) * radius),
                             cy + (float)(Math.Sin(a1) * radius),
                             cx + (float)(Math.Cos(a2) * radius),
                             cy + (float)(Math.Sin(a2) * radius),
                             r, g, b, a);
            }
        }

        public void Destroy()
        {
            if (_attackHeld) _input.SetTouchAttack(false);
            _input.ClearStickDirections();
            _stickDragging = false;
            _attackHeld = false;
            _prevMouseLeft = false;
            _nubX = 0f;
            _nubY = 0f;
        }
    }
}
