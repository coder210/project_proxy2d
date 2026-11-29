using System;
using System.Globalization;
using System.IO;

namespace JoyGame.Runtime
{
    /// <summary>
    /// 用户设置（照抄 joy_topdown_template/settings.h + settings.cpp）：
    /// 六个字段 + key=value 文本持久化到 settings.cfg，默认值与模板一致。
    /// 设置页每帧 sync，变化即写盘；启动时加载，全屏在窗口创建后应用。
    /// </summary>
    internal sealed class SettingsStore
    {
        public const string FileName = "settings.cfg";

        public string ServerIp = "192.168.2.28";
        public int ServerPort = 30000;
        public float BgmVolume = 0.5f;
        public float SfxVolume = 1.0f;
        public bool Fullscreen = false;
        public bool ShowCollision = false;

        public void Save()
        {
            try
            {
                using (var w = new StreamWriter(FileName, false))
                {
                    w.Write("server_ip=" + ServerIp + "\n");
                    w.Write("server_port=" + ServerPort.ToString(CultureInfo.InvariantCulture) + "\n");
                    w.Write("bgm_volume=" + BgmVolume.ToString("0.000000", CultureInfo.InvariantCulture) + "\n");
                    w.Write("sfx_volume=" + SfxVolume.ToString("0.000000", CultureInfo.InvariantCulture) + "\n");
                    w.Write("fullscreen=" + (Fullscreen ? 1 : 0) + "\n");
                    w.Write("show_collision=" + (ShowCollision ? 1 : 0) + "\n");
                }
            }
            catch (Exception ex)
            {
                Joy.Host.log("[settings] save failed: " + ex.Message);
            }
        }

        public void Load()
        {
            try
            {
                if (!File.Exists(FileName)) return;
                foreach (string raw in File.ReadAllLines(FileName))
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
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int port))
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
                        case "fullscreen":
                            Fullscreen = value != "0";
                            break;
                        case "show_collision":
                            ShowCollision = value != "0";
                            break;
                    }
                }
            }
            catch (Exception ex)
            {
                Joy.Host.log("[settings] load failed: " + ex.Message);
            }
        }
    }
}
