using System;
using ProjectProxy2D.Audio;
using ProjectProxy2D.Input;
using ProjectProxy2D.Render;
using Button = Sloth.R2d.Button;
using Font = Sloth.R2d.Font;
using Scene = Sloth.Scene.Scene;

namespace ProjectProxy2D.Scenes
{
    /// <summary>
    /// 按键绑定页：键盘与手柄分两套独立配置，顶部标签切换。
    /// 两列卡片，左侧动作名、右侧按键框；显示当前设备下该动作的全部绑定，
    /// 点击后按当前设备的键/按钮/摇杆即完成重绑，只改当前设备分区。
    /// </summary>
    internal sealed class BindingsScene : Scene
    {
        public const int BindingsEvent = 0x5;
        public const int BindingsBack = 1;
        public const int BindingsOpen = 2;

        // 只展示已接入运行时的动作；Confirm/Back 保留在默认表里，后续接入菜单时直接放开。
        private const int ActionCount = (int)InputAction.Pause + 1;
        private const float CaptureTimeout = 3f;

        private readonly string[] _values = new string[ActionCount];
        private Button _resetButton;
        private Button _backButton;

        private InputDevice _device = InputDevice.Keyboard;
        private int _capturing = -1;
        private int _hoverRow = -1;
        private float _captureTime;
        private string _status = string.Empty;
        private bool _prevMouseLeft;
        private int _layoutWidth;

        public BindingsScene(GameApp app) : base(app, "Bindings") { }

        private float Scale => App.Height / 320.0f;

        /// <summary>右侧可点击的按键框；冒烟测试与场景共用同一套坐标。</summary>
        internal static void ActionCell(GameApp app, int row, out float x, out float y, out float w, out float h)
        {
            float s = app.Height / 320.0f;
            x = app.UiOffsetX + 176.0f * s;
            y = (68.0f + row * 24.0f) * s;
            w = 256.0f * s;
            h = 22.0f * s;
        }

        private static void LabelCell(GameApp app, int row, out float x, out float y, out float w, out float h)
        {
            float s = app.Height / 320.0f;
            x = app.UiOffsetX + 40.0f * s;
            y = (68.0f + row * 24.0f) * s;
            w = 120.0f * s;
            h = 22.0f * s;
        }

        /// <summary>顶部设备切换标签；gamepad=false 为键盘，true 为手柄。</summary>
        internal static void TabCell(GameApp app, bool gamepad, out float x, out float y, out float w, out float h)
        {
            float s = app.Height / 320.0f;
            w = 96.0f * s;
            h = 22.0f * s;
            float centerX = app.UiOffsetX + (240.0f + (gamepad ? 52.0f : -52.0f)) * s;
            x = centerX - w * 0.5f;
            y = 36.0f * s;
        }

        private static void BottomCell(GameApp app, bool right, out float x, out float y, out float w, out float h)
        {
            float s = app.Height / 320.0f;
            float centerX = app.UiOffsetX + (right ? 330.0f : 150.0f) * s;
            x = centerX - 60.0f * s;
            y = 278.0f * s;
            w = 120.0f * s;
            h = 30.0f * s;
        }

        public override void Load()
        {
            _layoutWidth = App.Width;
            CreateControls();
            SyncValues(true);
            _status = DeviceHint();
            Sloth.Host.log("[bindings scene] start");
        }

        public override void Relayout()
        {
            if (_layoutWidth == App.Width) return;
            _layoutWidth = App.Width;
            DestroyControls();
            CreateControls();
            SyncValues(true);
        }

        private void CreateControls()
        {
            BottomCell(App, false, out float rx, out float ry, out float rw, out float rh);
            _resetButton = CreateButton(rx, ry, rw, rh, "恢复默认");
            BottomCell(App, true, out float bx, out float by, out float bw, out float bh);
            _backButton = CreateButton(bx, by, bw, bh, "返回");
        }

        private Button CreateButton(float x, float y, float w, float h, string text)
        {
            Button btn = Button.Create(App.R2d,
                x / App.Width, y / App.Height, w / App.Width, h / App.Height);
            Sloth.R2d.Button.SetNormalColor(btn, 255, 255, 255, 255);
            Sloth.R2d.Button.SetHoverColor(btn, UiPalette.ButtonHoverR, UiPalette.ButtonHoverG,
                                            UiPalette.ButtonHoverB, 255);
            Sloth.R2d.Button.SetPressedColor(btn, UiPalette.ButtonPressedR, UiPalette.ButtonPressedG,
                                              UiPalette.ButtonPressedB, 255);
            Sloth.R2d.Button.SetTextOffset(btn, 0, 2.0f * Scale);
            Sloth.R2d.Button.SetTextx(btn, App.Content.FontBig, text, 0, 0, 0, 255);
            return btn;
        }

        public override void Update(float dt)
        {
            InputFrame input = App.Input;
            float mx = input.WindowX;
            float my = input.WindowY;
            bool click = input.MouseLeftDown;
            bool released = !input.MouseLeft && _prevMouseLeft;

            if (_capturing >= 0)
            {
                UpdateCapture(dt, input);
            }
            else if (click)
            {
                HandleClick(mx, my, input.MouseX, input.MouseY);
            }

            if (released)
            {
                Sloth.R2d.Button.SetPressed(_resetButton, false);
                Sloth.R2d.Button.SetPressed(_backButton, false);
            }
            Sloth.R2d.Button.IsHovered(_resetButton, mx, my);
            Sloth.R2d.Button.IsHovered(_backButton, mx, my);
            _hoverRow = HitRow(input.MouseX, input.MouseY);

            SyncValues(false);
            _prevMouseLeft = input.MouseLeft;
        }

        private void HandleClick(float windowX, float windowY, float logicalX, float logicalY)
        {
            if (Sloth.R2d.Button.IsPressed(_resetButton, windowX, windowY))
            {
                App.Bindings.Store.ResetDefaults();
                App.Bindings.Store.Save();
                _status = "已恢复默认绑定";
                App.Audio.PlayUi(UiSoundKind.Click);
                return;
            }
            if (Sloth.R2d.Button.IsPressed(_backButton, windowX, windowY))
            {
                App.Audio.PlayUi(UiSoundKind.Click);
                App.Scenes.PostUserEvent(BindingsEvent, BindingsBack);
                return;
            }

            int tab = HitTabCore(logicalX, logicalY);
            if (tab >= 0)
            {
                InputDevice next = (InputDevice)tab;
                if (next != _device)
                {
                    _device = next;
                    _capturing = -1;
                    _status = DeviceHint();
                    SyncValues(true);
                    App.Audio.PlayUi(UiSoundKind.Click);
                }
                return;
            }

            int row = HitRow(logicalX, logicalY);
            if (row < 0) return;
            _capturing = row;
            _captureTime = 0f;
            _status = "正在绑定「" + ActionName((InputAction)row) + "」（" + DeviceLabel() + "）… Esc 取消";
            App.Audio.PlayUi(UiSoundKind.Click);
        }

        private int HitTabCore(float x, float y)
        {
            for (int i = 0; i < 2; i++)
            {
                TabCell(App, i == 1, out float tx, out float ty, out float tw, out float th);
                if (Sloth.Collision.Collision2d.CheckPointRectangle(x, y, tx, ty, tw, th)) return i;
            }
            return -1;
        }

        private int HitRow(float x, float y)
        {
            for (int i = 0; i < ActionCount; i++)
            {
                ActionCell(App, i, out float rx, out float ry, out float rw, out float rh);
                if (Sloth.Collision.Collision2d.CheckPointRectangle(x, y, rx, ry, rw, rh)) return i;
            }
            return -1;
        }

        private void UpdateCapture(float dt, InputFrame input)
        {
            if (input.GetKeyDown(Scancodes.Escape))
            {
                CancelCapture();
                return;
            }

            InputBinding binding;
            bool captured = _device == InputDevice.Keyboard
                ? TryCaptureKeyboard(input, out binding)
                : App.Bindings.TryCaptureGamepad(out binding);
            if (!captured)
            {
                _captureTime += dt;
                if (_captureTime >= CaptureTimeout) CancelCapture();
                return;
            }

            InputAction action = (InputAction)_capturing;
            InputAction conflict = App.Bindings.Store.FindConflict(binding, action, _device);
            App.Bindings.Store.Assign(action, _device, binding);
            App.Bindings.Store.Save();
            _capturing = -1;
            _status = conflict == InputAction.Count
                ? "已绑定 " + binding.DisplayName
                : "已从「" + ActionName(conflict) + "」移走并绑定 " + binding.DisplayName;
            App.Audio.PlayUi(UiSoundKind.Click);
        }

        private static bool TryCaptureKeyboard(InputFrame input, out InputBinding binding)
        {
            binding = default;
            for (int scancode = 0; scancode < 512; scancode++)
            {
                if (scancode == Scancodes.Escape) continue;
                if (!input.GetKeyDown(scancode)) continue;
                binding = InputBinding.Key(scancode);
                return true;
            }
            return false;
        }

        private void CancelCapture()
        {
            _capturing = -1;
            _status = "已取消";
        }

        private void SyncValues(bool force)
        {
            for (int i = 0; i < ActionCount; i++)
            {
                string text = _capturing == i
                    ? "…"
                    : App.Bindings.Store.Display((InputAction)i, _device);
                if (!force && _values[i] == text) continue;
                _values[i] = text;
            }
        }

        private string DeviceLabel() => _device == InputDevice.Keyboard ? "键盘" : "手柄";

        private string DeviceHint() => _device == InputDevice.Keyboard
            ? "键盘绑定：点右侧按键框后按键盘键"
            : "手柄绑定：点右侧按键框后按手柄按钮/拨摇杆或扳机";

        internal static string ActionName(InputAction action)
        {
            switch (action)
            {
                case InputAction.MoveUp: return "移动上";
                case InputAction.MoveDown: return "移动下";
                case InputAction.MoveLeft: return "移动左";
                case InputAction.MoveRight: return "移动右";
                case InputAction.Attack: return "攻击";
                case InputAction.Skill: return "技能";
                case InputAction.Pause: return "暂停";
                case InputAction.Confirm: return "确认";
                case InputAction.Back: return "返回";
                default: return action.ToString();
            }
        }

        public override void Render()
        {
            float w = App.Width;
            float h = App.Height;
            float s = Scale;
            Painter.Fill(App, 0f, 0f, w, h, UiPalette.PaperR, UiPalette.PaperG, UiPalette.PaperB);

            DrawCentered(App.Content.FontTitle, "按键绑定", App.UiOffsetX + w * 0.5f, 10.0f * s);
            DrawCentered(App.Content.FontBig, _status, App.UiOffsetX + w * 0.5f, 26.0f * s,
                         _capturing >= 0 ? UiPalette.AccentR : UiPalette.TextR,
                         _capturing >= 0 ? UiPalette.AccentG : UiPalette.TextG,
                         _capturing >= 0 ? UiPalette.AccentB : UiPalette.TextB);

            // 设备切换标签
            for (int i = 0; i < 2; i++)
            {
                bool isGamepad = i == 1;
                bool active = (int)_device == i;
                TabCell(App, isGamepad, out float tx, out float ty, out float tw, out float th);
                Painter.Fill(App, tx, ty, tw, th,
                             active ? UiPalette.InkR : UiPalette.CardR,
                             active ? UiPalette.InkG : UiPalette.CardG,
                             active ? UiPalette.InkB : UiPalette.CardB);
                Painter.Stroke(App, tx, ty, tw, th,
                               UiPalette.PanelLineR, UiPalette.PanelLineG, UiPalette.PanelLineB);
                string tabText = isGamepad ? "手柄" : "键盘";
                float textW = Sloth.R2d.R2dRenderer.TextMeasureW(App.R2d, App.Content.FontBig, tabText);
                float textH = TextHeight(App.Content.FontBig, tabText);
                DrawText(App.Content.FontBig, tabText, tx + (tw - textW) * 0.5f,
                         ty + (th - textH) * 0.5f,
                         active ? 255 : UiPalette.TextR,
                         active ? 255 : UiPalette.TextG,
                         active ? 255 : UiPalette.TextB);
            }

            // 卡片面板
            float panelX = App.UiOffsetX + 24.0f * s;
            float panelY = 62.0f * s;
            float panelW = 432.0f * s;
            float panelH = 180.0f * s;
            Painter.Fill(App, panelX, panelY, panelW, panelH,
                         UiPalette.PanelFillR, UiPalette.PanelFillG, UiPalette.PanelFillB);
            Painter.Stroke(App, panelX, panelY, panelW, panelH,
                           UiPalette.PanelLineR, UiPalette.PanelLineG, UiPalette.PanelLineB);

            for (int i = 0; i < ActionCount; i++)
            {
                LabelCell(App, i, out float lx, out float ly, out float lw, out float lh);
                string actionText = ActionName((InputAction)i);
                DrawText(App.Content.FontBig, actionText, lx,
                         ly + (lh - TextHeight(App.Content.FontBig, actionText)) * 0.5f,
                         UiPalette.TextR, UiPalette.TextG, UiPalette.TextB);

                ActionCell(App, i, out float vx, out float vy, out float vw, out float vh);
                bool active = _capturing == i;
                bool hover = _hoverRow == i && !active;
                Painter.Fill(App, vx, vy, vw, vh,
                             active ? UiPalette.CardDimR : (hover ? UiPalette.ButtonHoverR : 255),
                             active ? UiPalette.CardDimG : (hover ? UiPalette.ButtonHoverG : 255),
                             active ? UiPalette.CardDimB : (hover ? UiPalette.ButtonHoverB : 255));
                Painter.Stroke(App, vx, vy, vw, vh,
                               active ? UiPalette.AccentR : UiPalette.RowLineR,
                               active ? UiPalette.AccentG : UiPalette.RowLineG,
                               active ? UiPalette.AccentB : UiPalette.RowLineB);

                string value = _values[i] ?? string.Empty;
                float textW = Sloth.R2d.R2dRenderer.TextMeasureW(App.R2d, App.Content.FontBig, value);
                float textH = TextHeight(App.Content.FontBig, value);
                DrawText(App.Content.FontBig, value, vx + (vw - textW) * 0.5f,
                         vy + (vh - textH) * 0.5f,
                         UiPalette.DeepInkR, UiPalette.DeepInkG, UiPalette.DeepInkB);
            }

            Sloth.R2d.Button.Draw(_resetButton);
            Sloth.R2d.Button.Draw(_backButton);
        }

        private float TextHeight(Font font, string text)
        {
            if (font == null) return 0f;
            return Sloth.R2d.R2dRenderer.TextMeasureH(App.R2d, font, text);
        }

        private void DrawCentered(Font font, string text, float cx, float cy, int r = -1, int g = -1, int b = -1)
        {
            if (font == null || string.IsNullOrEmpty(text)) return;
            float tw = Sloth.R2d.R2dRenderer.TextMeasureW(App.R2d, font, text);
            float th = Sloth.R2d.R2dRenderer.TextMeasureH(App.R2d, font, text);
            DrawText(font, text, cx - tw * 0.5f, cy - th * 0.5f,
                     r < 0 ? UiPalette.TextR : r,
                     g < 0 ? UiPalette.TextG : g,
                     b < 0 ? UiPalette.TextB : b);
        }

        private void DrawText(Font font, string text, float x, float y, int r, int g, int b)
        {
            if (font == null) return;
            Sloth.R2d.Text.Printx(App.R2d, font, text,
                                  (uint)r, (uint)g, (uint)b, 255u, x, y);
        }

        public override void Destroy()
        {
            DestroyControls();
        }

        private void DestroyControls()
        {
            Free(_resetButton);
            Free(_backButton);
            _resetButton = null;
            _backButton = null;
        }

        private static void Free(Button btn)
        {
            if (btn == null) return;
            GC.SuppressFinalize(btn);
            Button.Destroy(btn);
        }
    }
}
