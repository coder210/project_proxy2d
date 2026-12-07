using System;
using System.Collections.Generic;
using Joy.Api;
using JoyGame.Net;
using JoyGame.Runtime;

namespace JoyGame.Layers
{
    /// <summary>
    /// 模板 layers/gameplay_controls_layer.cpp 的 joy 控件版：
    /// 左下八向摇杆（移动 + 瞄准角）+ 右下攻击键 + 右上暂停键，全部交给引擎
    /// Joystick / Button 控件绘制和命中。C# 侧只保留 click 门控、0.25 死区与
    /// GameplayInputState 同步；引擎控件吃窗口像素（input.WindowX/Y），
    /// 布局尺寸仍按逻辑像素（Width/Height/Scale）每帧下发。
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

        // 引擎 joystick 内部死区是 0.1，手感要求沿用旧的 0.25；读值后再套一层。
        private const float StickDeadzone = 0.25f;
        // joy_joystick_dir_mode：0=全向，1=四向，2=八向；吸附交给引擎。
        private const int DirMode8Way = 2;

        // 与 AssetLibrary.Load 的 sprites/ui 贴图一致；JoystickSetTextures 按路径加载
        // 并由 JoystickDestroy 释放，Button 贴图则由各 Button 自己持有。
        private const string StickPadPath = "sprites/ui/joystick_circle_pad_c.png";
        private const string StickNubPath = "sprites/ui/joystick_circle_nub_b.png";
        private const string ButtonNormalPath = "sprites/ui/button_circle.png";
        private const string ButtonPressedPath = "sprites/ui/button_circle_highlight.png";

        private readonly GameHost _app;
        private readonly GameplayInputState _input;
        private readonly Action _onPause;

        private Joystick _stick;
        private Button _attackButton;
        private Button _pauseButton;
        // 每个控件独占一份 Image：ButtonDestroy 默认会释放贴图指针，所以销毁前先
        // ButtonClearImages 解绑，再自行释放；不能复用 AssetLibrary 的共享句柄。
        private readonly List<Image> _buttonImages = new List<Image>();

        private bool _stickDragging;
        private bool _attackHeld;
        private bool _prevMouseLeft;
        private bool _showPauseButton = true;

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

            float w = _app.Width > 0 ? _app.Width : 1f;
            float h = _app.Height > 0 ? _app.Height : 1f;
            // JoystickCreate 的 cx/cy/radius_frac 是比例；后续尺寸变化由 SyncLayout 下发逻辑像素。
            _stick = Bindings.JoystickCreate(_app.R2d, StickX / w, StickY / h, StickRadius / w);
            Bindings.JoystickSetTextures(_stick, StickPadPath, StickNubPath);
            Bindings.JoystickSetDirMode(_stick, DirMode8Way);

            _attackButton = CreateButton((AttackX + AttackSize * 0.5f) / w,
                                         (AttackY + AttackSize * 0.5f) / h,
                                         AttackSize / w, AttackSize / h, "攻");
            _pauseButton = CreateButton((PauseX + PauseSize * 0.5f) / w,
                                        (PauseY + PauseSize * 0.5f) / h,
                                        PauseSize / w, PauseSize / h, "||");
            SyncLayout();
        }

        private Button CreateButton(float cx, float cy, float wf, float hf, string label)
        {
            Button btn = Bindings.ButtonCreate(_app.R2d, cx, cy, wf, hf);
            Painter.ApplyPaperButton(btn);
            if (_app.Assets.FontBig != null)
            {
                Bindings.ButtonSetTextx(btn, _app.Assets.FontBig, label, 0, 0, 0, 255);
                Bindings.ButtonSetTextOffset(btn, 0f, 3f * Scale);
            }

            Image normal = TryLoadImage(ButtonNormalPath);
            if (normal != null)
            {
                _buttonImages.Add(normal);
                Bindings.ButtonSetImage(btn, normal);
            }
            Image pressed = TryLoadImage(ButtonPressedPath);
            if (pressed != null)
            {
                _buttonImages.Add(pressed);
                Bindings.ButtonSetPressedImage(btn, pressed);
            }
            return btn;
        }

        private Image TryLoadImage(string path)
        {
            try { return Bindings.ImageCreate(_app.R2d, path); }
            catch (InvalidOperationException) { return null; }
        }

        /// <summary>Width/Height/Scale 变化时同步逻辑像素几何；命中与绘制共用同一份。</summary>
        private void SyncLayout()
        {
            if (_stick == null) return;
            Bindings.JoystickSetPosition(_stick, StickX, StickY);
            Bindings.JoystickSetRadius(_stick, StickRadius);
            Bindings.ButtonSetPosition(_attackButton, AttackX, AttackY);
            Bindings.ButtonSetSize(_attackButton, AttackSize, AttackSize);
            Bindings.ButtonSetPosition(_pauseButton, PauseX, PauseY);
            Bindings.ButtonSetSize(_pauseButton, PauseSize, PauseSize);
        }

        /// <summary>
        /// click 门控照旧：按下沿才命中按钮/摇杆，任意松开清攻击与摇杆；
        /// 优先级暂停 > 攻击 > 摇杆，引擎控件命中统一传窗口像素。
        /// </summary>
        public void HandleUiEvent(InputSnapshot input)
        {
            SyncLayout();

            float wx = input.WindowX;
            float wy = input.WindowY;
            bool pressed = input.MouseLeft;
            bool justPressed = input.MouseLeftDown;
            bool justReleased = !pressed && _prevMouseLeft;

            // 暂停优先：点暂停后吞掉本次 click，避免同一次点击既暂停又开火。
            if (justPressed && _showPauseButton && Bindings.ButtonIsPressed(_pauseButton, wx, wy))
            {
                ClearTouchState();
                Bindings.ButtonSetPressed(_pauseButton, false);
                _prevMouseLeft = true;
                _app.Audio.PlayUi(UiSoundKind.Click);
                _onPause?.Invoke();
                return;
            }

            if (justPressed)
            {
                if (Bindings.ButtonIsPressed(_attackButton, wx, wy))
                {
                    _attackHeld = true;
                    _input.SetTouchAttack(true);
                    Bindings.ButtonSetPressed(_attackButton, true);
                }
                else
                {
                    // TouchDown 内部做 window→logical 换算；半径外的点击不进入拖拽。
                    Bindings.JoystickTouchDown(_stick, wx, wy);
                    _stickDragging = Bindings.JoystickIsDragging(_stick);
                    if (_stickDragging) ApplyStickFromJoy();
                }
            }
            else if (pressed && _stickDragging)
            {
                Bindings.JoystickTouchMove(_stick, wx, wy);
                ApplyStickFromJoy();
            }

            if (justReleased)
            {
                // 任意位置松开都清攻击位，避免残留导致“一直打”。
                if (_attackHeld)
                {
                    _attackHeld = false;
                    _input.SetTouchAttack(false);
                }
                Bindings.ButtonSetPressed(_attackButton, false);
                Bindings.ButtonSetPressed(_pauseButton, false);
                if (_stickDragging)
                {
                    Bindings.JoystickTouchUp(_stick);
                    _stickDragging = false;
                    _input.ClearStickDirections();
                    // 瞄准角 AimStickYawQ 由 PlayScene 按方向掩码锁存，这里不清它。
                }
            }

            Bindings.ButtonIsHovered(_attackButton, wx, wy);
            if (_showPauseButton) Bindings.ButtonIsHovered(_pauseButton, wx, wy);
            _prevMouseLeft = pressed;
        }

        /// <summary>
        /// 引擎死区 0.1 之后再做旧手感要求的 0.25 死区；方向已由 8WAY 模式吸附。
        /// </summary>
        private void ApplyStickFromJoy()
        {
            JoystickGetDirectionResult dir = Bindings.JoystickGetDirection(_stick);
            float len = Bindings.JoystickGetMagnitude(_stick);
            if (len < StickDeadzone)
            {
                _input.SetStick(0f, 0f, 0f);
                return;
            }
            _input.SetStick(dir.X, dir.Y, len);
        }

        private void ClearTouchState()
        {
            if (_attackHeld) _input.SetTouchAttack(false);
            _attackHeld = false;
            Bindings.ButtonSetPressed(_attackButton, false);
            if (_stickDragging)
            {
                Bindings.JoystickTouchUp(_stick);
                _stickDragging = false;
                _input.ClearStickDirections();
            }
        }

        /// <summary>
        /// showPauseButton：暂停菜单打开时不绘制/不命中右上角暂停键；
        /// 键盘方向/攻击只同步控件视觉，玩法位仍由 PlayScene 的 GameplayInputState 维护。
        /// </summary>
        public void Render(bool showPauseButton = true)
        {
            _showPauseButton = showPauseButton;
            SyncLayout();

            if (!_stickDragging)
            {
                // JoystickSetVector 会置 dragging=true；触摸拖拽时绝不覆盖它的状态。
                float sx = 0f;
                float sy = 0f;
                int kb = _input.KeyboardMask;
                if ((kb & Protocol.InputRight) != 0) sx += 1f;
                if ((kb & Protocol.InputLeft) != 0) sx -= 1f;
                if ((kb & Protocol.InputDown) != 0) sy += 1f;
                if ((kb & Protocol.InputUp) != 0) sy -= 1f;
                if (sx != 0f || sy != 0f)
                {
                    float len = (float)Math.Sqrt(sx * sx + sy * sy);
                    sx /= len;
                    sy /= len;
                }
                // (0,0) 走 JoystickReset，键盘松开时摇杆头回中。
                Bindings.JoystickSetVector(_stick, sx, sy);
            }
            Bindings.JoystickDraw(_stick);

            bool kbAttack = (_input.KeyboardMask & Protocol.InputAttack) != 0;
            // 鼠标/触摸按住时以轮询状态为准，避免键盘视觉同步破坏 ButtonIsPressed。
            if (!_attackHeld) Bindings.ButtonSetPressed(_attackButton, kbAttack);
            Bindings.ButtonDraw(_attackButton);

            if (!showPauseButton) return;
            Bindings.ButtonDraw(_pauseButton);
        }

        public void Destroy()
        {
            if (_attackHeld) _input.SetTouchAttack(false);
            _input.ClearStickDirections();
            _stickDragging = false;
            _attackHeld = false;
            _prevMouseLeft = false;

            // 先解绑，避免 ButtonDestroy 顺带释放我们持有的 Image；随后自行释放。
            if (_attackButton != null) Bindings.ButtonClearImages(_attackButton);
            if (_pauseButton != null) Bindings.ButtonClearImages(_pauseButton);
            foreach (Image img in _buttonImages) Free(img, Bindings.ImageDestroy);
            _buttonImages.Clear();

            Free(_stick, Bindings.JoystickDestroy);
            Free(_attackButton, Bindings.ButtonDestroy);
            Free(_pauseButton, Bindings.ButtonDestroy);
            _stick = null;
            _attackButton = null;
            _pauseButton = null;
        }

        private static void Free<T>(T obj, Action<T> destroy)
        {
            if (obj == null) return;
            GC.SuppressFinalize(obj);
            destroy(obj);
        }
    }
}
