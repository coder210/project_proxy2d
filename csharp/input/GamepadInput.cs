using System;

namespace ProjectProxy2D.Input
{
    /// <summary>一帧的手柄快照。轴值与 SDL_GamepadAxis 编码一致，已归一化到 [-1,1]。</summary>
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
    }

    /// <summary>输入源抽象：真实手柄走 Sloth API，冒烟检查可注入假快照。</summary>
    internal interface IGamepadSource
    {
        GamepadSnapshot Read(int index);
    }

    /// <summary>SDL_GamepadAxis / SDL_GamepadButton 在 SDL3 里的固定编码。</summary>
    internal sealed class NativeGamepadSource : IGamepadSource
    {
        public const int AxisLeftX = 0;
        public const int AxisLeftY = 1;
        public const int AxisRightTrigger = 5;

        public const int ButtonSouth = 0;
        /// <summary>X/方块键：副技能。</summary>
        public const int ButtonWest = 2;
        public const int ButtonDpadUp = 11;
        public const int ButtonDpadDown = 12;
        public const int ButtonDpadLeft = 13;
        public const int ButtonDpadRight = 14;

        public GamepadSnapshot Read(int index)
        {
            Sloth.Core.Gamepad.Poll();
            if (index < 0 || index >= Sloth.Core.Gamepad.Count()) return default;
            if (!Sloth.Core.Gamepad.IsConnected(index)) return default;

            return new GamepadSnapshot
            {
                Connected = true,
                LeftX = Sloth.Core.Gamepad.GetAxis(index, AxisLeftX),
                LeftY = Sloth.Core.Gamepad.GetAxis(index, AxisLeftY),
                RightTrigger = Sloth.Core.Gamepad.GetAxis(index, AxisRightTrigger),
                South = Sloth.Core.Gamepad.GetButton(index, ButtonSouth),
                West = Sloth.Core.Gamepad.GetButton(index, ButtonWest),
                DpadUp = Sloth.Core.Gamepad.GetButton(index, ButtonDpadUp),
                DpadDown = Sloth.Core.Gamepad.GetButton(index, ButtonDpadDown),
                DpadLeft = Sloth.Core.Gamepad.GetButton(index, ButtonDpadLeft),
                DpadRight = Sloth.Core.Gamepad.GetButton(index, ButtonDpadRight),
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
    /// 手柄快照 → 玩法输入的纯映射。放在独立静态类里，冒烟检查无需建场景即可断言。
    /// 左摇杆或十字键走方向位；A 键或 RT 走攻击位。
    /// </summary>
    internal static class GamepadInputMapper
    {
        private const float Deadzone = 0.25f;
        private const float TriggerAttackThreshold = 0.5f;

        public static void ResolveVector(GamepadSnapshot gp, out float dx, out float dy, out float len)
        {
            dx = gp.LeftX;
            dy = gp.LeftY;

            bool dpad = gp.DpadUp || gp.DpadDown || gp.DpadLeft || gp.DpadRight;
            if (dpad)
            {
                dx = (gp.DpadRight ? 1f : 0f) - (gp.DpadLeft ? 1f : 0f);
                dy = (gp.DpadDown ? 1f : 0f) - (gp.DpadUp ? 1f : 0f);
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
                (gp.South || gp.RightTrigger >= TriggerAttackThreshold));
            state.SetGamepadSkill(gp.Connected && gp.West);
        }
    }
}
