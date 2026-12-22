using System;
using System.IO;

namespace ProjectProxy2D.Render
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

        /// <summary>
        /// tilemap 渲染器的资源前缀。.tmj 里 tileset 图片写的是 "../tilesheet.png"，
        /// joy 渲染器会先把路径清洗成 "tilesheet.png" 再直接拼这个前缀（不做分隔符处理）。
        /// 资源根的相对布局在两端一致：桌面是 exe 同目录、Android 是解包目录，
        /// 代码里的路径都不带 "assets/" 前缀，因此桌面直接用空串（Root 为空）。
        /// </summary>
        public static string TileBase => Root;
    }
}
