using System.Collections.Generic;
using ProjectProxy2D.Input;
using ProjectProxy2D.Scenes;
using Image = Sloth.R2d.Image;
using R2d = Sloth.R2d.R2dRenderer;

namespace ProjectProxy2D.Render
{
    /// <summary>
    /// 把 InputBinding 映射到 Kenney input-prompts 的按键图标（assets 相对路径），
    /// 并在绑定页按行绘制：有图标画图标，无图标回落文字，保证任意重绑结果都可读。
    /// 图标统一染成黑色适配纸白背景；键盘用 Keyboard &amp; Mouse，手柄用 Xbox Series。
    /// 手柄摇杆方向轴按方向显示图标，不再回落「左摇杆↑」这类文字。
    /// </summary>
    internal static class UiIcons
    {
        private const string KbDir = "sprites/ui/prompts/keyboard/";
        private const string GpDir = "sprites/ui/prompts/xbox/";

        /// <summary>返回绑定对应的图标路径；无匹配图标时返回 null。</summary>
        public static string PathFor(InputBinding b)
        {
            if (b.Kind == InputBinding.KindKey) return KeyboardPath(b.Code);
            if (b.Kind == InputBinding.KindGamepadButton) return GamepadButtonPath(b.Code);
            if (b.Kind == InputBinding.KindGamepadAxis) return GamepadAxisPath(b.Code, b.Dir);
            return null;
        }

        private static string KeyboardPath(int scancode)
        {
            switch (scancode)
            {
                case Scancodes.Return: return KbDir + "keyboard_return_outline.png";
                case Scancodes.Escape: return KbDir + "keyboard_escape_outline.png";
                case Scancodes.Backspace: return KbDir + "keyboard_backspace_outline.png";
                case Scancodes.Tab: return KbDir + "keyboard_tab_outline.png";
                case Scancodes.Space: return KbDir + "keyboard_space_outline.png";
                case Scancodes.Minus: return KbDir + "keyboard_minus_outline.png";
                case Scancodes.EqualsKey: return KbDir + "keyboard_equals_outline.png";
                case Scancodes.Comma: return KbDir + "keyboard_comma_outline.png";
                case Scancodes.Period: return KbDir + "keyboard_period_outline.png";
                case Scancodes.Slash: return KbDir + "keyboard_slash_forward_outline.png";
                case Scancodes.CapsLock: return KbDir + "keyboard_capslock_outline.png";
                case Scancodes.LeftCtrl:
                case Scancodes.RightCtrl: return KbDir + "keyboard_ctrl_outline.png";
                case Scancodes.LeftShift:
                case Scancodes.RightShift: return KbDir + "keyboard_shift_outline.png";
                case Scancodes.LeftAlt:
                case Scancodes.RightAlt: return KbDir + "keyboard_alt_outline.png";
                case Scancodes.AcBack: return KbDir + "keyboard_escape_outline.png";
                case Scancodes.Right: return KbDir + "keyboard_arrow_right_outline.png";
                case Scancodes.Left: return KbDir + "keyboard_arrow_left_outline.png";
                case Scancodes.Down: return KbDir + "keyboard_arrow_down_outline.png";
                case Scancodes.Up: return KbDir + "keyboard_arrow_up_outline.png";
                case Scancodes.F1: return KbDir + "keyboard_f1_outline.png";
            }
            if (scancode >= Scancodes.A && scancode <= Scancodes.Z)
                return KbDir + "keyboard_" + (char)('a' + (scancode - Scancodes.A)) + "_outline.png";
            if (scancode >= Scancodes.Num1 && scancode <= Scancodes.Num9)
                return KbDir + "keyboard_" + (scancode - Scancodes.Num1 + 1) + "_outline.png";
            if (scancode == Scancodes.Num0) return KbDir + "keyboard_0_outline.png";
            return null;
        }

        private static string GamepadButtonPath(int button)
        {
            switch (button)
            {
                case GamepadButtons.South: return GpDir + "xbox_button_a_outline.png";
                case GamepadButtons.East: return GpDir + "xbox_button_b_outline.png";
                case GamepadButtons.West: return GpDir + "xbox_button_x_outline.png";
                case GamepadButtons.North: return GpDir + "xbox_button_y_outline.png";
                case GamepadButtons.Back: return GpDir + "xbox_button_view_outline.png";
                case GamepadButtons.Guide: return GpDir + "xbox_guide_outline.png";
                case GamepadButtons.Start: return GpDir + "xbox_button_menu_outline.png";
                case GamepadButtons.LeftStick: return GpDir + "xbox_ls_outline.png";
                case GamepadButtons.RightStick: return GpDir + "xbox_rs_outline.png";
                case GamepadButtons.LeftShoulder: return GpDir + "xbox_lb_outline.png";
                case GamepadButtons.RightShoulder: return GpDir + "xbox_rb_outline.png";
                case GamepadButtons.DpadUp: return GpDir + "xbox_dpad_up_outline.png";
                case GamepadButtons.DpadDown: return GpDir + "xbox_dpad_down_outline.png";
                case GamepadButtons.DpadLeft: return GpDir + "xbox_dpad_left_outline.png";
                case GamepadButtons.DpadRight: return GpDir + "xbox_dpad_right_outline.png";
                default: return null;
            }
        }

        private static string GamepadAxisPath(int axis, int dir)
        {
            // 摇杆方向图无 _outline 版，导入时已统一染成黑色，直接按方向取图，
            // 不再回落「左摇杆↑」这类文字，绑定页只显示图标。
            switch (axis)
            {
                case GamepadAxes.LeftX:
                    return dir < 0 ? GpDir + "xbox_stick_l_left.png" : GpDir + "xbox_stick_l_right.png";
                case GamepadAxes.LeftY:
                    return dir < 0 ? GpDir + "xbox_stick_l_up.png" : GpDir + "xbox_stick_l_down.png";
                case GamepadAxes.RightX:
                    return dir < 0 ? GpDir + "xbox_stick_r_left.png" : GpDir + "xbox_stick_r_right.png";
                case GamepadAxes.RightY:
                    return dir < 0 ? GpDir + "xbox_stick_r_up.png" : GpDir + "xbox_stick_r_down.png";
                case GamepadAxes.LeftTrigger: return GpDir + "xbox_lt_outline.png";
                case GamepadAxes.RightTrigger: return GpDir + "xbox_rt_outline.png";
                default: return null;
            }
        }

        /// <summary>
        /// 在 (x, y, w, h) 单元格内水平居中绘制某动作的全部绑定图标；
        /// 单个绑定无图标时回落为 DisplayName 文字。返回是否至少画了一项。
        /// </summary>
        public static bool DrawRow(GameApp app, IList<InputBinding> list,
                                   float x, float y, float w, float h)
        {
            if (list == null || list.Count == 0) return false;
            float s = UiLayout.Scale(app);
            float icon = 20.0f * s;
            float gap = 4.0f * s;

            // 先量总宽，整体在单元格内居中。
            float total = 0f;
            var items = new List<KeyValuePair<Image, string>>(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                Image img = null;
                string text = null;
                string path = PathFor(list[i]);
                if (path != null) img = app.Content.Icon(path);
                if (img == null) text = list[i].DisplayName;
                items.Add(new KeyValuePair<Image, string>(img, text));
                total += img != null ? icon : R2d.TextMeasureW(app.R2d, app.Content.FontBig, text);
                if (i + 1 < list.Count) total += gap;
            }

            float left = x + (w - total) * 0.5f;
            float cy = y + h * 0.5f;
            for (int i = 0; i < items.Count; i++)
            {
                Image img = items[i].Key;
                if (img != null)
                {
                    Painter.DrawImage(app, img, left, cy - icon * 0.5f, icon, icon);
                    left += icon;
                }
                else
                {
                    string text = items[i].Value;
                    float tw = R2d.TextMeasureW(app.R2d, app.Content.FontBig, text);
                    float th = UiText.TextHeight(app, app.Content.FontBig, text);
                    UiText.Draw(app, app.Content.FontBig, text, left, cy - th * 0.5f,
                                UiPalette.DeepInkR, UiPalette.DeepInkG, UiPalette.DeepInkB);
                    left += tw;
                }
                if (i + 1 < items.Count) left += gap;
            }
            return true;
        }
    }
}
