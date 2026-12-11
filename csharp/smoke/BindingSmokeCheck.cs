using System;
using System.Collections.Generic;
using System.Reflection;
using JoyGame.Config;
using JoyGame.Game;
using JoyGame.Input;
using JoyGame.Numerics;
using JoyGame.Scenes;
using JoyGame.World;
using JoyGame.Components;
using JoyGame.Net;
using Scene = Joy.Scene.Scene;


namespace JoyGame.Smoke
{
    /// <summary>
    /// P1 新绑定链路的 C# 侧自检，只在 --smoke 下运行。验证三件事：
    ///   1) IDL 驱动的 internal call 能从 C# 走到共享 thunk；
    ///   2) C 层创建的句柄在脚本层表现为强类型对象（public API 无 IntPtr）；
    ///   3) 对象被 GC 后 C 侧自动析构，句柄计数配平。
    /// 旧的 Joy.* 胶水与业务调用点完全不动。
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
        private static string _coopDetail = "n/a";
        private static string _spawnDetail = "n/a";

        private static void CreateAndDrop(ulong seed)
        {
            var rng = Joy.Core.Lcg.RandomCreate(seed);
            uint a = Joy.Core.Lcg.RandomNext(rng);
            uint b = Joy.Core.Lcg.RandomNext(rng);
            if (a == b) throw new InvalidOperationException("joy_core_lcg_random_next returned identical values");
        }

        /* 真正调用已开放的 L0 API 并校验返回值，而不只是「注册成功 + argc 守卫」。
         * 这些都是纯标量、无句柄、无窗口上下文，可在 dummy 驱动下稳定复现；
         * JMath* 三条用于确认 jmath.h 的包装层确实能被脚本调用。 */
        private static bool CheckRealCalls()
        {
            // joy_scene_procmap_wave_seed(base, wave) = base + wave * 1000003（jprocmap.c:285）
            uint seed = Joy.Scene.Pm.WaveSeed(12345u, 2);
            bool seedOk = seed == 2012351u;

            ulong h1 = Joy.Core.App.Murmur3Hash("joy");
            ulong h2 = Joy.Core.App.Murmur3Hash("joy");
            ulong h3 = Joy.Core.App.Murmur3Hash("Joy");
            bool hashOk = h1 != 0 && h1 == h2 && h1 != h3;

            // jmath.h 的 vec2_add / vec2_dot：{1,2} + {3,4} == {4,6}，点积 11
            float vx = Joy.JMath.Vec2.AddX(1f, 2f, 3f, 4f);
            float vy = Joy.JMath.Vec2.AddY(1f, 2f, 3f, 4f);
            float dot = Joy.JMath.Vec2.Dot(1f, 2f, 3f, 4f);
            _vec2Detail = vx + "," + vy + " dot=" + dot;
            bool vec2Ok = System.Math.Abs(vx - 4f) < 0.001f
                       && System.Math.Abs(vy - 6f) < 0.001f
                       && System.Math.Abs(dot - 11f) < 0.001f;

            // 借用字符串返回（borrowed char*）：thunk 的 JOY_V_STR 必须能拷成托管 string，
            // 且 public 签名里不能出现 byte* / IntPtr。
            string err = Joy.Core.App.GetError();
            bool textOk = err != null;

            // 出参链路：thunk 把多值返回打包成结果结构体，直接读字段。
            var now = Joy.Core.Utils.GetCurrentTime();
            bool outOk = now.Ok && now.MsTicks > 0;

            // inout 出参：pos 既是输入也是输出。utf8_next("Aé", 3, pos) 必须能逐字符推进，
            // 否则 thunk 只会把 pos 当纯输出（永远从 0 开始），迭代语义就坏了。
            int decCode = Joy.Core.Utf8.Decode("A").Code;
            var utf8Next1 = Joy.Core.Utf8.Next("A\u00e9", 0);
            int n1 = utf8Next1.Result;
            ulong pos1 = utf8Next1.Pos;
            int code1 = utf8Next1.Code;
            var utf8Next2 = Joy.Core.Utf8.Next("A\u00e9", pos1);
            int n2 = utf8Next2.Result;
            ulong pos2 = utf8Next2.Pos;
            int code2 = utf8Next2.Code;
            bool utf8Ok = decCode == 65
                       && n1 == 1 && pos1 == 1 && code1 == 65
                       && n2 == 1 && pos2 == 3 && code2 == 233;
            _utf8Detail = pos1 + "," + code1 + " " + pos2 + "," + code2;

            // 结构体按值返回：bundle 里放结构体字段，直接读结果结构体字段。
            // 射线 (0,0)→(1,0) 打圆心 (5,0) 半径 1 的圆：命中点 (4,0)、距离 4、法线 (-1,0)。
            var ray = Joy.Collision.Collision2d.GetRayCircle(0f, 0f, 1f, 0f, 5f, 0f, 1f);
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
            Joy.Core.Gamepad.Poll();
            int gamepadCount = Joy.Core.Gamepad.Count();
            bool gamepadConnected = Joy.Core.Gamepad.IsConnected(0);
            float gamepadAxis = Joy.Core.Gamepad.GetAxis(0, JoyGamepadSource.AxisLeftX);
            bool gamepadButton = Joy.Core.Gamepad.GetButton(0, JoyGamepadSource.ButtonSouth);
            bool gamepadOk = gamepadCount >= 0 &&
                             (gamepadConnected || (gamepadAxis == 0f && !gamepadButton));
            _gamepadDetail = "count=" + gamepadCount + " connected=" + gamepadConnected;

            // 定点向下取整现在走 C 层 Fixed.FloorToInt；必须同时覆盖正数与负数。
            int floorNeg = Joy.JMath.Fixed.FloorToInt(Joy.JMath.Fixed.FromFloat(-1.25f));
            int floorPos = Joy.JMath.Fixed.FloorToInt(Joy.JMath.Fixed.FromFloat(2.75f));
            bool floorOk = floorNeg == -2 && floorPos == 2;
            _floorDetail = floorNeg + "," + floorPos;

            return seedOk && hashOk && vec2Ok && textOk && outOk && utf8Ok && rayOk
                && gamepadOk && floorOk;
        }

        private sealed class FakeGamepadSource : IGamepadSource
        {
            public GamepadSnapshot P1;
            public GamepadSnapshot P2;
            public GamepadSnapshot Read(int index)
            {
                return index == 1 ? P2 : (index == 0 ? P1 : default);
            }
        }

        /* 本地双人：P2 必须独立读 index 1，权威端要同时写出 Conv 1/2 两组输入。 */
        private static bool CheckLocalCoopInput()
        {
            IGamepadSource previous = GamepadInput.Source;
            MatchSession net = null;
            try
            {
                var fake = new FakeGamepadSource
                {
                    P1 = new GamepadSnapshot { Connected = true, LeftX = 0.8f, South = true },
                    P2 = new GamepadSnapshot { Connected = true, LeftX = -0.8f, RightTrigger = 1f },
                };
                GamepadInput.Source = fake;
                GamepadSnapshot gp1 = GamepadInput.Read(0);
                GamepadSnapshot gp2 = GamepadInput.Read(1);
                bool indexOk = gp1.Connected && gp2.Connected && gp1.LeftX > 0f && gp2.LeftX < 0f;

                var state1 = new GameplayInputState();
                var state2 = new GameplayInputState();
                GamepadInputMapper.Apply(state1, gp1);
                GamepadInputMapper.Apply(state2, gp2);
                bool masksOk = (state1.Mask & Protocol.InputRight) != 0
                            && (state2.Mask & Protocol.InputLeft) != 0
                            && (state1.Mask & state2.Mask & Protocol.InputDirMask) == 0;

                fake.P2 = default;
                var idle = new GameplayInputState();
                GamepadInputMapper.Apply(idle, GamepadInput.Read(1));
                bool idleOk = idle.Mask == 0;

                net = new MatchSession(null, null,
                    NetModeConfig.ForMode((int)JoyGame.Scenes.GameModeKind.Single));
                net.LocalPlayerCount = 2;
                net.Tick(Protocol.InputRight, 0, Protocol.InputLeft, 0);
                FieldInfo field = typeof(MatchSession).GetField("_inputsBySlot",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                var inputs = field?.GetValue(net) as Dictionary<int, Protocol.PlayerInput>;
                bool netOk = inputs != null
                          && inputs.TryGetValue(net.LocalSlot, out Protocol.PlayerInput i1)
                          && inputs.TryGetValue(MatchSession.SecondSlot, out Protocol.PlayerInput i2)
                          && i1.Dir == Protocol.InputRight
                          && i2.Dir == Protocol.InputLeft;
                _coopDetail = "index=" + indexOk + " mask=" + masksOk + " idle=" + idleOk
                            + " net=" + netOk;
                return indexOk && masksOk && idleOk && netOk;
            }
            finally
            {
                net?.Dispose();
                GamepadInput.Source = previous;
            }
        }

        /* 本地双人出生点：P2 不得与 P1 完全重叠，碰撞盒也不能压在墙上。 */
        private static bool CheckCoopSpawn()
        {
            LevelMap map = LevelMap.Load(1);
            PlayScene.SecondPlayerSpawn(map, out long x, out long y);
            PlayScene.SecondPlayerSpawn(map, out long x2, out long y2);
            map.PlayerSpawn(out long cx, out long cy);
            long half = Joy.JMath.Fixed.FromFloat(0.4f);
            bool apart = x != cx - half || y != cy - half;
            bool deterministic = x == x2 && y == y2;
            bool free = true;
            if (map.Width > 1 && map.Height > 1)
            {
                var probe = new Player(-1, CharacterCatalog.Get(0), x + half, y + half);
                free = !probe.Blocked(map, x, y);
            }
            _spawnDetail = "map=" + map.Width + "x" + map.Height + " p2=" + x + "," + y
                         + " apart=" + apart + " free=" + free;
            return apart && deterministic && free;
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

        /* P4 前置检查：新链路 public 入口不能把 IntPtr / 裸句柄暴露给业务层。 */
        private static bool PublicApiHasNoRawPointers()
        {
            foreach (Type t in typeof(Joy.Diagnostics).Assembly.GetTypes())
            {
                if (t.Namespace == null || !t.Namespace.StartsWith("Joy", StringComparison.Ordinal)) continue;
                if (t.Namespace == "Joy.Internal") continue;
                /* 宿主互操作入口天然收/吐 IntPtr（lookup 函数指针、借用的原生句柄），
                 * 它们不属于脚本公开 API，不参与「无裸指针」约束。 */
                if (t == typeof(Joy.NativeFuncs)) continue;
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

        internal static void Run()
        {
            try
            {
                uint live0 = Joy.Diagnostics.LiveCount;
                uint dead0 = Joy.Diagnostics.DestroyCount;

                ulong ticks = Joy.Core.App.GetTicks();
                int cached = Joy.R2d.Text.CacheGetCount();

                CreateAndDrop(12345UL);
                uint liveAfter = Joy.Diagnostics.LiveCount;

                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();

                uint liveNow = Joy.Diagnostics.LiveCount;
                uint deadNow = Joy.Diagnostics.DestroyCount;

                bool realOk = CheckRealCalls();
                bool opaqueOk = PublicApiHasNoRawPointers();
                bool gamepadMapOk = CheckGamepadMapping();
                bool coopOk = CheckLocalCoopInput();
                bool spawnOk = CheckCoopSpawn();

                Passed = liveAfter == live0 + 1
                      && liveNow == live0
                      && deadNow == dead0 + 1
                      && realOk
                      && opaqueOk
                      && gamepadMapOk
                      && coopOk
                      && spawnOk;
                Detail = "ticks=" + ticks + " cache=" + cached
                       + " live=" + live0 + "->" + liveAfter + "->" + liveNow
                       + " destroyed=" + (deadNow - dead0)
                       + " real=" + realOk + " opaque=" + opaqueOk
                       + " vec2=" + _vec2Detail + " utf8=" + _utf8Detail
                       + " ray=" + _rayDetail + " gamepad=" + _gamepadDetail
                       + " floor=" + _floorDetail
                       + " map=" + gamepadMapOk + " coop=" + _coopDetail
                       + " spawn=" + _spawnDetail;
                Joy.Host.log("[api.cs] " + (Passed ? "PASS " : "FAIL ") + Detail);
            }
            catch (Exception ex)
            {
                Passed = false;
                Detail = ex.GetType().Name + ": " + ex.Message;
                Joy.Host.log("[api.cs] FAIL " + Detail);
            }
        }
    }
}
