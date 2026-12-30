using System;
using ProjectProxy2D.Smoke;
using ProjectProxy2D.Scenes;
using Env = Sloth.Core.Env;

namespace ProjectProxy2D
{
    /// <summary>
    /// 游戏生命周期入口，只提供普通 C# 方法。
    /// UCO / Android Mono 兼容由 SlothGame.SlothEntry（SlothEntry.cs）承担，
    /// 原生宿主不直接查这里的类型。
    /// 生命周期只有 OnInit / OnUpdate / OnShutdown 三个入口，
    /// 内部委托给 GameApp 的 Initialize / Update / Shutdown。
    /// </summary>
    public static class GameEntry
    {
        private static GameApp _app;

        // ---- 绑定初始化入口 ----

        public static void Bootstrap(IntPtr lookupFn)
        {
            Sloth.NativeFuncs.Initialize(lookupFn);
        }

        // ---- 游戏生命周期入口 ----

        public static void OnInit(int width, int height, int smokeFrames)
        {
            // 网络环境（WinSock）在 SDL 初始化之前启动；
            // 之后所有 sloth_sys_* socket（含局域网房间发现）都依赖它。
            Sloth.Sys.Socket.InitNetenv();

            // SDL 子系统必须显式初始化：窗口由托管侧经 Sloth.<域>.<类>.<方法> 创建。
            // SDL_Init 是引用计数的，Android 原生侧若已初始化过也可安全重复调用。
            if (!Sloth.Core.Env.Init())
            {
                Sloth.Host.log("[host] SDL init failed, SDL_VIDEODRIVER=" +
                             (GameEnv.Get("SDL_VIDEODRIVER") ?? "<unset>"));
            }

            // 设置页输入回归：只驱动 SettingsScene 的输入链路，不进入游戏流程。
            if (GameEnv.Get("PROXY2D_SETTINGS_SMOKE") == "1")
            {
                SettingsSmokeCheck.Run();
                return;
            }

            // 网络底层自检：只验 msgpack/协议/状态指纹/回环链路，不进入游戏流程。
            if (GameEnv.Get("PROXY2D_NET_SMOKE") == "1")
            {
                NetSmokeCheck.Run();
                return;
            }

            // 击退贴墙穿墙回归：纯逻辑定点模拟，不进入游戏流程。
            if (GameEnv.Get("PROXY2D_WALL_SMOKE") == "1")
            {
                WallSmokeCheck.Run();
                return;
            }

            _app = new GameApp(width, height, smokeFrames);
            if (smokeFrames > 0) BindingSmokeCheck.Run();
            _app.Initialize();
            Sloth.Host.log("[host] init " + width + "x" + height +
                         (smokeFrames > 0 ? " smoke=" + smokeFrames : ""));
        }

        public static void OnUpdate(float dt)
        {
            if (_app == null) return;
            _app.Update(dt);
        }

        public static void OnShutdown()
        {
            int frames = _app != null ? _app.Frame : 0;
            if (_app != null)
            {
                // 模板 game_scene 析构时才落盘 checksum 记录；这里先拆场景再关音频，
                // 保证退出/冒烟结束时 GameScene::Destroy → FrameSyncSession::Dispose 会执行。
                _app.Shutdown();
                _app = null;
            }
            Sloth.Host.log("[host] shutdown frames=" + frames);
            GameEnv.Shutdown();
            Sloth.Core.Gamepad.CloseAll();
            Sloth.Sys.Socket.ReleaseNetenv();
        }
    }

    /// <summary>
    /// 进程环境变量统一走 Sloth/SDL 的 env 接口（Sloth.Core.Env），
    /// 不再用 System.Environment。Bootstrap 注册完绑定后才允许调用。
    /// </summary>
    internal static class GameEnv
    {
        private static Env _env;

        /// <summary>读取 SDL 环境快照中的变量；未设置时返回 null，与 System.Environment 一致。</summary>
        public static string Get(string key)
        {
            if (_env == null) _env = Env.Create();
            return Env.Get(_env, key);
        }

        public static void Shutdown()
        {
            if (_env == null) return;
            Env.Destroy(_env);
            _env = null;
        }
    }
}
