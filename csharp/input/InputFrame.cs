using System;
using R2d = Sloth.R2d.R2dRenderer;

namespace ProjectProxy2D.Input
{
    /// <summary>
    /// 帧输入快照：键盘状态与按下边沿直接读 joy 的帧级输入，
    /// C# 侧只补充鼠标逻辑坐标换算和软键盘请求。方法名对齐 Unity 的
    /// Input.GetKey / Input.GetKeyDown。
    /// </summary>
    internal sealed class InputFrame
    {
        private const int KeyCount = 512;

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

        public void BeginFrame(R2d r2d)
        {
            ApplyKeyboardRequest();
            AnyKeyDown = false;
            for (int i = 0; i < KeyCount; i++)
            {
                if (Sloth.Core.InputState.WasKeyPressed(i)) AnyKeyDown = true;
            }
            // 引擎控件内部会做 window→logical 换算，必须传原始窗口坐标
            WindowX = Sloth.Input.mouse_x();
            WindowY = Sloth.Input.mouse_y();
            // C# 自绘矩形按逻辑坐标比较
            MouseX = Sloth.R2d.R2dRenderer.WindowToLogicalX(r2d, WindowX, WindowY);
            MouseY = Sloth.R2d.R2dRenderer.WindowToLogicalY(r2d, WindowX, WindowY);
            _prevMouseLeft = MouseLeft;
            MouseLeft = Sloth.Input.mouse_button(1);
            MouseLeftDown = MouseLeft && !_prevMouseLeft;
        }

        public bool GetKey(int scancode)
        {
            return scancode >= 0 && scancode < KeyCount && Sloth.Input.key_down(scancode);
        }

        public bool GetKeyDown(int scancode)
        {
            return scancode >= 0 && scancode < KeyCount &&
                   Sloth.Core.InputState.WasKeyPressed(scancode);
        }

        /// <summary>
        /// 保留给“同一帧 down+up”也需捕获的文字输入调用点；边沿现已统一由 joy 提供，
        /// 与 GetKeyDown 等价。
        /// </summary>
        public bool GetKeyWasPressed(int scancode) => GetKeyDown(scancode);

        /// <summary>
        /// 是否使用 IME/文本输入通道。桌面系统输入法和安卓软键盘都会把上屏字符
        /// 提交到 SDL_EVENT_TEXT_INPUT，统一从这里消费；桌面仍保留 scancode 兜底
        /// （文本输入未激活时）。
        /// </summary>
        public bool SoftKeyboard => true;

        /// <summary>本帧 IME 提交的文字；没有输入时返回空串。</summary>
        public string TakeTypedText()
        {
            return Sloth.Input.text_input();
        }

        /// <summary>输入法正在拼写（pinyin 等尚未上屏），此期间不应再用按键兜底插字符。</summary>
        public bool IsComposing => Sloth.Input.text_composing();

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
            if (_keyboardRequest == KbShow) Sloth.Input.start_text_input();
            else Sloth.Input.stop_text_input();
            _keyboardRequest = KbNone;
        }

        /// <summary>冒烟驱动用：把按键喂给 joy 输入层，边沿与持续状态一起更新。</summary>
        public void SetSimulatedKey(int scancode, bool down)
        {
            if (scancode >= 0 && scancode < KeyCount) Sloth.Core.InputState.FeedKey(scancode, down);
        }

        public void ClearSimulatedKeys()
        {
            for (int i = 0; i < KeyCount; i++) Sloth.Core.InputState.FeedKey(i, false);
        }
    }
}
