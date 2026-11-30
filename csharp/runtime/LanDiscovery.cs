using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace JoyGame.Runtime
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
    /// </summary>
    internal sealed class LanDiscovery
    {
        public const int BeaconPort = 30001;
        public const int BeaconMagic = 1;
        public const int BeaconIntervalMs = 1000;
        public const int ExpireMs = 3500;
        public const int RoomMaxPlayers = 8;

        private static readonly LanDiscovery _instance = new LanDiscovery();
        public static LanDiscovery Get() => _instance;

        private readonly List<RoomInfo> _rooms = new List<RoomInfo>();
        private UdpClient _listen;
        private UdpClient _beacon;
        private long _lastBeaconMs;
        private readonly RoomInfo _beaconRoom = new RoomInfo();

        public IReadOnlyList<RoomInfo> Rooms => _rooms;

        private LanDiscovery() { }

        public void Start() => StartListen();
        public void Stop() => StopListen();
        public void Update() => Tick();

        public bool StartListen()
        {
            if (_listen != null) return true;
            try
            {
                _listen = new UdpClient();
                _listen.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                _listen.Client.Bind(new IPEndPoint(IPAddress.Any, BeaconPort));
                _listen.Client.ReceiveTimeout = 1;
                return true;
            }
            catch (Exception ex)
            {
                Joy.Host.log("[lobby] listen failed: " + ex.Message);
                StopListen();
                return false;
            }
        }

        public void StopListen()
        {
            if (_listen == null) return;
            try { _listen.Close(); } catch (Exception) { }
            _listen = null;
        }

        public bool StartBeacon(string name, int gamePort, int mapId, int maxPlayers)
        {
            StopBeacon();
            try
            {
                _beacon = new UdpClient();
                _beacon.EnableBroadcast = true;
                _beaconRoom.Port = gamePort;
                _beaconRoom.Players = 1;
                _beaconRoom.MaxPlayers = maxPlayers;
                _beaconRoom.MapId = mapId;
                _beaconRoom.Name = name ?? "";
                _lastBeaconMs = 0;
                return true;
            }
            catch (Exception ex)
            {
                Joy.Host.log("[lobby] beacon failed: " + ex.Message);
                StopBeacon();
                return false;
            }
        }

        public void SetBeaconPlayers(int n) => _beaconRoom.Players = n;

        public void StopBeacon()
        {
            if (_beacon == null) return;
            try { _beacon.Close(); } catch (Exception) { }
            _beacon = null;
        }

        public bool BeaconActive => _beacon != null;
        public bool Listening => _listen != null;

        private void Tick()
        {
            long now = Environment.TickCount64;

            if (_beacon != null &&
                (_lastBeaconMs == 0 || now - _lastBeaconMs >= BeaconIntervalMs))
            {
                string msg = "JOYROOM|" + BeaconMagic + "|" + _beaconRoom.Port + "|" +
                             _beaconRoom.Players + "|" + _beaconRoom.MaxPlayers + "|" +
                             _beaconRoom.MapId + "|" + _beaconRoom.Name;
                byte[] data = Encoding.UTF8.GetBytes(msg);
                try
                {
                    _beacon.Send(data, data.Length,
                        new IPEndPoint(IPAddress.Broadcast, BeaconPort));
                }
                catch (Exception ex)
                {
                    Joy.Host.log("[lobby] beacon send failed: " + ex.Message);
                }
                _lastBeaconMs = now;
            }

            if (_listen == null) return;
            for (int guard = 0; guard < 32; guard++)
            {
                if (_listen.Available <= 0) break;
                try
                {
                    var from = new IPEndPoint(IPAddress.Any, 0);
                    byte[] data = _listen.Receive(ref from);
                    string text = Encoding.UTF8.GetString(data).TrimEnd('\0');
                    Merge(text, from.Address.ToString(), now);
                }
                catch (SocketException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Joy.Host.log("[lobby] recv failed: " + ex.Message);
                    break;
                }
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
