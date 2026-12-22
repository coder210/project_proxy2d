using System;
using System.Collections.Generic;
using ProjectProxy2D.Net;

namespace ProjectProxy2D.Input
{
    /// <summary>
    /// 统一的“设备 → 动作”解析器：键盘走 InputFrame，手柄走每帧快照。
    /// Sloth 的 Gamepad 只有电平接口，按下边沿在这里用上一帧快照自己算。
    /// </summary>
    internal sealed class BindingInput
    {
        private readonly BindingStore _store;
        private GamepadSnapshot _current;
        private GamepadSnapshot _prev;
        private bool _hasPrev;

        public BindingInput(BindingStore store)
        {
            _store = store ?? new BindingStore();
        }

        public BindingStore Store => _store;

        public GamepadSnapshot CurrentGamepad => _current;

        /// <summary>每帧只调一次；首帧不产生手柄边沿，避免上电瞬间误触。</summary>
        public void Advance(GamepadSnapshot gp)
        {
            _prev = _hasPrev ? _current : gp;
            _current = gp;
            _hasPrev = true;
        }

        public bool IsDown(InputAction action, InputFrame input)
        {
            IList<InputBinding> list = _store.Get(action);
            for (int i = 0; i < list.Count; i++)
            {
                if (IsBindingDown(list[i], input, _current)) return true;
            }
            return false;
        }

        public bool WasPressed(InputAction action, InputFrame input)
        {
            IList<InputBinding> list = _store.Get(action);
            for (int i = 0; i < list.Count; i++)
            {
                InputBinding b = list[i];
                if (b.Kind == InputBinding.KindKey)
                {
                    if (input != null && input.GetKeyDown(b.Code)) return true;
                }
                else if (IsBindingDown(b, null, _current) && !IsBindingDown(b, null, _prev))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>把当前绑定解析成玩法位，写回 PlayScene 自己的输入状态。</summary>
        public void Apply(GameplayInputState state, InputFrame input)
        {
            if (state == null) return;
            int mask = 0;
            if (IsDown(InputAction.MoveUp, input)) mask |= Protocol.InputUp;
            if (IsDown(InputAction.MoveDown, input)) mask |= Protocol.InputDown;
            if (IsDown(InputAction.MoveLeft, input)) mask |= Protocol.InputLeft;
            if (IsDown(InputAction.MoveRight, input)) mask |= Protocol.InputRight;
            if (IsDown(InputAction.Attack, input)) mask |= Protocol.InputAttack;
            if (IsDown(InputAction.Skill, input)) mask |= Protocol.InputSkill;
            state.SetKeyboard(mask);
        }

        /// <summary>设置页捕获：取本帧新按下的手柄按钮或越过阈值的轴。</summary>
        public bool TryCaptureGamepad(out InputBinding binding)
        {
            binding = default;
            if (!_hasPrev || !_current.Connected) return false;

            for (int button = 0; button < 15; button++)
            {
                if (_current.Button(button) && !_prev.Button(button))
                {
                    binding = InputBinding.Button(button);
                    return true;
                }
            }

            const float CaptureThreshold = 0.5f;
            for (int axis = 0; axis < 6; axis++)
            {
                float value = _current.Axis(axis);
                float prev = _prev.Axis(axis);
                if (value >= CaptureThreshold && prev < CaptureThreshold)
                {
                    binding = InputBinding.Axis(axis, 1, CaptureThreshold);
                    return true;
                }
                if (value <= -CaptureThreshold && prev > -CaptureThreshold)
                {
                    binding = InputBinding.Axis(axis, -1, CaptureThreshold);
                    return true;
                }
            }
            return false;
        }

        private static bool IsBindingDown(InputBinding b, InputFrame input, GamepadSnapshot gp)
        {
            if (b.Kind == InputBinding.KindKey)
                return input != null && input.GetKey(b.Code);
            if (b.Kind == InputBinding.KindGamepadButton)
                return gp.Button(b.Code);
            if (b.Kind == InputBinding.KindGamepadAxis)
                return AxisDown(b, gp);
            return false;
        }

        private static bool AxisDown(InputBinding b, GamepadSnapshot gp)
        {
            float value = gp.Axis(b.Code);
            if (b.Dir < 0) return value <= -b.Threshold;
            if (b.Dir > 0) return value >= b.Threshold;
            return Math.Abs(value) >= b.Threshold;
        }
    }
}
