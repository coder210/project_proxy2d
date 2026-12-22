using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SlothGame
{
    /// <summary>
    /// SlothLite 宿主在 sloth_cs_entry.h 里写死了程序集名 SlothGame、
    /// 入口类 SlothGame.SlothEntry（Android 走 *Mono 别名）。
    /// 本工程的玩法实现仍在 JoyGame.JoyEntry，这里只做入口转发，
    /// 避免把整个游戏命名空间改名。
    /// UCO 方法不能直接调用托管方法，统一转给 JoyEntry 的 *Mono 别名。
    /// </summary>
    public static class SlothEntry
    {
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static void Bootstrap(IntPtr lookupFn) => JoyGame.JoyEntry.BootstrapMono(lookupFn);

        public static void BootstrapMono(IntPtr lookupFn) => JoyGame.JoyEntry.BootstrapMono(lookupFn);

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static void OnInit(int width, int height, int smokeFrames) =>
            JoyGame.JoyEntry.OnInitMono(width, height, smokeFrames);

        public static void OnInitMono(int width, int height, int smokeFrames) =>
            JoyGame.JoyEntry.OnInitMono(width, height, smokeFrames);

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static void OnUpdate(float dt) => JoyGame.JoyEntry.OnUpdateMono(dt);

        public static void OnUpdateMono(float dt) => JoyGame.JoyEntry.OnUpdateMono(dt);

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        public static void OnShutdown() => JoyGame.JoyEntry.OnShutdownMono();

        public static void OnShutdownMono() => JoyGame.JoyEntry.OnShutdownMono();
    }
}
