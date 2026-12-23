using System;
using System.Collections.Generic;
using System.Reflection;
using ProjectProxy2D.Config;
using ProjectProxy2D.Game;
using ProjectProxy2D.Input;
using ProjectProxy2D.Numerics;
using ProjectProxy2D.Scenes;
using ProjectProxy2D.World;
using ProjectProxy2D.Components;
using ProjectProxy2D.Net;
using Scene = Sloth.Scene.Scene;


namespace ProjectProxy2D.Smoke
{
    /// <summary>
    /// IDL 绑定链路的 C# 侧自检，只在 --smoke 下运行。验证三件事：
    ///   1) IDL 驱动的 internal call 能从 C# 走到共享 thunk；
    ///   2) C 层创建的句柄在脚本层表现为强类型对象（public API 无 IntPtr）；
    ///   3) 对象被 GC 后 C 侧自动析构，句柄计数配平。
    /// 业务层通过 Sloth.* 强类型 API 调用；互操作入口的 IntPtr 不属于公开 API。
    /// </summary>
    internal static class BindingSmokeCheck
    {
        internal static bool Passed { get; private set; }
        internal static string Detail { get; private set; } = "not-run";
        private static string _vec2Detail = "n/a";
        private static string _utf8Detail = "n/a";
        private static string _rayDetail = "n/a";
        private static string _floorDetail = "n/a";
        private static string _gamepadDetail = "n/a";

        private static void CreateAndDrop(ulong seed)
        {
            var rng = Sloth.Core.Lcg.RandomCreate(seed);
            uint a = Sloth.Core.Lcg.RandomNext(rng);
            uint b = Sloth.Core.Lcg.RandomNext(rng);
            if (a == b) throw new InvalidOperationException("joy_core_lcg_random_next returned identical values");
        }

        /* 真正调用已开放的 L0 API 并校验返回值，而不只是「注册成功 + argc 守卫」。
         * 这些都是纯标量、无句柄、无窗口上下文，可在 dummy 驱动下稳定复现；
         * JMath* 三条用于确认 jmath.h 的包装层确实能被脚本调用。 */
        private static bool CheckRealCalls()
        {
            // joy_scene_procmap_wave_seed(base, wave) = base + wave * 1000003（jprocmap.c:285）
            uint seed = Sloth.Scene.Pm.WaveSeed(12345u, 2);
            bool seedOk = seed == 2012351u;

            ulong h1 = Sloth.Core.App.Murmur3Hash("joy");
            ulong h2 = Sloth.Core.App.Murmur3Hash("joy");
            ulong h3 = Sloth.Core.App.Murmur3Hash("Joy");
            bool hashOk = h1 != 0 && h1 == h2 && h1 != h3;

            // jmath.h 的 vec2_add / vec2_dot：{1,2} + {3,4} == {4,6}，点积 11
            float vx = Sloth.Math.Vec2.AddX(1f, 2f, 3f, 4f);
            float vy = Sloth.Math.Vec2.AddY(1f, 2f, 3f, 4f);
            float dot = Sloth.Math.Vec2.Dot(1f, 2f, 3f, 4f);
            _vec2Detail = vx + "," + vy + " dot=" + dot;
            bool vec2Ok = System.Math.Abs(vx - 4f) < 0.001f
                       && System.Math.Abs(vy - 6f) < 0.001f
                       && System.Math.Abs(dot - 11f) < 0.001f;

            // 借用字符串返回（borrowed char*）：thunk 的 JOY_V_STR 必须能拷成托管 string，
            // 且 public 签名里不能出现 byte* / IntPtr。
            string err = Sloth.Core.App.GetError();
            bool textOk = err != null;

            // 出参链路：thunk 把多值返回打包成结果结构体，直接读字段。
            var now = Sloth.Core.Utils.GetCurrentTime();
            bool outOk = now.Ok && now.MsTicks > 0;

            // inout 出参：pos 既是输入也是输出。utf8_next("Aé", 3, pos) 必须能逐字符推进，
            // 否则 thunk 只会把 pos 当纯输出（永远从 0 开始），迭代语义就坏了。
            int decCode = Sloth.Core.Utf8.Decode("A").Code;
            var utf8Next1 = Sloth.Core.Utf8.Next("A\u00e9", 0);
            int n1 = utf8Next1.Result;
            ulong pos1 = utf8Next1.Pos;
            int code1 = utf8Next1.Code;
            var utf8Next2 = Sloth.Core.Utf8.Next("A\u00e9", pos1);
            int n2 = utf8Next2.Result;
            ulong pos2 = utf8Next2.Pos;
            int code2 = utf8Next2.Code;
            bool utf8Ok = decCode == 65
                       && n1 == 1 && pos1 == 1 && code1 == 65
                       && n2 == 1 && pos2 == 3 && code2 == 233;
            _utf8Detail = pos1 + "," + code1 + " " + pos2 + "," + code2;

            // 结构体按值返回：bundle 里放结构体字段，直接读结果结构体字段。
            // 射线 (0,0)→(1,0) 打圆心 (5,0) 半径 1 的圆：命中点 (4,0)、距离 4、法线 (-1,0)。
            var ray = Sloth.Collision.Collision2d.GetRayCircle(0f, 0f, 1f, 0f, 5f, 0f, 1f);
            bool rayOk = ray.Hit
                      && System.Math.Abs(ray.Distance - 4f) < 0.001f
                      && System.Math.Abs(ray.PointX - 4f) < 0.001f
                      && System.Math.Abs(ray.PointY) < 0.001f
                      && System.Math.Abs(ray.NormalX + 1f) < 0.001f
                      && System.Math.Abs(ray.NormalY) < 0.001f;
            _rayDetail = "hit=" + ray.Hit + " d=" + ray.Distance + " p=" + ray.PointX + "," + ray.PointY
                       + " n=" + ray.NormalX + "," + ray.NormalY;

            // 物理手柄：确认 IDL 生成的 Poll/Count/IsConnected/GetAxis/GetButton 可调用。
            // 没有插手柄时 count=0，getter 必须安全返回零值，不能抛异常。
            Sloth.Core.Gamepad.Poll();
            int gamepadCount = Sloth.Core.Gamepad.Count();
            bool gamepadConnected = Sloth.Core.Gamepad.IsConnected(0);
            float gamepadAxis = Sloth.Core.Gamepad.GetAxis(0, NativeGamepadSource.AxisLeftX);
            bool gamepadButton = Sloth.Core.Gamepad.GetButton(0, NativeGamepadSource.ButtonSouth);
            bool gamepadOk = gamepadCount >= 0 &&
                             (gamepadConnected || (gamepadAxis == 0f && !gamepadButton));
            _gamepadDetail = "count=" + gamepadCount + " connected=" + gamepadConnected;

            // 定点向下取整现在走 C 层 Fixed.FloorToInt；必须同时覆盖正数与负数。
            int floorNeg = Sloth.Math.Fixed.FloorToInt(Sloth.Math.Fixed.FromFloat(-1.25f));
            int floorPos = Sloth.Math.Fixed.FloorToInt(Sloth.Math.Fixed.FromFloat(2.75f));
            bool floorOk = floorNeg == -2 && floorPos == 2;
            _floorDetail = floorNeg + "," + floorPos;

            return seedOk && hashOk && vec2Ok && textOk && outOk && utf8Ok && rayOk
                && gamepadOk && floorOk;
        }

        /* 手柄映射：不依赖真实硬件，用假快照验证左摇杆 / D-pad / A / RT → 玩法位。 */
        private static bool CheckGamepadMapping()
        {
            var stick = new GameplayInputState();
            GamepadInputMapper.Apply(stick, new GamepadSnapshot
            {
                Connected = true,
                LeftX = 0.8f,
                LeftY = -0.7f,
                South = true,
            });
            bool stickOk = (stick.Mask & (Protocol.InputRight | Protocol.InputUp)) ==
                           (Protocol.InputRight | Protocol.InputUp)
                           && (stick.Mask & Protocol.InputAttack) != 0;

            var dpad = new GameplayInputState();
            GamepadInputMapper.Apply(dpad, new GamepadSnapshot
            {
                Connected = true,
                DpadLeft = true,
                RightTrigger = 0.9f,
            });
            bool dpadOk = (dpad.Mask & Protocol.InputLeft) != 0
                          && (dpad.Mask & Protocol.InputAttack) != 0;

            GamepadInputMapper.Apply(stick, default);
            bool clearOk = stick.Mask == 0;
            return stickOk && dpadOk && clearOk;
        }

        /* 前置检查：公开入口不能把 IntPtr / 裸句柄暴露给业务层。 */
        private static bool PublicApiHasNoRawPointers()
        {
            foreach (Type t in typeof(Sloth.Diagnostics).Assembly.GetTypes())
            {
                if (t.Namespace == null || !t.Namespace.StartsWith("Sloth", StringComparison.Ordinal)) continue;
                if (t.Namespace == "Sloth.Internal") continue;
                /* 宿主互操作入口天然收/吐 IntPtr（lookup 函数指针、借用的原生句柄），
                 * 它们不属于脚本公开 API，不参与「无裸指针」约束。 */
                if (t == typeof(Sloth.NativeFuncs)) continue;
                foreach (MethodInfo m in t.GetMethods(
                    BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
                {
                    if (m.ReturnType == typeof(IntPtr)) return false;
                    foreach (ParameterInfo p in m.GetParameters())
                    {
                        if (p.ParameterType == typeof(IntPtr)) return false;
                    }
                }
            }
            return true;
        }

        /* 绑定表：默认表、设备隔离、冲突转移、序列化往返（只在内存里改，不写 bindings.cfg）。 */
        private static bool CheckBindingStore()
        {
            var store = new BindingStore(false);
            bool defaultOk = store.Primary(InputAction.MoveUp, InputDevice.Keyboard)
                                  .Equals(InputBinding.Key(Scancodes.W)) &&
                             store.Get(InputAction.MoveUp, InputDevice.Gamepad)
                                  .Contains(InputBinding.Button(GamepadButtons.DpadUp)) &&
                             store.Get(InputAction.Attack, InputDevice.Gamepad)
                                  .Contains(InputBinding.Axis(GamepadAxes.RightTrigger, 1, 0.5f));

            // 键盘换键：只改键盘区，不残留旧键，手柄区不动。
            InputBinding replacement = InputBinding.Key(Scancodes.B);
            store.Assign(InputAction.MoveUp, InputDevice.Keyboard, replacement);
            bool keyboardOk = store.Primary(InputAction.MoveUp, InputDevice.Keyboard).Equals(replacement) &&
                              !store.Get(InputAction.MoveUp, InputDevice.Keyboard)
                                   .Contains(InputBinding.Key(Scancodes.W)) &&
                              store.Get(InputAction.MoveUp, InputDevice.Keyboard).Count == 1 &&
                              store.Get(InputAction.MoveUp, InputDevice.Gamepad)
                                   .Contains(InputBinding.Button(GamepadButtons.DpadUp));

            // 手柄换键：只改手柄区，键盘区不动。
            InputBinding gpKey = InputBinding.Button(GamepadButtons.North);
            store.Assign(InputAction.Attack, InputDevice.Gamepad, gpKey);
            bool gamepadOk = store.Primary(InputAction.Attack, InputDevice.Gamepad).Equals(gpKey) &&
                             !store.Get(InputAction.Attack, InputDevice.Gamepad)
                                  .Contains(InputBinding.Button(GamepadButtons.South)) &&
                             store.Primary(InputAction.Attack, InputDevice.Keyboard)
                                  .Equals(InputBinding.Key(Scancodes.Space)) &&
                             store.FindConflict(gpKey, InputAction.Attack, InputDevice.Gamepad) == InputAction.Count;

            InputBinding parsed;
            bool keyRoundTrip = InputBinding.TryParse(replacement.Serialize(), out parsed) && parsed.Equals(replacement);
            InputBinding axis = InputBinding.Axis(GamepadAxes.LeftY, -1, 0.25f);
            bool axisRoundTrip = InputBinding.TryParse(axis.Serialize(), out parsed) && parsed.Equals(axis);
            return defaultOk && keyboardOk && gamepadOk && keyRoundTrip && axisRoundTrip;
        }

        /* 统一解析器：轴→方向、按下沿、设置页捕获（全部用假快照，不依赖硬件）。 */
        private static bool CheckBindingResolver()
        {
            var resolver = new BindingInput(new BindingStore(false));
            var neutral = new GamepadSnapshot
            {
                Connected = true,
                Buttons = new bool[15],
                Axes = new float[6]
            };
            var stick = new GamepadSnapshot
            {
                Connected = true,
                Buttons = new bool[15],
                Axes = new float[6]
            };
            stick.Axes[GamepadAxes.LeftX] = 0.8f;
            stick.Axes[GamepadAxes.RightTrigger] = 0.9f;

            resolver.Advance(stick);
            bool axisDown = resolver.IsDown(InputAction.MoveRight, null) &&
                            resolver.IsDown(InputAction.Attack, null);

            resolver.Advance(neutral);
            var south = new GamepadSnapshot
            {
                Connected = true,
                Buttons = new bool[15],
                Axes = new float[6]
            };
            south.Buttons[GamepadButtons.South] = true;
            resolver.Advance(south);
            bool edgeOk = resolver.WasPressed(InputAction.Attack, null);

            InputBinding captured;
            bool captureOk = resolver.TryCaptureGamepad(out captured) &&
                             captured.Equals(InputBinding.Button(GamepadButtons.South));
            return axisDown && edgeOk && captureOk;
        }

        internal static void Run()
        {
            try
            {
                uint live0 = Sloth.Diagnostics.LiveCount;
                uint dead0 = Sloth.Diagnostics.DestroyCount;

                ulong ticks = Sloth.Core.App.GetTicks();
                int cached = Sloth.R2d.Text.CacheGetCount();

                CreateAndDrop(12345UL);
                uint liveAfter = Sloth.Diagnostics.LiveCount;

                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();

                uint liveNow = Sloth.Diagnostics.LiveCount;
                uint deadNow = Sloth.Diagnostics.DestroyCount;

                bool realOk = CheckRealCalls();
                bool opaqueOk = PublicApiHasNoRawPointers();
                bool gamepadMapOk = CheckGamepadMapping();
                bool bindStoreOk = CheckBindingStore();
                bool bindResolverOk = CheckBindingResolver();

                Passed = liveAfter == live0 + 1
                      && liveNow == live0
                      && deadNow == dead0 + 1
                      && realOk
                      && opaqueOk
                      && gamepadMapOk
                      && bindStoreOk
                      && bindResolverOk;
                Detail = "ticks=" + ticks + " cache=" + cached
                       + " live=" + live0 + "->" + liveAfter + "->" + liveNow
                       + " destroyed=" + (deadNow - dead0)
                       + " real=" + realOk + " opaque=" + opaqueOk
                       + " vec2=" + _vec2Detail + " utf8=" + _utf8Detail
                       + " ray=" + _rayDetail + " gamepad=" + _gamepadDetail
                       + " floor=" + _floorDetail
                       + " map=" + gamepadMapOk
                       + " bind=" + (bindStoreOk && bindResolverOk);
                Sloth.Host.log("[api.cs] " + (Passed ? "PASS " : "FAIL ") + Detail);
            }
            catch (Exception ex)
            {
                Passed = false;
                Detail = ex.GetType().Name + ": " + ex.Message;
                Sloth.Host.log("[api.cs] FAIL " + Detail);
            }
        }
    }
}
