using System;

namespace ProjectProxy2D.Input
{
    /// <summary>SDL_GamepadButton 固定编码（与 SDL3 枚举一致）。</summary>
    internal static class GamepadButtons
    {
        public const int South = 0;
        public const int East = 1;
        public const int West = 2;
        public const int North = 3;
        public const int Back = 4;
        public const int Guide = 5;
        public const int Start = 6;
        public const int LeftStick = 7;
        public const int RightStick = 8;
        public const int LeftShoulder = 9;
        public const int RightShoulder = 10;
        public const int DpadUp = 11;
        public const int DpadDown = 12;
        public const int DpadLeft = 13;
        public const int DpadRight = 14;

        public static string Name(int button)
        {
            switch (button)
            {
                case South: return "手柄 A";
                case East: return "手柄 B";
                case West: return "手柄 X";
                case North: return "手柄 Y";
                case Back: return "手柄 Back";
                case Guide: return "手柄 Guide";
                case Start: return "手柄 Start";
                case LeftStick: return "左摇杆按下";
                case RightStick: return "右摇杆按下";
                case LeftShoulder: return "LB";
                case RightShoulder: return "RB";
                case DpadUp: return "十字键上";
                case DpadDown: return "十字键下";
                case DpadLeft: return "十字键左";
                case DpadRight: return "十字键右";
                default: return "手柄按钮" + button;
            }
        }
    }

    /// <summary>SDL_GamepadAxis 固定编码（与 SDL3 枚举一致）。</summary>
    internal static class GamepadAxes
    {
        public const int LeftX = 0;
        public const int LeftY = 1;
        public const int RightX = 2;
        public const int RightY = 3;
        public const int LeftTrigger = 4;
        public const int RightTrigger = 5;

        public static string Name(int axis, int dir)
        {
            string arrow = dir < 0 ? "←" : (dir > 0 ? "→" : string.Empty);
            switch (axis)
            {
                case LeftX: return "左摇杆" + (dir == 0 ? "X" : arrow);
                case LeftY: return "左摇杆" + (dir == 0 ? "Y" : (dir < 0 ? "↑" : "↓"));
                case RightX: return "右摇杆" + (dir == 0 ? "X" : arrow);
                case RightY: return "右摇杆" + (dir == 0 ? "Y" : (dir < 0 ? "↑" : "↓"));
                case LeftTrigger: return "LT";
                case RightTrigger: return "RT";
                default: return "手柄轴" + axis + arrow;
            }
        }
    }

    /// <summary>
    /// 一帧的手柄快照。保留原有命名字段供旧调用点/冒烟假快照使用，
    /// 同时用 Buttons/Axes 覆盖全部 SDL 按钮与轴，供设置页捕获任意输入。
    /// </summary>
    internal struct GamepadSnapshot
    {
        public bool Connected;
        public float LeftX;
        public float LeftY;
        public float RightTrigger;
        public bool South;
        public bool West;
        public bool DpadUp;
        public bool DpadDown;
        public bool DpadLeft;
        public bool DpadRight;
        public bool[] Buttons;
        public float[] Axes;

        public bool Button(int code)
        {
            if (Buttons != null && code >= 0 && code < Buttons.Length && Buttons[code]) return true;
            switch (code)
            {
                case GamepadButtons.South: return South;
                case GamepadButtons.West: return West;
                case GamepadButtons.DpadUp: return DpadUp;
                case GamepadButtons.DpadDown: return DpadDown;
                case GamepadButtons.DpadLeft: return DpadLeft;
                case GamepadButtons.DpadRight: return DpadRight;
                default: return false;
            }
        }

        public float Axis(int code)
        {
            if (Axes != null && code >= 0 && code < Axes.Length) return Axes[code];
            switch (code)
            {
                case GamepadAxes.LeftX: return LeftX;
                case GamepadAxes.LeftY: return LeftY;
                case GamepadAxes.RightTrigger: return RightTrigger;
                default: return 0f;
            }
        }
    }

    /// <summary>输入源抽象：真实手柄走 Sloth API，冒烟检查可注入假快照。</summary>
    internal interface IGamepadSource
    {
        GamepadSnapshot Read(int index);
    }

    /// <summary>真实手柄走 joy 的 Sloth.Core.Gamepad 接口，不绕过绑定。</summary>
    internal sealed class NativeGamepadSource : IGamepadSource
    {
        public const int AxisLeftX = GamepadAxes.LeftX;
        public const int AxisLeftY = GamepadAxes.LeftY;
        public const int AxisRightTrigger = GamepadAxes.RightTrigger;

        public const int ButtonSouth = GamepadButtons.South;
        public const int ButtonWest = GamepadButtons.West;
        public const int ButtonDpadUp = GamepadButtons.DpadUp;
        public const int ButtonDpadDown = GamepadButtons.DpadDown;
        public const int ButtonDpadLeft = GamepadButtons.DpadLeft;
        public const int ButtonDpadRight = GamepadButtons.DpadRight;

        public GamepadSnapshot Read(int index)
        {
            Sloth.Core.Gamepad.Poll();
            if (index < 0 || index >= Sloth.Core.Gamepad.Count()) return default;
            if (!Sloth.Core.Gamepad.IsConnected(index)) return default;

            var buttons = new bool[15];
            for (int i = 0; i < buttons.Length; i++)
                buttons[i] = Sloth.Core.Gamepad.GetButton(index, i);

            var axes = new float[6];
            for (int i = 0; i < axes.Length; i++)
                axes[i] = Sloth.Core.Gamepad.GetAxis(index, i);

            return new GamepadSnapshot
            {
                Connected = true,
                Buttons = buttons,
                Axes = axes,
                LeftX = axes[GamepadAxes.LeftX],
                LeftY = axes[GamepadAxes.LeftY],
                RightTrigger = axes[GamepadAxes.RightTrigger],
                South = buttons[GamepadButtons.South],
                West = buttons[GamepadButtons.West],
                DpadUp = buttons[GamepadButtons.DpadUp],
                DpadDown = buttons[GamepadButtons.DpadDown],
                DpadLeft = buttons[GamepadButtons.DpadLeft],
                DpadRight = buttons[GamepadButtons.DpadRight],
            };
        }
    }

    internal static class GamepadInput
    {
        public static IGamepadSource Source { get; set; } = new NativeGamepadSource();

        public static GamepadSnapshot Read(int index = 0)
        {
            return Source != null ? Source.Read(index) : default;
        }
    }

    /// <summary>
    /// 默认手柄映射的纯逻辑，保留给冒烟检查验证“默认绑定等价旧行为”。
    /// 运行时玩法位已由 BindingInput 按用户绑定表解析。
    /// </summary>
    internal static class GamepadInputMapper
    {
        private const float Deadzone = 0.25f;
        private const float TriggerAttackThreshold = 0.5f;

        public static void ResolveVector(GamepadSnapshot gp, out float dx, out float dy, out float len)
        {
            dx = gp.LeftX;
            dy = gp.LeftY;

            bool dpad = gp.Button(GamepadButtons.DpadUp) || gp.Button(GamepadButtons.DpadDown) ||
                        gp.Button(GamepadButtons.DpadLeft) || gp.Button(GamepadButtons.DpadRight);
            if (dpad)
            {
                dx = (gp.Button(GamepadButtons.DpadRight) ? 1f : 0f) -
                     (gp.Button(GamepadButtons.DpadLeft) ? 1f : 0f);
                dy = (gp.Button(GamepadButtons.DpadDown) ? 1f : 0f) -
                     (gp.Button(GamepadButtons.DpadUp) ? 1f : 0f);
            }

            len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (!dpad && len > 1f)
            {
                dx /= len;
                dy /= len;
                len = 1f;
            }
            if (len < Deadzone)
            {
                dx = 0f;
                dy = 0f;
                len = 0f;
            }
        }

        public static void Apply(GameplayInputState state, GamepadSnapshot gp)
        {
            if (state == null) return;
            ResolveVector(gp, out float dx, out float dy, out float len);
            state.SetGamepadStick(dx, dy, len);
            state.SetGamepadAttack(gp.Connected &&
                (gp.Button(GamepadButtons.South) || gp.Axis(GamepadAxes.RightTrigger) >= TriggerAttackThreshold));
            state.SetGamepadSkill(gp.Connected && gp.Button(GamepadButtons.West));
        }
    }
}
