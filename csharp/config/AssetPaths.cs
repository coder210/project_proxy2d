using System.IO;
using System.Text;

namespace ProjectProxy2D.Config
{
    /// <summary>
    /// 文件访问统一入口（全部走引擎 SDL IO，不经 System.IO）：
    /// - 只读资源（data/*.json、levels/*.tmj、tilesheet.png、图标/贴图）：直接传相对路径，
    ///   SDL 在桌面读 CWD、在 Android 经 AAssetManager 读 APK assets，两端一致，无需解包。
    /// - 可写用户数据（settings.cfg、bindings.cfg、checksum_log*.txt）：用 Resolve 取可写路径，
    ///   Android 落到 JOY_DATA_DIR（SDL_GetPrefPath 内部存储），桌面保持相对路径。
    /// </summary>
    internal static class AssetPaths
    {
        private static readonly string Root =
            GameEnv.Get("JOY_DATA_DIR") ?? string.Empty;

        /// <summary>把相对路径解析成可写路径（只读资源不需要调用本方法，直接传相对路径即可）。</summary>
        public static string Resolve(string relative)
        {
            return Root.Length == 0 ? relative : Path.Combine(Root, relative);
        }

        /// <summary>
        /// tilemap 渲染器的资源前缀。.tmj 里 tileset 图片写的是 "../tilesheet.png"，
        /// joy 渲染器会先把路径清洗成 "tilesheet.png" 再拼这个前缀，然后走 SDL_LoadFile；
        /// 安卓上 SDL IO 直接读 APK assets（桌面读 CWD），因此前缀恒为空，
        /// 不再依赖 clr_host.cpp 把只读资源解包到 JOY_DATA_DIR。
        /// </summary>
        public static string TileBase => string.Empty;

        /// <summary>文件是否存在（走 SDL_IOFromFile）。</summary>
        public static bool Exists(string path) => Sloth.Core.Utils.CheckFile(path);

        /// <summary>读取 UTF-8 文本文件；缺失返回空串（走 SDL_LoadFile）。</summary>
        public static string ReadText(string path)
        {
            byte[] bytes = Sloth.Core.Utils.ReadFile(path);
            return bytes != null && bytes.Length > 0 ? Encoding.UTF8.GetString(bytes) : string.Empty;
        }

        /// <summary>按行读取 UTF-8 文本文件；缺失返回空数组。</summary>
        public static string[] ReadLines(string path)
        {
            string text = ReadText(path);
            if (text.Length == 0) return new string[0];
            return text.Replace("\r\n", "\n").Split('\n');
        }

        /// <summary>覆盖写 UTF-8 文本文件（走 SDL_IOFromFile "w"）。</summary>
        public static void WriteText(string path, string text)
        {
            Sloth.Core.Utils.WriteFile(path, text ?? string.Empty);
        }
    }
}
