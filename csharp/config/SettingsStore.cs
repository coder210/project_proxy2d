using System;
using System.Globalization;
using System.Text;

namespace ProjectProxy2D.Config
{
    /// <summary>
    /// 用户设置（照抄 joy_topdown_template/settings.h + settings.cpp）：
    /// server_ip / server_port / bgm_volume / sfx_volume / show_collision 持久化到 settings.cfg；
    /// Fullscreen 只作为运行时临时开关，不落盘。
    /// </summary>
    internal sealed class SettingsStore
    {
        public const string FileName = "settings.cfg";

        /// <summary>Android 的可写目录由宿主用 JOY_DATA_DIR 指定（CWD 通常是只读的 /）。</summary>
        private static string FilePath => AssetPaths.Resolve(FileName);

        public string ServerIp = "192.168.2.28";
        public int ServerPort = 30000;
        public float BgmVolume = 0.5f;
        public float SfxVolume = 1.0f;
        /// <summary>全屏只作为当前进程内的临时状态，不写 settings.cfg。</summary>
        public bool Fullscreen = false;
        public bool ShowCollision = false;

        public void Save()
        {
            try
            {
                var sb = new StringBuilder();
                sb.Append("server_ip=").Append(ServerIp).Append('\n');
                sb.Append("server_port=").Append(ServerPort.ToString(CultureInfo.InvariantCulture)).Append('\n');
                sb.Append("bgm_volume=").Append(BgmVolume.ToString("0.000000", CultureInfo.InvariantCulture)).Append('\n');
                sb.Append("sfx_volume=").Append(SfxVolume.ToString("0.000000", CultureInfo.InvariantCulture)).Append('\n');
                sb.Append("show_collision=").Append(ShowCollision ? 1 : 0).Append('\n');
                AssetPaths.WriteText(FilePath, sb.ToString());
            }
            catch (Exception ex)
            {
                Sloth.Host.log("[settings] save failed: " + ex.Message);
            }
        }

        public void Load()
        {
            try
            {
                if (!AssetPaths.Exists(FilePath)) return;
                foreach (string raw in AssetPaths.ReadLines(FilePath))
                {
                    int eq = raw.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = raw.Substring(0, eq).Trim();
                    string value = raw.Substring(eq + 1).Trim();
                    switch (key)
                    {
                        case "server_ip":
                            if (value.Length > 0) ServerIp = value;
                            break;
                        case "server_port":
                            // 端口必须落在合法范围；旧配置里可能残留拼接多位的脏值（如 300002222），
                            // 否则房间广播会带着非法端口，其他客户端无法连接。
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int port) &&
                                port > 0 && port <= 65535)
                                ServerPort = port;
                            break;
                        case "bgm_volume":
                            if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float bgm))
                                BgmVolume = bgm;
                            break;
                        case "sfx_volume":
                            if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float sfx))
                                SfxVolume = sfx;
                            break;
                        case "show_collision":
                            ShowCollision = value != "0";
                            break;
                    }
                }
            }
            catch (Exception ex)
            {
                Sloth.Host.log("[settings] load failed: " + ex.Message);
            }
        }
    }
}
