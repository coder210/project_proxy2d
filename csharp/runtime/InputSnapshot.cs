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

        /// <summary>窗口坐标（引擎控件命中/拖拽接口需要原始窗口坐标）。</summary>
        public float WindowX { get; private set; }
        public float WindowY { get; private set; }
        /// <summary>逻辑坐标（C# 自绘矩形命中使用）。</summary>
        public float MouseX { get; private set; }
        public float MouseY { get; private set; }
        public bool MouseLeft { get; private set; }
        public bool MouseLeftDown { get; private set; }

        /// <summary>本帧任意键盘按下（模板 LevelSelect 的模态提示任意键关闭）。</summary>
        public bool AnyKeyDown { get; private set; }

        private bool _prevMouseLeft;

        public void BeginFrame(Jr2d r2d)
        {
            ApplyKeyboardRequest();
            Array.Copy(_now, _prev, KeyCount);
            AnyKeyDown = false;
            for (int i = 0; i < KeyCount; i++)
            {
                _now[i] = _simulated[i] || Joy.Input.key_down(i);
                if (_now[i] && !_prev[i]) AnyKeyDown = true;
            }
            // 引擎控件内部会做 window→logical 换算，必须传原始窗口坐标
            WindowX = Joy.Input.mouse_x();
            WindowY = Joy.Input.mouse_y();
            // C# 自绘矩形按逻辑坐标比较
            MouseX = Bindings.JoyR2dWindowToLogicalX(r2d, WindowX, WindowY);
            MouseY = Bindings.JoyR2dWindowToLogicalY(r2d, WindowX, WindowY);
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

        /// <summary>
        /// 本帧是否按下过该键。与 GetKeyDown 的区别：额外读取引擎的帧级按下边沿，
        /// 因此能捕获"同一帧内 down+up"的合成按键——安卓软键盘的退格就是这种。
        /// </summary>
        public bool GetKeyWasPressed(int scancode)
        {
            if (scancode < 0 || scancode >= KeyCount) return false;
            return (_now[scancode] && !_prev[scancode]) || Bindings.JoyInputWasKeyPressed(scancode);
        }

        /// <summary>
        /// 是否使用软键盘/IME 输入。安卓没有实体键盘，必须显式拉起输入法并消费
        /// 本帧文字；桌面保持原有的 scancode 路径，行为完全不变。
        /// </summary>
        public bool SoftKeyboard => OperatingSystem.IsAndroid();

        /// <summary>本帧 IME 提交的文字；非安卓或本帧没输入时返回空串。</summary>
        public string TakeTypedText()
        {
            return SoftKeyboard ? Joy.Input.text_input() : string.Empty;
        }

        // 软键盘请求延后一帧、只执行最后一次：同帧内"点 A 失焦(收键盘) → 点 B 聚焦(弹键盘)"
        // 若立刻 Stop+Start，Android 的 IME 隐藏/显示是异步投递的，show 会被未完成的 hide 吞掉。
        private const int KbNone = 0, KbShow = 1, KbHide = 2;
        private int _keyboardRequest;

        public void ShowSoftKeyboard()
        {
            if (SoftKeyboard) _keyboardRequest = KbShow;
        }

        public void HideSoftKeyboard()
        {
            if (SoftKeyboard) _keyboardRequest = KbHide;
        }

        private void ApplyKeyboardRequest()
        {
            if (!SoftKeyboard || _keyboardRequest == KbNone) return;
            if (_keyboardRequest == KbShow) Joy.Input.start_text_input();
            else Joy.Input.stop_text_input();
            _keyboardRequest = KbNone;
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
