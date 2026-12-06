using System;
using Joy.Api;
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
        // 触屏控件尺寸：原来照搬 480x320 设计稿的 72/64 逻辑像素，在按屏幕高度缩放的
        // 手机上直径占了 45% 屏高（约 9 格地图），显得过大。统一缩到 56（约 35% 屏高），
        // 攻击键同比缩小，命中半径与显示仍由同一常量推导。
        private const float StickRadiusDesign = 56f;
        private const float StickMarginDesign = 9.6f;
        private const float StickBottomDesign = 20f;
        private const float AttackSizeDesign = 56f;
        private const float AttackRightDesign = 4f;
        private const float AttackBottomDesign = 6f;
        // 暂停按钮与模板 PauseMenuLayer::syncLayout 一致：右上角 36x36、四周留边 8。
        private const float PauseSizeDesign = 36f;
        private const float PauseRightDesign = 8f;
        private const float PauseTopDesign = 8f;

        private readonly GameHost _app;
        private readonly GameplayInputState _input;
        private readonly Action _onPause;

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

        private float PauseSize => PauseSizeDesign * Scale;

        private float PauseX => _app.Width - PauseSize - PauseRightDesign * Scale;

        private float PauseY => PauseTopDesign * Scale;

        public GameplayControlsLayer(GameHost app, GameplayInputState input, Action onPause)
        {
            _app = app;
            _input = input;
            _onPause = onPause;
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

            // 触屏暂停按钮：命中优先于攻击/摇杆，避免同一次点击既暂停又开火。
            if (justPressed && Bindings.Collision2dCheckPointRectangle(mx, my, PauseX, PauseY, PauseSize, PauseSize))
            {
                ClearTouchState();
                _prevMouseLeft = true;
                _app.Audio.PlayUi(UiSoundKind.Click);
                _onPause?.Invoke();
                return;
            }

            if (justPressed)
            {
                if (Bindings.Collision2dCheckPointRectangle(mx, my, AttackX, AttackY, AttackSize, AttackSize))
                {
                    _attackHeld = true;
                    _input.SetTouchAttack(true);
                }
                else if (Bindings.Collision2dCheckPointCircle(mx, my, StickX, StickY, StickRadius))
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

        private void ClearTouchState()
        {
            if (_attackHeld) _input.SetTouchAttack(false);
            _attackHeld = false;
            if (_stickDragging) _input.ClearStickDirections();
            _stickDragging = false;
            _nubX = 0f;
            _nubY = 0f;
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

            // 模板 joystick_update_drag：死区内清零方向并把摇杆头回中。
            if (len < 0.25f)
            {
                _nubX = 0f;
                _nubY = 0f;
                _input.SetStick(0f, 0f, 0f);
                return;
            }

            // 模板 joystick_apply_dir_mode(JOYSTICK_DIR_8WAY)：吸附到最近 45°，
            // 保留原始强度；摇杆头也沿吸附后的方向滑动。
            const float step = (float)(Math.PI * 0.25);
            float ang = (float)Math.Atan2(dy, dx);
            float snap = (float)Math.Floor(Math.Abs(ang) / step + 0.5f) * Math.Sign(ang) * step;
            dx = (float)Math.Cos(snap) * len;
            dy = (float)Math.Sin(snap) * len;

            _nubX = dx;
            _nubY = dy;
            _input.SetStick(dx, dy, len);
        }

        /// <summary>
        /// showPauseButton：暂停菜单打开时不画右上角「||」，
        /// 与模板 PauseMenuLayer 仅在 PAGE_NONE 绘制暂停按钮的行为一致。
        /// </summary>
        public void Render(bool showPauseButton = true)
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
                               UiPalette.ButtonHoverR, UiPalette.ButtonHoverG, UiPalette.ButtonHoverB);
            }
            else
            {
                DrawDisk(cx, cy, r, UiPalette.ButtonHoverR, UiPalette.ButtonHoverG, UiPalette.ButtonHoverB, 210);
                DrawRing(cx, cy, r, UiPalette.MutedTextR, UiPalette.MutedTextG, UiPalette.MutedTextB, 230);
                DrawRing(cx, cy, r * 0.62f, UiPalette.LineR, UiPalette.LineG, UiPalette.LineB, 140);
                Painter.Line(_app, cx - r * 0.55f, cy, cx + r * 0.55f, cy,
                             UiPalette.LineR, UiPalette.LineG, UiPalette.LineB, 130);
                Painter.Line(_app, cx, cy - r * 0.55f, cx, cy + r * 0.55f,
                             UiPalette.LineR, UiPalette.LineG, UiPalette.LineB, 130);
            }

            float nubR = r * 0.4f;
            float nx = cx + showX * r;
            float ny = cy + showY * r;
            if (_app.Assets.JoystickNubImage != null)
            {
                Painter.Sprite(_app, _app.Assets.JoystickNubImage, nx, ny, nubR * 2f,
                               UiPalette.SlateR, UiPalette.SlateG, UiPalette.SlateB);
            }
            else
            {
                DrawDisk(nx, ny, nubR, UiPalette.SlateR, UiPalette.SlateG, UiPalette.SlateB, 245);
                DrawRing(nx, ny, nubR, UiPalette.InkR, UiPalette.InkG, UiPalette.InkB, 255);
            }

            float ax = AttackX + AttackSize * 0.5f;
            float ay = AttackY + AttackSize * 0.5f;
            float ar = AttackSize * 0.5f;
            bool attackPressed = _attackHeld || (_input.KeyboardMask & Protocol.InputAttack) != 0;
            if (attackPressed && _app.Assets.AttackButtonHighlightImage != null)
            {
                Painter.Sprite(_app, _app.Assets.AttackButtonHighlightImage, ax, ay, AttackSize,
                               UiPalette.ButtonPressedR, UiPalette.ButtonPressedG, UiPalette.ButtonPressedB);
            }
            else if (_app.Assets.AttackButtonImage != null)
            {
                Painter.Sprite(_app, _app.Assets.AttackButtonImage, ax, ay, AttackSize,
                               UiPalette.PaperR, UiPalette.PaperG, UiPalette.PaperB);
            }
            else
            {
                DrawDisk(ax, ay, ar,
                         attackPressed ? UiPalette.ButtonPressedR : UiPalette.PaperR,
                         attackPressed ? UiPalette.ButtonPressedG : UiPalette.PaperG,
                         attackPressed ? UiPalette.ButtonPressedB : UiPalette.PaperB, 245);
                DrawRing(ax, ay, ar, UiPalette.SlateR, UiPalette.SlateG, UiPalette.SlateB, 255);
                DrawRing(ax, ay, ar - 3f * s,
                         UiPalette.MutedTextR, UiPalette.MutedTextG, UiPalette.MutedTextB, 170);
            }
            Painter.TextCenter(_app, "攻", ax, ay + 3f * s,
                               big: true, r: UiPalette.InkR, g: UiPalette.InkG, b: UiPalette.InkB);

            if (!showPauseButton) return;

            // 模板暂停按钮：applyPaperButton 的纸白/悬停/按下三态 + 墨色「||」文字。
            float px = PauseX;
            float py = PauseY;
            float ps = PauseSize;
            bool pauseHover = Bindings.Collision2dCheckPointRectangle(_app.Input.MouseX, _app.Input.MouseY, px, py, ps, ps);
            bool pauseDown = pauseHover && _app.Input.MouseLeft;
            Painter.Fill(_app, px, py, ps, ps,
                         pauseDown ? UiPalette.ButtonPressedR : (pauseHover ? UiPalette.ButtonHoverR : UiPalette.CardR),
                         pauseDown ? UiPalette.ButtonPressedG : (pauseHover ? UiPalette.ButtonHoverG : UiPalette.CardG),
                         pauseDown ? UiPalette.ButtonPressedB : (pauseHover ? UiPalette.ButtonHoverB : UiPalette.CardB));
            Painter.Stroke(_app, px, py, ps, ps,
                           UiPalette.InkR, UiPalette.InkG, UiPalette.InkB);
            Painter.TextCenter(_app, "||", px + ps * 0.5f, py + ps * 0.5f + 1f * s,
                               big: true,
                               r: UiPalette.InkR, g: UiPalette.InkG, b: UiPalette.InkB);
        }

        // 圆的分段数：与原来手画折线一致（32 段），保证替换后外形不变。
        private const int CircleSegments = 32;

        private void DrawDisk(float cx, float cy, float radius,
                              int r, int g, int b, int a)
        {
            SetColor(r, g, b, a);
            Bindings.ShapeDrawCircle(_app.R2d, "fill", cx, cy, radius, CircleSegments);
        }

        private void DrawRing(float cx, float cy, float radius,
                              int r, int g, int b, int a)
        {
            SetColor(r, g, b, a);
            Bindings.ShapeDrawCircle(_app.R2d, "line", cx, cy, radius, CircleSegments);
        }

        private void SetColor(int r, int g, int b, int a)
        {
            Bindings.R2dSetColorf(_app.R2d, r / 255f, g / 255f, b / 255f, a / 255f);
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
