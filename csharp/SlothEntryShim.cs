using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SlothGame
{
    /// <summary>
    /// SlothLite 宿主在 sloth_cs_entry.h 里写死了程序集名 SlothGame、
    /// 入口类 SlothGame.SlothEntry（Android 走 *Mono 别名）。
    /// 本工程的玩法实现在 ProjectProxy2D.GameEntry，这里只做入口转发，
    /// 让源码命名与宿主写死的 SlothGame.SlothEntry 解耦。
    /// UCO 方法不能直接调用托管方法，统一转给 GameEntry 的 *Mono 别名。
    /// </summary>
    public static class SlothEntry
    {
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static void Bootstrap(IntPtr lookupFn) => ProjectProxy2D.GameEntry.BootstrapMono(lookupFn);

        public static void BootstrapMono(IntPtr lookupFn) => ProjectProxy2D.GameEntry.BootstrapMono(lookupFn);

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static void OnInit(int width, int height, int smokeFrames) =>
            ProjectProxy2D.GameEntry.OnInitMono(width, height, smokeFrames);

        public static void OnInitMono(int width, int height, int smokeFrames) =>
            ProjectProxy2D.GameEntry.OnInitMono(width, height, smokeFrames);

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static void OnUpdate(float dt) => ProjectProxy2D.GameEntry.OnUpdateMono(dt);

        public static void OnUpdateMono(float dt) => ProjectProxy2D.GameEntry.OnUpdateMono(dt);

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static void OnShutdown() => ProjectProxy2D.GameEntry.OnShutdownMono();

        public static void OnShutdownMono() => ProjectProxy2D.GameEntry.OnShutdownMono();
    }
}
