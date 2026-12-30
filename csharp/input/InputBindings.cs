using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ProjectProxy2D.Config;

namespace ProjectProxy2D.Input
{
    /// <summary>玩法动作：绑定层只认动作，业务代码不再认识具体按键/手柄键。</summary>
    internal enum InputAction
    {
        MoveUp = 0,
        MoveDown,
        MoveLeft,
        MoveRight,
        Attack,
        Skill,
        Pause,
        Confirm,
        Back,
        Count
    }

    /// <summary>输入设备分区：键盘与手柄各自一套绑定，互不覆盖。</summary>
    internal enum InputDevice
    {
        Keyboard = 0,
        Gamepad = 1
    }

    /// <summary>
    /// 一个输入绑定：键盘 scancode、手柄按钮或手柄轴方向。
    /// 轴方向用 Dir(-1/0/+1) 表示，阈值区分左摇杆(0.25)与扳机(0.5)。
    /// </summary>
    internal struct InputBinding : IEquatable<InputBinding>
    {
        public const int KindKey = 0;
        public const int KindGamepadButton = 1;
        public const int KindGamepadAxis = 2;

        public int Kind;
        public int Code;
        public int Dir;
        public float Threshold;

        public static InputBinding Key(int scancode)
        {
            return new InputBinding { Kind = KindKey, Code = scancode };
        }

        public static InputBinding Button(int button)
        {
            return new InputBinding { Kind = KindGamepadButton, Code = button };
        }

        public static InputBinding Axis(int axis, int dir, float threshold)
        {
            return new InputBinding { Kind = KindGamepadAxis, Code = axis, Dir = dir, Threshold = threshold };
        }

        public InputDevice Device => Kind == KindKey ? InputDevice.Keyboard : InputDevice.Gamepad;

        public bool IsValid
        {
            get
            {
                if (Code < 0) return false;
                if (Kind == KindKey) return Code < 512;
                if (Kind == KindGamepadButton) return Code < 15;
                if (Kind == KindGamepadAxis) return Code < 6 && Dir >= -1 && Dir <= 1 && Threshold > 0f;
                return false;
            }
        }

        public bool Equals(InputBinding other)
        {
            if (Kind != other.Kind || Code != other.Code) return false;
            return Kind != KindGamepadAxis || Dir == other.Dir;
        }

        public override bool Equals(object obj) => obj is InputBinding other && Equals(other);

        public override int GetHashCode() => Kind * 1000 + Code * 4 + (Kind == KindGamepadAxis ? Dir + 1 : 0);

        public string Serialize()
        {
            if (Kind == KindKey) return "key:" + Code.ToString(CultureInfo.InvariantCulture);
            if (Kind == KindGamepadButton) return "gp_btn:" + Code.ToString(CultureInfo.InvariantCulture);
            return "gp_axis:" + Code.ToString(CultureInfo.InvariantCulture) + ":" +
                   Dir.ToString(CultureInfo.InvariantCulture) + ":" +
                   Threshold.ToString("0.##", CultureInfo.InvariantCulture);
        }

        public static bool TryParse(string text, out InputBinding binding)
        {
            binding = default;
            if (string.IsNullOrEmpty(text)) return false;
            string[] parts = text.Split(':');
            if (parts.Length < 2) return false;

            if (parts[0] == "key" && parts.Length == 2)
            {
                if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int code)) return false;
                binding = Key(code);
                return binding.IsValid;
            }
            if (parts[0] == "gp_btn" && parts.Length == 2)
            {
                if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int code)) return false;
                binding = Button(code);
                return binding.IsValid;
            }
            if (parts[0] == "gp_axis" && parts.Length == 4)
            {
                if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int axis) ||
                    !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int dir) ||
                    !float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float threshold))
                    return false;
                binding = Axis(axis, dir, threshold);
                return binding.IsValid;
            }
            return false;
        }

        /// <summary>设置页显示用名称；不参与输入判定。</summary>
        public string DisplayName
        {
            get
            {
                if (Kind == KindKey) return Scancodes.Name(Code);
                if (Kind == KindGamepadButton) return GamepadButtons.Name(Code);
                return GamepadAxes.Name(Code, Dir);
            }
        }
    }

    /// <summary>
    /// 动作 → 绑定列表，按设备分成键盘、手柄两套独立配置。
    /// 默认表保留原有手感；bindings.cfg 用 [keyboard] / [gamepad] 两节持久化，
    /// 缺项/坏项回落默认值，并兼容旧版扁平格式迁移。
    /// </summary>
    internal sealed class BindingStore
    {
        public const string FileName = "bindings.cfg";
        private const int Version = 2;

        private static string FilePath => AssetPaths.Resolve(FileName);

        private readonly Dictionary<InputAction, List<InputBinding>> _keyboard =
            new Dictionary<InputAction, List<InputBinding>>();
        private readonly Dictionary<InputAction, List<InputBinding>> _gamepad =
            new Dictionary<InputAction, List<InputBinding>>();

        public BindingStore() : this(true) { }

        /// <summary>loadFromFile=false 只用于自检：纯默认表，不读磁盘，避免与其它 smoke 进程抢配置。</summary>
        public BindingStore(bool loadFromFile)
        {
            ResetDefaults();
            if (loadFromFile) Load();
        }

        private Dictionary<InputAction, List<InputBinding>> Map(InputDevice device)
        {
            return device == InputDevice.Gamepad ? _gamepad : _keyboard;
        }

        /// <summary>某设备下某动作的全部绑定。</summary>
        public IList<InputBinding> Get(InputAction action, InputDevice device)
        {
            return Map(device).TryGetValue(action, out List<InputBinding> list)
                ? list
                : Array.Empty<InputBinding>();
        }

        /// <summary>运行时用：合并键盘与手柄两区，任意设备按下都生效。</summary>
        public IList<InputBinding> All(InputAction action)
        {
            var result = new List<InputBinding>(Get(action, InputDevice.Keyboard));
            result.AddRange(Get(action, InputDevice.Gamepad));
            return result;
        }

        public InputBinding Primary(InputAction action, InputDevice device)
        {
            IList<InputBinding> list = Get(action, device);
            return list.Count > 0 ? list[0] : default;
        }

        /// <summary>设置页显示用：把某设备下某动作的绑定拼成一行文本。</summary>
        public string Display(InputAction action, InputDevice device)
        {
            IList<InputBinding> list = Get(action, device);
            if (list.Count == 0) return "—";
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) sb.Append(" / ");
                sb.Append(list[i].DisplayName);
            }
            return sb.ToString();
        }

        public void ResetDefaults()
        {
            _keyboard.Clear();
            _gamepad.Clear();
            Set(InputAction.MoveUp,
                new[] { InputBinding.Key(Scancodes.W), InputBinding.Key(Scancodes.Up) },
                new[] { InputBinding.Button(GamepadButtons.DpadUp),
                        InputBinding.Axis(GamepadAxes.LeftY, -1, 0.25f) });
            Set(InputAction.MoveDown,
                new[] { InputBinding.Key(Scancodes.S), InputBinding.Key(Scancodes.Down) },
                new[] { InputBinding.Button(GamepadButtons.DpadDown),
                        InputBinding.Axis(GamepadAxes.LeftY, 1, 0.25f) });
            Set(InputAction.MoveLeft,
                new[] { InputBinding.Key(Scancodes.A), InputBinding.Key(Scancodes.Left) },
                new[] { InputBinding.Button(GamepadButtons.DpadLeft),
                        InputBinding.Axis(GamepadAxes.LeftX, -1, 0.25f) });
            Set(InputAction.MoveRight,
                new[] { InputBinding.Key(Scancodes.D), InputBinding.Key(Scancodes.Right) },
                new[] { InputBinding.Button(GamepadButtons.DpadRight),
                        InputBinding.Axis(GamepadAxes.LeftX, 1, 0.25f) });
            Set(InputAction.Attack,
                new[] { InputBinding.Key(Scancodes.Space) },
                new[] { InputBinding.Button(GamepadButtons.South),
                        InputBinding.Axis(GamepadAxes.RightTrigger, 1, 0.5f) });
            Set(InputAction.Skill,
                new[] { InputBinding.Key(Scancodes.J) },
                new[] { InputBinding.Button(GamepadButtons.West) });
            Set(InputAction.Pause,
                new[] { InputBinding.Key(Scancodes.Escape), InputBinding.Key(Scancodes.AcBack) },
                new[] { InputBinding.Button(GamepadButtons.Start) });
            Set(InputAction.Confirm,
                new[] { InputBinding.Key(Scancodes.Return), InputBinding.Key(Scancodes.Space) },
                new[] { InputBinding.Button(GamepadButtons.South) });
            Set(InputAction.Back,
                new[] { InputBinding.Key(Scancodes.Escape), InputBinding.Key(Scancodes.AcBack) },
                new[] { InputBinding.Button(GamepadButtons.East) });
        }

        private void Set(InputAction action, InputBinding[] keyboard, InputBinding[] gamepad)
        {
            _keyboard[action] = new List<InputBinding>(keyboard);
            _gamepad[action] = new List<InputBinding>(gamepad);
        }

        /// <summary>
        /// 把 binding 设为 action 在 device 分区下的唯一绑定（所见即所得，不残留隐藏别名）。
        /// 只影响该设备分区：改手柄不会动键盘，改键盘不会动手柄。
        /// 同一设备分区内其它动作上的同一绑定会被移除，避免一键触发两个动作。
        /// </summary>
        public void Assign(InputAction action, InputDevice device, InputBinding binding)
        {
            if (!binding.IsValid || binding.Device != device) return;
            Dictionary<InputAction, List<InputBinding>> map = Map(device);
            foreach (KeyValuePair<InputAction, List<InputBinding>> pair in map)
            {
                if (pair.Key != action) pair.Value.RemoveAll(x => x.Equals(binding));
            }
            map[action] = new List<InputBinding> { binding };
        }

        /// <summary>返回绑定在当前设备分区内所属动作；无冲突返回 Count。</summary>
        public InputAction FindConflict(InputBinding binding, InputAction except, InputDevice device)
        {
            foreach (KeyValuePair<InputAction, List<InputBinding>> pair in Map(device))
            {
                if (pair.Key == except) continue;
                if (pair.Value.Exists(x => x.Equals(binding))) return pair.Key;
            }
            return InputAction.Count;
        }

        public void Save()
        {
            try
            {
                var sb = new StringBuilder();
                sb.Append("v=").Append(Version.ToString(CultureInfo.InvariantCulture)).Append('\n');
                WriteSection(sb, "[keyboard]", _keyboard);
                WriteSection(sb, "[gamepad]", _gamepad);
                AssetPaths.WriteText(FilePath, sb.ToString());
            }
            catch (Exception ex)
            {
                Sloth.Host.log("[bindings] save failed: " + ex.Message);
            }
        }

        private static void WriteSection(StringBuilder sb, string header,
                                         Dictionary<InputAction, List<InputBinding>> map)
        {
            sb.Append(header).Append('\n');
            foreach (InputAction action in Enum.GetValues(typeof(InputAction)))
            {
                if (action == InputAction.Count) continue;
                if (!map.TryGetValue(action, out List<InputBinding> list) || list.Count == 0) continue;
                var text = new StringBuilder();
                for (int i = 0; i < list.Count; i++)
                {
                    if (i > 0) text.Append('|');
                    text.Append(list[i].Serialize());
                }
                sb.Append(action.ToString().ToLowerInvariant()).Append('=').Append(text).Append('\n');
            }
        }

        public void Load()
        {
            try
            {
                if (!AssetPaths.Exists(FilePath)) return;
                int version = 0;
                bool legacy = false;
                InputDevice section = InputDevice.Keyboard;
                bool inSection = false;

                foreach (string raw in AssetPaths.ReadLines(FilePath))
                {
                    string line = raw.Trim();
                    if (line.Length == 0) continue;
                    if (line == "[keyboard]") { section = InputDevice.Keyboard; inSection = true; continue; }
                    if (line == "[gamepad]") { section = InputDevice.Gamepad; inSection = true; continue; }

                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string value = line.Substring(eq + 1).Trim();
                    if (key == "v")
                    {
                        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out version);
                        continue;
                    }
                    if (!Enum.TryParse(key, true, out InputAction action) || action == InputAction.Count) continue;

                    var list = new List<InputBinding>();
                    string[] pieces = value.Split('|');
                    for (int i = 0; i < pieces.Length; i++)
                    {
                        if (InputBinding.TryParse(pieces[i].Trim(), out InputBinding binding)) list.Add(binding);
                    }
                    if (list.Count == 0) continue;

                    if (!inSection)
                    {
                        // 旧版扁平格式：按绑定类型分流到两个设备区。
                        legacy = true;
                        var kb = new List<InputBinding>();
                        var gp = new List<InputBinding>();
                        for (int i = 0; i < list.Count; i++)
                        {
                            if (list[i].Kind == InputBinding.KindKey) kb.Add(list[i]);
                            else gp.Add(list[i]);
                        }
                        if (kb.Count > 0)
                        {
                            MigrateOldAssignments(action, kb);
                            _keyboard[action] = kb;
                        }
                        if (gp.Count > 0) _gamepad[action] = gp;
                    }
                    else
                    {
                        Map(section)[action] = list;
                    }
                }
                // 把旧格式或迁移过的配置回写成 v2 分区格式。
                if (legacy || version < Version) Save();
            }
            catch (Exception ex)
            {
                Sloth.Host.log("[bindings] load failed: " + ex.Message);
            }
        }

        /// <summary>旧版键盘换键会把旧键留在列表里；加载时把它清掉。</summary>
        private static bool MigrateOldAssignments(InputAction action, List<InputBinding> list)
        {
            int firstKey = list.FindIndex(x => x.Kind == InputBinding.KindKey);
            if (firstKey < 0) return false;
            if (list[firstKey].Equals(InputBinding.Key(DefaultKey(action)))) return false;

            bool changed = false;
            for (int i = list.Count - 1; i > firstKey; i--)
            {
                if (list[i].Kind != InputBinding.KindKey) continue;
                list.RemoveAt(i);
                changed = true;
            }
            return changed;
        }

        private static int DefaultKey(InputAction action)
        {
            switch (action)
            {
                case InputAction.MoveUp: return Scancodes.W;
                case InputAction.MoveDown: return Scancodes.S;
                case InputAction.MoveLeft: return Scancodes.A;
                case InputAction.MoveRight: return Scancodes.D;
                case InputAction.Attack: return Scancodes.Space;
                case InputAction.Skill: return Scancodes.J;
                case InputAction.Pause: return Scancodes.Escape;
                case InputAction.Confirm: return Scancodes.Return;
                case InputAction.Back: return Scancodes.Escape;
                default: return -1;
            }
        }
    }
}
