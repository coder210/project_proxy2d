using System;
using System.Globalization;
using System.IO;
using ProjectProxy2D.Render;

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
                using (var w = new StreamWriter(FilePath, false))
                {
                    w.Write("server_ip=" + ServerIp + "\n");
                    w.Write("server_port=" + ServerPort.ToString(CultureInfo.InvariantCulture) + "\n");
                    w.Write("bgm_volume=" + BgmVolume.ToString("0.000000", CultureInfo.InvariantCulture) + "\n");
                    w.Write("sfx_volume=" + SfxVolume.ToString("0.000000", CultureInfo.InvariantCulture) + "\n");
                    w.Write("show_collision=" + (ShowCollision ? 1 : 0) + "\n");
                }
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
                if (!File.Exists(FilePath)) return;
                foreach (string raw in File.ReadAllLines(FilePath))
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
