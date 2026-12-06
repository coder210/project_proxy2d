namespace JoyGame.Net
{
    /// <summary>传输角色：决定建链方式与收发/转发行为（模板 game_scene_common.h 的 Transport）。</summary>
    public enum NetTransport
    {
        None = 0,
        Server = 1,
        Client = 2,
    }

    /// <summary>服务器地址（模板 settings.server_ip / server_port）。</summary>
    public sealed class NetConfig
    {
        public string ServerIp = "192.168.2.28";
        public int ServerPort = 30000;
    }

    /// <summary>
    /// 运行模式的能力配置（纯数据，移植模板 kModeConfigs）：
    /// 4 种模式是 authoritative / localPlayer / transport / verifyChecksum 的开关组合。
    /// 索引与 JoyGame.Scenes.GameModeKind（Single=0, Host=1, Client=2, Server=3）一致。
    /// </summary>
    public sealed class NetModeConfig
    {
        public bool Authoritative;
        public bool LocalPlayer;
        public NetTransport Transport;
        public bool VerifyChecksum;
        public bool DrawCollisionDebug;
        /// <summary>
        /// 本地玩家阵亡是否判负。只有单机成立：联机是多人共享一局，
        /// 单个角色死亡只进入重生倒计时（模板 player_death_system），不能结束整局。
        /// </summary>
        public bool EndOnLocalDeath;
        public string LogTag;

        private static readonly NetModeConfig[] s_table =
        {
            // MODE_SINGLE
            new NetModeConfig
            {
                Authoritative = true, LocalPlayer = true, Transport = NetTransport.None,
                VerifyChecksum = true, DrawCollisionDebug = false, EndOnLocalDeath = true,
                LogTag = "checksum_log.txt",
            },
            // MODE_HOST
            new NetModeConfig
            {
                Authoritative = true, LocalPlayer = true, Transport = NetTransport.Server,
                VerifyChecksum = false, DrawCollisionDebug = false, EndOnLocalDeath = false,
                LogTag = "checksum_log_server.txt",
            },
            // MODE_CLIENT
            new NetModeConfig
            {
                Authoritative = false, LocalPlayer = true, Transport = NetTransport.Client,
                VerifyChecksum = true, DrawCollisionDebug = false, EndOnLocalDeath = false,
                LogTag = "checksum_log.txt",
            },
            // MODE_SERVER
            new NetModeConfig
            {
                Authoritative = true, LocalPlayer = false, Transport = NetTransport.Server,
                VerifyChecksum = false, DrawCollisionDebug = false, EndOnLocalDeath = false,
                LogTag = "checksum_log_server.txt",
            },
        };

        /// <summary>按模式编号（0..3）取配置；越界回落到单机。</summary>
        public static NetModeConfig ForMode(int mode)
        {
            if (mode < 0 || mode >= s_table.Length) return s_table[0];
            return s_table[mode];
        }
    }
}
