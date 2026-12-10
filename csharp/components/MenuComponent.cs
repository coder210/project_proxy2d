using System;
using JoyGame.Audio;
using JoyGame.Input;
using JoyGame.Render;
using JoyGame.Scenes;
using Button = Joy.R2d.Button;

namespace JoyGame.Components
{
    /// <summary>
    /// 模板 layers/menu_layer.cpp 的移植：
    /// 白底黑框四按钮（单人游戏/联机游戏/设置/退出），命中互斥，
    /// 点击时 push_user_event(MENU_EVENT, code)。
    /// 四枚按钮走 Joy.R2d 的 Button 控件（Painter.ApplyPaperButton 纸白配色），
    /// 每帧同步逻辑像素矩形，命中用窗口像素坐标。
    /// </summary>
    internal sealed class MenuComponent
    {
        public const int MenuEvent = 0x2;
        public const int MenuStart = 1;
        public const int MenuOnline = 2;
        public const int MenuSettings = 3;
        public const int MenuExit = 4;
        public const int MenuLocalCoop = 5;

        private static readonly string[] Labels = { "单人游戏", "本地双人", "联机游戏", "设置", "退出" };
        private static readonly int[] Codes = { MenuStart, MenuLocalCoop, MenuOnline, MenuSettings, MenuExit };

        private readonly GameApp _app;
        private readonly Button[] _buttons = new Button[Labels.Length];
        private bool _prevMouseLeft;

        public MenuComponent(GameApp app)
        {
            _app = app;

            float s = Scale;
            for (int i = 0; i < _buttons.Length; i++)
            {
                Cell(i, out float x, out float y, out float w, out float h);
                _buttons[i] = Joy.R2d.Button.Create(_app.R2d,
                    (x + w * 0.5f) / _app.Width, (y + h * 0.5f) / _app.Height,
                    w / _app.Width, h / _app.Height);
                Painter.ApplyPaperButton(_buttons[i]);
                Joy.R2d.Button.SetTextOffset(_buttons[i], 0, 3f * s);
                Joy.R2d.Button.SetTextx(_buttons[i], _app.Content.FontBig, Labels[i], 0, 0, 0, 255);
            }
        }

        private float Scale => _app.Height / 320.0f;

        private void Cell(int i, out float x, out float y, out float w, out float h)
        {
            // 模板 menu_layer.cpp：120x44、间距 12、整体垂直居中后再下移 20（按设计稿 480x320）。
            float s = Scale;
            w = 120.0f * s;
            h = 44.0f * s;
            float gap = 12.0f * s;
            float block = h * Labels.Length + gap * (Labels.Length - 1);
            float startY = (_app.Height - block) * 0.5f + 20.0f * s;
            // 按当前逻辑宽度居中：宽屏下等价于设计稿中心 240*s 加 UiOffsetX。
            x = (_app.Width - w) * 0.5f;
            y = startY + (h + gap) * i;
        }

        /// <summary>逻辑分辨率随窗口变化，按钮控件用逻辑像素，因此事件/绘制前都要同步矩形。</summary>
        private void SyncButtons()
        {
            for (int i = 0; i < _buttons.Length; i++)
            {
                if (_buttons[i] == null) continue;
                Cell(i, out float x, out float y, out float w, out float h);
                Joy.R2d.Button.SetPosition(_buttons[i], x, y);
                Joy.R2d.Button.SetSize(_buttons[i], w, h);
            }
        }

        public void HandleUiEvent(InputFrame input)
        {
            SyncButtons();

            float mx = input.WindowX;
            float my = input.WindowY;
            bool held = input.MouseLeft;
            bool click = input.MouseLeftDown;
            bool released = !held && _prevMouseLeft;

            if (click)
            {
                for (int i = 0; i < _buttons.Length; i++)
                {
                    if (_buttons[i] == null || !Joy.R2d.Button.IsPressed(_buttons[i], mx, my)) continue;
                    // 模板必须互斥，否则一次多点会连发（EXIT 最后会退出）
                    _app.Audio.PlayUi(UiSoundKind.Click);
                    _app.Scenes.PostUserEvent(MenuEvent, Codes[i]);
                    _prevMouseLeft = held;
                    return;
                }
            }

            if (released)
            {
                for (int i = 0; i < _buttons.Length; i++)
                    if (_buttons[i] != null) Joy.R2d.Button.SetPressed(_buttons[i], false);
            }

            for (int i = 0; i < _buttons.Length; i++)
                if (_buttons[i] != null) Joy.R2d.Button.IsHovered(_buttons[i], mx, my);

            _prevMouseLeft = held;
        }

        public void Render()
        {
            SyncButtons();
            for (int i = 0; i < _buttons.Length; i++)
                if (_buttons[i] != null) Joy.R2d.Button.Draw(_buttons[i]);
        }

        public void Destroy()
        {
            for (int i = 0; i < _buttons.Length; i++)
            {
                Free(_buttons[i], Joy.R2d.Button.Destroy);
                _buttons[i] = null;
            }
        }

        private static void Free<T>(T obj, Action<T> destroy)
        {
            if (obj == null) return;
            GC.SuppressFinalize(obj);
            destroy(obj);
        }
    }
}
