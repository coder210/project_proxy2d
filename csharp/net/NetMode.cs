namespace ProjectProxy2D.Net
{
    /// <summary>传输角色：决定建链方式与收发/转发行为（模板 game_scene_common.h 的 Transport）。</summary>
    public enum NetTransport
    {
        None = 0,
        Server = 1,
        Client = 2,
    }

    /// <summary>
    /// 运行模式的能力配置（纯数据，移植模板 kModeConfigs）：
    /// 4 种模式是 authoritative / localPlayer / transport / verifyChecksum 的开关组合。
    /// 索引与 ProjectProxy2D.Scenes.GameModeKind（Single=0, Host=1, Client=2, Server=3）一致。
    /// </summary>
    public sealed class NetModeConfig
    {
        /// <summary>是否权威端：自己打包广播命令帧并每帧模拟；非权威端（客户端）必须收到命令帧才锁步模拟。</summary>
        public bool Authoritative;
        /// <summary>本机是否有真人玩家：决定是否建本地玩家实体、输入状态、暂停层与触屏操作层。</summary>
        public bool LocalPlayer;
        /// <summary>传输角色：None 单机不建链 / Server 建 WebSocket 服务端 / Client 连服务端。</summary>
        public NetTransport Transport;
        /// <summary>
        /// 客户端是否做帧同步校验：ApplyFrame 前用同一公式重算世界指纹并与权威端下发的 checksum 比对，
        /// 不一致只打 [CHECKSUM] MISMATCH 日志。权威端恒为 false（它负责算 checksum）。
        /// </summary>
        public bool VerifyChecksum;
        /// <summary>
        /// 本地玩家阵亡是否判负。只有单机成立：联机是多人共享一局，
        /// 单个角色死亡只进入重生倒计时（模板 player_death_system），不能结束整局。
        /// </summary>
        public bool EndOnLocalDeath;
        /// <summary>checksum 落盘文件名：退出时写出本局帧指纹与实际输入，也用于启动日志。</summary>
        public string LogTag;

        private static readonly NetModeConfig[] s_table =
        {
            // MODE_SINGLE
            new NetModeConfig
            {
                Authoritative = true, LocalPlayer = true, Transport = NetTransport.None,
                VerifyChecksum = true, EndOnLocalDeath = true,
                LogTag = "checksum_log.txt",
            },
            // MODE_HOST
            new NetModeConfig
            {
                Authoritative = true, LocalPlayer = true, Transport = NetTransport.Server,
                VerifyChecksum = false, EndOnLocalDeath = false,
                LogTag = "checksum_log_server.txt",
            },
            // MODE_CLIENT
            new NetModeConfig
            {
                Authoritative = false, LocalPlayer = true, Transport = NetTransport.Client,
                VerifyChecksum = true, EndOnLocalDeath = false,
                LogTag = "checksum_log.txt",
            },
            // MODE_SERVER
            new NetModeConfig
            {
                Authoritative = true, LocalPlayer = false, Transport = NetTransport.Server,
                VerifyChecksum = false, EndOnLocalDeath = false,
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
