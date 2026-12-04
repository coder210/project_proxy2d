using System;
using System.IO;

namespace JoyGame.Runtime
{
    /// <summary>
    /// 数据文件根目录：桌面 CWD 就是仓库根，直接返回相对路径；
    /// Android 的 APK assets 不是文件系统目录，宿主启动时把 levels/ 与 data/
    /// 解到内部存储并设置 JOY_DATA_DIR（见 clr_host.cpp 的 setup_clr_dirs）。
    /// </summary>
    internal static class AssetPaths
    {
        private static readonly string Root =
            Environment.GetEnvironmentVariable("JOY_DATA_DIR") ?? string.Empty;

        /// <summary>把 "levels/level1.tmj" 这类仓库内相对路径解析成 System.IO 可读的路径。</summary>
        public static string Resolve(string relative)
        {
            return Root.Length == 0 ? relative : Path.Combine(Root, relative);
        }
    }
}
