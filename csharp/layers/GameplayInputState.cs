using JoyGame.Net;

namespace JoyGame.Layers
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

        public int Mask => KeyboardMask | StickMask | TouchAttackMask;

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
            StickMask &= ~Protocol.InputDirMask;
            if (magnitude <= 0.25f) return;

            if (dy < -0.35f) StickMask |= Protocol.InputUp;
            if (dy > 0.35f) StickMask |= Protocol.InputDown;
            if (dx < -0.35f) StickMask |= Protocol.InputLeft;
            if (dx > 0.35f) StickMask |= Protocol.InputRight;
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

        /// <summary>暂停/销毁时清移动与攻击位；瞄准角保持锁存。</summary>
        public void ClearAll()
        {
            KeyboardMask = 0;
            StickMask = 0;
            TouchAttackMask = 0;
        }
    }
}
