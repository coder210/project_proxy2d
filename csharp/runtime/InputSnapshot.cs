using System;
using Joy.Api;

namespace JoyGame.Runtime
{
    /// <summary>
    /// 帧输入快照：把 Joy.Input 的轮询结果 + 冒烟驱动的模拟按键合成一份状态，
    /// 并提供 GetKeyDown（本帧刚按下）用于场景切换这类边沿触发。
    /// 方法名对齐 Unity 的 Input.GetKey / Input.GetKeyDown。
    /// </summary>
    internal sealed class InputSnapshot
    {
        private const int KeyCount = 512;

        private readonly bool[] _prev = new bool[KeyCount];
        private readonly bool[] _now = new bool[KeyCount];
        private readonly bool[] _simulated = new bool[KeyCount];

        public float MouseX { get; private set; }
        public float MouseY { get; private set; }
        public bool MouseLeft { get; private set; }
        public bool MouseLeftDown { get; private set; }

        private bool _prevMouseLeft;

        public void BeginFrame(Jr2d r2d)
        {
            Array.Copy(_now, _prev, KeyCount);
            for (int i = 0; i < KeyCount; i++)
            {
                _now[i] = _simulated[i] || Joy.Input.key_down(i);
            }
            // 模板按钮命中用 r2d_coordinates_from_window 把窗口坐标换成逻辑坐标
            MouseX = Bindings.JoyR2dWindowToLogicalX(r2d, Joy.Input.mouse_x(), Joy.Input.mouse_y());
            MouseY = Bindings.JoyR2dWindowToLogicalY(r2d, Joy.Input.mouse_x(), Joy.Input.mouse_y());
            _prevMouseLeft = MouseLeft;
            MouseLeft = Joy.Input.mouse_button(1);
            MouseLeftDown = MouseLeft && !_prevMouseLeft;
        }

        public bool GetKey(int scancode)
        {
            return scancode >= 0 && scancode < KeyCount && _now[scancode];
        }

        public bool GetKeyDown(int scancode)
        {
            return scancode >= 0 && scancode < KeyCount && _now[scancode] && !_prev[scancode];
        }

        /// <summary>冒烟驱动用：无窗口环境下模拟按键。</summary>
        public void SetSimulatedKey(int scancode, bool down)
        {
            if (scancode >= 0 && scancode < KeyCount) _simulated[scancode] = down;
        }

        public void ClearSimulatedKeys()
        {
            for (int i = 0; i < KeyCount; i++) _simulated[i] = false;
        }
    }
}
