using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ProjectProxy2D.Smoke;
using ProjectProxy2D.Scenes;
using Env = Sloth.Core.Env;

namespace ProjectProxy2D
{
    /// <summary>
    /// native 宿主与 C# 之间的唯一入口边界。
    ///
    /// 桌面：hostfxr 通过 load_assembly_and_get_function_pointer 取 UCO 方法指针；
    /// Android：mono_runtime_invoke 不能调 UCO，取 Mono 后缀别名。
    /// native 侧只认 OnInit/OnUpdate/OnShutdown；脚本侧生命周期统一走
    /// Initialize/Update/Shutdown（GameApp 上的方法同名），这里只有一份实现。
    /// </summary>
    public static class GameEntry
    {
        private static GameApp _app;

        // ---- 绑定初始化入口 ----

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static void Bootstrap(IntPtr lookupFn)
        {
            BootstrapMono(lookupFn);
        }

        public static void BootstrapMono(IntPtr lookupFn)
        {
            Sloth.NativeFuncs.Initialize(lookupFn);
        }

        // ---- 游戏生命周期入口 ----

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static void OnInit(int width, int height, int smokeFrames)
        {
            Initialize(width, height, smokeFrames);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static void OnUpdate(float dt)
        {
            Update(dt);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static void OnShutdown()
        {
            Shutdown();
        }

        // ---- 共享生命周期实现（脚本侧统一叫 Initialize / Update / Shutdown） ----

        public static void Initialize(int width, int height, int smokeFrames)
        {
            // 网络环境（WinSock）与模板 game.cpp 一致，在 SDL 初始化之前启动；
            // 之后所有 joy_sys_* socket（含局域网房间发现）都依赖它。
            Sloth.Sys.Socket.InitNetenv();

            // SDL 子系统必须显式初始化：窗口由托管侧经 Sloth.<域>.<类>.<方法> 创建。
            // SDL_Init 是引用计数的，Android 原生侧若已初始化过也可安全重复调用。
            if (!Sloth.Core.Env.Init())
            {
                Sloth.Host.log("[host] SDL init failed, SDL_VIDEODRIVER=" +
                             (Environment.GetEnvironmentVariable("SDL_VIDEODRIVER") ?? "<unset>"));
            }

            // 设置页输入回归：只驱动 SettingsScene 的输入链路，不进入游戏流程。
            if (Environment.GetEnvironmentVariable("PROXY2D_SETTINGS_SMOKE") == "1")
            {
                SettingsSmokeCheck.Run();
                return;
            }

            // 网络底层自检：只验 msgpack/协议/状态指纹/回环链路，不进入游戏流程。
            if (Environment.GetEnvironmentVariable("PROXY2D_NET_SMOKE") == "1")
            {
                NetSmokeCheck.Run();
                return;
            }

            _app = new GameApp(width, height, smokeFrames);
            if (smokeFrames > 0) BindingSmokeCheck.Run();
            _app.Initialize();
            Sloth.Host.log("[host] init " + width + "x" + height +
                         (smokeFrames > 0 ? " smoke=" + smokeFrames : ""));
        }

        public static void Update(float dt)
        {
            if (_app == null) return;
            _app.Update(dt);
        }

        public static void Shutdown()
        {
            int frames = _app != null ? _app.Frame : 0;
            if (_app != null)
            {
                // 模板 game_scene 析构时才落盘 checksum 记录；这里先拆场景再关音频，
                // 保证退出/冒烟结束时 PlayScene::Destroy → MatchSession::Dispose 会执行。
                _app.Shutdown();
                _app = null;
            }
            Sloth.Host.log("[host] shutdown frames=" + frames);
            Sloth.Core.Gamepad.CloseAll();
            Sloth.Sys.Socket.ReleaseNetenv();
        }

        // ---- Android Mono 入口兼容别名：原生侧按 "OnInitMono" 等名字查找 ----

        public static void OnInitMono(int width, int height, int smokeFrames)
        {
            Initialize(width, height, smokeFrames);
        }

        public static void OnUpdateMono(float dt)
        {
            Update(dt);
        }

        public static void OnShutdownMono()
        {
            Shutdown();
        }
    }
}
