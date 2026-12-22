using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using ProjectProxy2D.Render;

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
    /// 动作 → 绑定列表。默认表保持迁移前的键盘/手柄手感；
    /// bindings.cfg 只覆盖用户显式改过的动作，缺项/坏项回落默认值。
    /// </summary>
    internal sealed class BindingStore
    {
        public const string FileName = "bindings.cfg";
        private const int Version = 1;

        private static string FilePath => AssetPaths.Resolve(FileName);

        private readonly Dictionary<InputAction, List<InputBinding>> _map =
            new Dictionary<InputAction, List<InputBinding>>();

        public BindingStore() : this(true) { }

        /// <summary>loadFromFile=false 只用于自检：纯默认表，不读磁盘，避免与其它 smoke 进程抢配置。</summary>
        public BindingStore(bool loadFromFile)
        {
            ResetDefaults();
            if (loadFromFile) Load();
        }

        public IList<InputBinding> Get(InputAction action)
        {
            return _map.TryGetValue(action, out List<InputBinding> list)
                ? list
                : Array.Empty<InputBinding>();
        }

        public InputBinding Primary(InputAction action)
        {
            IList<InputBinding> list = Get(action);
            return list.Count > 0 ? list[0] : default;
        }

        public void ResetDefaults()
        {
            _map.Clear();
            Set(InputAction.MoveUp,
                InputBinding.Key(Scancodes.W), InputBinding.Key(Scancodes.Up),
                InputBinding.Button(GamepadButtons.DpadUp),
                InputBinding.Axis(GamepadAxes.LeftY, -1, 0.25f));
            Set(InputAction.MoveDown,
                InputBinding.Key(Scancodes.S), InputBinding.Key(Scancodes.Down),
                InputBinding.Button(GamepadButtons.DpadDown),
                InputBinding.Axis(GamepadAxes.LeftY, 1, 0.25f));
            Set(InputAction.MoveLeft,
                InputBinding.Key(Scancodes.A), InputBinding.Key(Scancodes.Left),
                InputBinding.Button(GamepadButtons.DpadLeft),
                InputBinding.Axis(GamepadAxes.LeftX, -1, 0.25f));
            Set(InputAction.MoveRight,
                InputBinding.Key(Scancodes.D), InputBinding.Key(Scancodes.Right),
                InputBinding.Button(GamepadButtons.DpadRight),
                InputBinding.Axis(GamepadAxes.LeftX, 1, 0.25f));
            Set(InputAction.Attack,
                InputBinding.Key(Scancodes.Space),
                InputBinding.Button(GamepadButtons.South),
                InputBinding.Axis(GamepadAxes.RightTrigger, 1, 0.5f));
            Set(InputAction.Skill,
                InputBinding.Key(Scancodes.J),
                InputBinding.Button(GamepadButtons.West));
            Set(InputAction.Pause,
                InputBinding.Key(Scancodes.Escape), InputBinding.Key(Scancodes.AcBack),
                InputBinding.Button(GamepadButtons.Start));
            Set(InputAction.Confirm,
                InputBinding.Key(Scancodes.Return), InputBinding.Key(Scancodes.Space),
                InputBinding.Button(GamepadButtons.South));
            Set(InputAction.Back,
                InputBinding.Key(Scancodes.Escape), InputBinding.Key(Scancodes.AcBack),
                InputBinding.Button(GamepadButtons.East));
        }

        private void Set(InputAction action, params InputBinding[] bindings)
        {
            _map[action] = new List<InputBinding>(bindings);
        }

        /// <summary>
        /// 把 binding 设为 action 的主绑定，并清掉该动作上同类别的旧绑定：
        /// 键盘换键时 W/↑ 一起让位给 B，手柄换键只替换同类按钮/轴，不误删摇杆轴。
        /// 其它动作上的同一绑定也会被移除，避免一键触发两个动作。
        /// </summary>
        public void Assign(InputAction action, InputBinding binding)
        {
            if (!binding.IsValid) return;
            foreach (KeyValuePair<InputAction, List<InputBinding>> pair in _map)
            {
                if (pair.Key != action) pair.Value.RemoveAll(x => x.Equals(binding));
            }

            List<InputBinding> list = _map[action];
            list.RemoveAll(x => x.Kind == binding.Kind);
            list.Insert(0, binding);
        }

        /// <summary>返回绑定当前所属动作；没有冲突时返回 Count。</summary>
        public InputAction FindConflict(InputBinding binding, InputAction except)
        {
            foreach (KeyValuePair<InputAction, List<InputBinding>> pair in _map)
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
                using (var w = new StreamWriter(FilePath, false))
                {
                    w.Write("v=" + Version.ToString(CultureInfo.InvariantCulture) + "\n");
                    foreach (InputAction action in Enum.GetValues(typeof(InputAction)))
                    {
                        if (action == InputAction.Count) continue;
                        IList<InputBinding> list = Get(action);
                        if (list.Count == 0) continue;
                        var text = new System.Text.StringBuilder();
                        for (int i = 0; i < list.Count; i++)
                        {
                            if (i > 0) text.Append('|');
                            text.Append(list[i].Serialize());
                        }
                        w.Write(action.ToString().ToLowerInvariant() + "=" + text + "\n");
                    }
                }
            }
            catch (Exception ex)
            {
                Sloth.Host.log("[bindings] save failed: " + ex.Message);
            }
        }

        /// <summary>旧版 Assign 会把新键插到前面但保留旧键；加载时把它清掉。</summary>
        private static void MigrateOldAssignments(InputAction action, List<InputBinding> list)
        {
            int firstKey = list.FindIndex(x => x.Kind == InputBinding.KindKey);
            if (firstKey < 0) return;
            if (list[firstKey].Equals(InputBinding.Key(DefaultKey(action)))) return;

            // 主键盘绑定已被用户改过：同动作里残留的其它键盘绑定都是旧别名，清掉。
            for (int i = list.Count - 1; i > firstKey; i--)
            {
                if (list[i].Kind == InputBinding.KindKey) list.RemoveAt(i);
            }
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

        public void Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                foreach (string raw in File.ReadAllLines(FilePath))
                {
                    int eq = raw.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = raw.Substring(0, eq).Trim();
                    string value = raw.Substring(eq + 1).Trim();
                    if (key == "v") continue;
                    if (!Enum.TryParse(key, true, out InputAction action) || action == InputAction.Count) continue;

                    var list = new List<InputBinding>();
                    string[] pieces = value.Split('|');
                    for (int i = 0; i < pieces.Length; i++)
                    {
                        if (InputBinding.TryParse(pieces[i].Trim(), out InputBinding binding)) list.Add(binding);
                    }
                    if (list.Count > 0)
                    {
                        MigrateOldAssignments(action, list);
                        _map[action] = list;
                    }
                }
            }
            catch (Exception ex)
            {
                Sloth.Host.log("[bindings] load failed: " + ex.Message);
            }
        }
    }
}
