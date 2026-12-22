using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SlothGame
{
    /// <summary>
    /// SlothLite 宿主在 sloth_cs_entry.h 里写死了程序集名 SlothGame、
    /// 入口类 SlothGame.SlothEntry（Android 走 *Mono 别名）。
    /// 本工程的玩法实现在 ProjectProxy2D.GameEntry，且只提供普通 C# 方法；
    /// UCO / Mono 兼容全部收敛在本 shim，业务侧不再需要 *Mono 别名。
    /// </summary>
    public static class SlothEntry
    {
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static void Bootstrap(IntPtr lookupFn) => ProjectProxy2D.GameEntry.Bootstrap(lookupFn);

        public static void BootstrapMono(IntPtr lookupFn) => ProjectProxy2D.GameEntry.Bootstrap(lookupFn);

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static void OnInit(int width, int height, int smokeFrames) =>
            ProjectProxy2D.GameEntry.OnInit(width, height, smokeFrames);

        public static void OnInitMono(int width, int height, int smokeFrames) =>
            ProjectProxy2D.GameEntry.OnInit(width, height, smokeFrames);

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static void OnUpdate(float dt) => ProjectProxy2D.GameEntry.OnUpdate(dt);

        public static void OnUpdateMono(float dt) => ProjectProxy2D.GameEntry.OnUpdate(dt);

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static void OnShutdown() => ProjectProxy2D.GameEntry.OnShutdown();

        public static void OnShutdownMono() => ProjectProxy2D.GameEntry.OnShutdown();
    }
}
