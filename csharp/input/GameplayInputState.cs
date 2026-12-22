using ProjectProxy2D.Net;

namespace ProjectProxy2D.Input
{
    /// <summary>
    /// PlayScene 本地玩家的输入状态。键盘、屏幕摇杆、攻击键分别记录，
    /// 对外暴露 Mask 供后续玩法/网络系统消费，避免任一方清位时误伤另一方。
    /// 语义对齐模板 game_runtime.current_input_mask。
    /// </summary>
    internal sealed class GameplayInputState
    {
        public int KeyboardMask;
        public int StickMask;
        public int TouchAttackMask;
        public int GamepadMask;

        public int Mask => KeyboardMask | StickMask | TouchAttackMask | GamepadMask;

        public void SetKeyboard(int mask)
        {
            KeyboardMask = mask;
        }

        /// <summary>
        /// 模板 updateStick：每次先清四个方向位，再按当前向量重建；
        /// 斜向可同时置两个位，回中清零。
        /// </summary>
        public void SetStick(float dx, float dy, float magnitude)
        {
            StickMask = (StickMask & ~Protocol.InputDirMask) | DirectionMask(dx, dy, magnitude);
        }

        /// <summary>物理手柄单独占一组位，清手柄时不会误伤屏幕摇杆/触摸攻击。</summary>
        public void SetGamepadStick(float dx, float dy, float magnitude)
        {
            GamepadMask = (GamepadMask & ~Protocol.InputDirMask) | DirectionMask(dx, dy, magnitude);
        }

        private static int DirectionMask(float dx, float dy, float magnitude)
        {
            if (magnitude <= 0.25f) return 0;
            int mask = 0;
            if (dy < -0.35f) mask |= Protocol.InputUp;
            if (dy > 0.35f) mask |= Protocol.InputDown;
            if (dx < -0.35f) mask |= Protocol.InputLeft;
            if (dx > 0.35f) mask |= Protocol.InputRight;
            return mask;
        }

        public void ClearStickDirections()
        {
            StickMask &= ~Protocol.InputDirMask;
        }

        public void SetTouchAttack(bool down)
        {
            if (down) TouchAttackMask |= Protocol.InputAttack;
            else TouchAttackMask &= ~Protocol.InputAttack;
        }

        public void SetGamepadAttack(bool down)
        {
            if (down) GamepadMask |= Protocol.InputAttack;
            else GamepadMask &= ~Protocol.InputAttack;
        }

        public void SetTouchSkill(bool down)
        {
            if (down) TouchAttackMask |= Protocol.InputSkill;
            else TouchAttackMask &= ~Protocol.InputSkill;
        }

        public void SetGamepadSkill(bool down)
        {
            if (down) GamepadMask |= Protocol.InputSkill;
            else GamepadMask &= ~Protocol.InputSkill;
        }

        /// <summary>暂停/销毁时清移动与攻击位；瞄准角保持锁存。</summary>
        public void ClearAll()
        {
            KeyboardMask = 0;
            StickMask = 0;
            TouchAttackMask = 0;
            GamepadMask = 0;
        }
    }
}
