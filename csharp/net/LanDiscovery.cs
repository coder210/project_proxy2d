using System;
using System.Collections.Generic;
using System.Text;

namespace ProjectProxy2D.Net
{
    /// <summary>模板 network/room_info.h 的 RoomInfo。</summary>
    internal sealed class RoomInfo
    {
        public string Ip = "";
        public int Port;
        public int Players;
        public int MaxPlayers = 8;
        public int MapId;
        public string Name = "";
        public long LastSeenMs;
    }

    /// <summary>
    /// 模板 network/lan_discovery.h 的 C# 移植：
    /// "JOYROOM|版本|游戏端口|人数|上限|地图|房间名" UDP 广播，
    /// 30001 端口监听，按 ip:port 去重，3500ms 未心跳则移除。
    ///
    /// 全部走 joy 的 sys_* socket（joy_sys_udp / bind / sendto / recvfrom /
    /// set_sock_* / closesocket），与模板同一套实现；不依赖 System.Net.Sockets。
    /// recvfrom 走 IDL 生成的 Sloth.Sys.Socket.Recvfrom（byteArrayOut），
    /// 返回的 Buf 已按实收长度裁剪。
    /// </summary>
    internal sealed class LanDiscovery
    {
        public const int BeaconPort = 30001;
        public const int BeaconMagic = 1;
        public const int BeaconIntervalMs = 1000;
        public const int ExpireMs = 3500;
        public const int RoomMaxPlayers = 8;

        /// <summary>JOY_MAX_BUFFER（1024）：joy_sys_recvfrom 的固定收包上限。</summary>
        private const int RecvBufferSize = 1024;
        /// <summary>JOY_MAX_IP（127）留一个结尾 NUL。</summary>
        private const ulong IpBufferSize = 128;

        private static readonly LanDiscovery _instance = new LanDiscovery();
        public static LanDiscovery Get() => _instance;

        private readonly List<RoomInfo> _rooms = new List<RoomInfo>();
        private long _listenFd = -1;
        private long _beaconFd = -1;
        private long _lastBeaconMs;
        private readonly RoomInfo _beaconRoom = new RoomInfo();

        public IReadOnlyList<RoomInfo> Rooms => _rooms;

        private LanDiscovery() { }

        public void Start() => StartListen();
        public void Stop() => StopListen();
        public void Update() => Tick();

        public bool StartListen()
        {
            if (_listenFd >= 0) return true;
            long fd = Sloth.Sys.Socket.Udp();
            if (fd < 0)
            {
                Sloth.Host.log("[lobby] listen failed: joy_sys_udp");
                return false;
            }
            Sloth.Sys.Socket.SetSockReuseaddr(fd);
            if (!Sloth.Sys.Socket.Bind(fd, "0.0.0.0", BeaconPort))
            {
                Sloth.Sys.Socket.Closesocket(fd);
                Sloth.Host.log("[lobby] listen failed: bind 0.0.0.0:" + BeaconPort);
                return false;
            }
            // 双保险：非阻塞 + 1ms 收超时。某些平台 ioctlsocket(FIONBIO) 失败时
            // 仍会阻塞，rcvtimeo 保证 recvfrom 一定会很快返回（与模板一致）。
            Sloth.Sys.Socket.SetSockAccpettimeo(fd, 1);
            Sloth.Sys.Socket.SetSockRcvtimeo(fd, 1);
            _listenFd = fd;
            return true;
        }

        public void StopListen()
        {
            if (_listenFd < 0) return;
            Sloth.Sys.Socket.Closesocket(_listenFd);
            _listenFd = -1;
        }

        public bool StartBeacon(string name, int gamePort, int mapId, int maxPlayers)
        {
            StopBeacon();
            long fd = Sloth.Sys.Socket.Udp();
            if (fd < 0)
            {
                Sloth.Host.log("[lobby] beacon failed: joy_sys_udp");
                return false;
            }
            // 非阻塞：广播 sendto 在部分系统/防火墙/无广播路由时会阻塞若干秒，
            // 放在游戏线程里会周期性卡顿（每秒一次）。
            Sloth.Sys.Socket.SetSockAccpettimeo(fd, 1);
            Sloth.Sys.Socket.SetSockBroadcast(fd);
            _beaconFd = fd;
            _beaconRoom.Port = gamePort;
            _beaconRoom.Players = 1;
            _beaconRoom.MaxPlayers = maxPlayers;
            _beaconRoom.MapId = mapId;
            _beaconRoom.Name = name ?? "";
            _lastBeaconMs = 0;
            return true;
        }

        public void SetBeaconPlayers(int n) => _beaconRoom.Players = n;

        public void StopBeacon()
        {
            if (_beaconFd < 0) return;
            Sloth.Sys.Socket.Closesocket(_beaconFd);
            _beaconFd = -1;
        }

        public bool BeaconActive => _beaconFd >= 0;
        public bool Listening => _listenFd >= 0;

        private void Tick()
        {
            long now = (long)Sloth.Core.App.GetTicks();

            if (_beaconFd >= 0 &&
                (_lastBeaconMs == 0 || now - _lastBeaconMs >= BeaconIntervalMs))
            {
                string msg = "JOYROOM|" + BeaconMagic + "|" + _beaconRoom.Port + "|" +
                             _beaconRoom.Players + "|" + _beaconRoom.MaxPlayers + "|" +
                             _beaconRoom.MapId + "|" + _beaconRoom.Name;
                int len = Encoding.UTF8.GetByteCount(msg);
                int sent = Sloth.Sys.Socket.Sendto(_beaconFd, msg, len, "255.255.255.255", BeaconPort);
                if (sent < 0) Sloth.Host.log("[lobby] beacon send failed");
                _lastBeaconMs = now;
            }

            if (_listenFd < 0) return;
            // 每帧最多处理 32 个包，避免一次涌入大量广播时长时间占用主线程
            for (int guard = 0; guard < 32; guard++)
            {
                // Ret 为实收字节数（<=0 表示没有更多包），Buf 已按长度裁剪。
                var packet = Sloth.Sys.Socket.Recvfrom(_listenFd, RecvBufferSize, IpBufferSize);
                if (packet.Ret <= 0) break;
                string text = Encoding.UTF8.GetString(packet.Buf, 0, packet.Ret).TrimEnd('\0');
                Merge(text, packet.Ip, now);
            }

            for (int i = _rooms.Count - 1; i >= 0; i--)
            {
                if (now - _rooms[i].LastSeenMs > ExpireMs) _rooms.RemoveAt(i);
            }
        }

        private void Merge(string text, string ip, long now)
        {
            string[] parts = text.Split('|');
            if (parts.Length < 6) return;
            if (!int.TryParse(parts[1], out int ver) || ver != BeaconMagic) return;
            if (!int.TryParse(parts[2], out int port) || port <= 0) return;
            int.TryParse(parts[3], out int players);
            int.TryParse(parts[4], out int maxPlayers);
            int.TryParse(parts[5], out int mapId);
            string name = parts.Length > 6 ? parts[6] : "";

            for (int i = 0; i < _rooms.Count; i++)
            {
                RoomInfo r = _rooms[i];
                if (r.Ip == ip && r.Port == port)
                {
                    r.Players = players;
                    r.MaxPlayers = maxPlayers;
                    r.MapId = mapId;
                    r.Name = name;
                    r.LastSeenMs = now;
                    return;
                }
            }
            _rooms.Add(new RoomInfo
            {
                Ip = ip,
                Port = port,
                Players = players,
                MaxPlayers = maxPlayers,
                MapId = mapId,
                Name = name,
                LastSeenMs = now,
            });
        }
    }
}
