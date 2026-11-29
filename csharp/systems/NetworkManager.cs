using System;
using System.Collections.Generic;
using JoyGame.Components;
using JoyGame.Config;
using JoyGame.Net;
using JoyGame.Runtime;

namespace JoyGame.Systems
{
    /// <summary>服务端连接（照抄 components/connection_component.h 的用到的字段）。</summary>
    internal sealed class ConnectionComponent
    {
        public int Conv;
        public bool IsLoaded;      // 是否已完成初始加载
        public int FrameId;        // 客户端最后已接收的帧号
    }

    /// <summary>客户端本地保存的快照坐标（模板 net_session.snapshots）。</summary>
    internal struct SnapshotPoint
    {
        public long X;
        public long Y;
    }

    /// <summary>
    /// 帧同步会话数据（照抄 components/net_session_component.h 的字段）：
    /// 待发送的 join/leave/input、命令帧缓存、世界快照缓存、校验记录。
    /// </summary>
    internal sealed class NetSession
    {
        public int LocalConv;
        public readonly List<Protocol.PlayerJoin> PlayerJoins = new List<Protocol.PlayerJoin>();
        public readonly List<Protocol.PlayerLeave> PlayerLeaves = new List<Protocol.PlayerLeave>();
        public readonly List<Protocol.PlayerInput> PlayerInputs = new List<Protocol.PlayerInput>();
        public readonly Dictionary<int, byte[]> Commands = new Dictionary<int, byte[]>();
        public readonly SortedDictionary<int, byte[]> WorldSnapshots = new SortedDictionary<int, byte[]>();
        public readonly List<ChecksumRecord> ChecksumRecords = new List<ChecksumRecord>();

        /// <summary>客户端加载时保存的快照：frame → (entity id → position)。</summary>
        public readonly Dictionary<int, Dictionary<int, SnapshotPoint>> Snapshots =
            new Dictionary<int, Dictionary<int, SnapshotPoint>>();

        public int NumEntities;
        public readonly Protocol.Entity[] Entities = new Protocol.Entity[512];
    }

    /// <summary>
    /// 网络收发与帧同步辅助（逐条移植 network/network_manager.cpp）。
    /// 方法名、调用顺序、缓冲上限（命令/快照各 300 帧）、GetTargetFrameId 追赶策略
    /// 都与模板一致；差异只有"本项目的实体/关卡不适用的部分"（地图出生点、AI 组件恢复等）。
    /// </summary>
    internal sealed class NetworkManager : IDisposable
    {
        private const int MaxHistory = 300;
        private const int MaxEntities = 512;
        private const int MaxJoins = 32;
        private const int MaxLeaves = 32;
        private const int MaxInputs = 64;

        private readonly PlayState _s;
        private readonly NetModeConfig _cfg;

        private NetServer _server;
        private NetClient _client;
        private readonly List<ConnectionComponent> _connections = new List<ConnectionComponent>();

        public NetworkManager(PlayState s)
        {
            _s = s;
            _cfg = s.App.ModeConfig;
        }

        // ============================================================
        // 建链
        // ============================================================

        public void Start()
        {
            if (_cfg.Transport == NetTransport.Server)
            {
                // 模板：房主/服务端 netserver_create；本站用 WebSocket（与 --net-smoke 同一条链路）
                _server = NetFactory.CreateServer(NetServerType.WebSocket, "0.0.0.0", _s.App.Net.ServerPort);
                Joy.Host.log(_server != null
                    ? "[net] server listening on " + _s.App.Net.ServerPort
                    : "[net] server create FAILED on " + _s.App.Net.ServerPort);
            }
            else if (_cfg.Transport == NetTransport.Client)
            {
                _client = NetFactory.CreateClient(NetClientType.WebSocket, _s.App.Net.ServerIp, _s.App.Net.ServerPort);
                Joy.Host.log(_client != null
                    ? "[net] client connecting to " + _s.App.Net.ServerIp + ":" + _s.App.Net.ServerPort
                    : "[net] client create FAILED");
            }
        }

        public void Dispose()
        {
            _client?.Dispose();
            _server?.Dispose();
            _client = null;
            _server = null;
            _connections.Clear();
            _s.Runtime.CommandQueue.Clear();
            _s.Session.Commands.Clear();
            _s.Session.WorldSnapshots.Clear();
            _s.Session.PlayerJoins.Clear();
            _s.Session.PlayerLeaves.Clear();
            _s.Session.PlayerInputs.Clear();
        }

        // ============================================================
        // networkUpdate()：每渲染帧一次
        // ============================================================

        public void NetworkUpdate()
        {
            if (_cfg.Transport == NetTransport.Server)
            {
                ServerTick();
            }
            else if (_cfg.Transport == NetTransport.Client && _client != null)
            {
                _client.Update();
                ClientReceive();
            }
        }

        // ============================================================
        // 客户端：收 loading / 命令帧，上报输入
        // ============================================================

        private void ClientReceive()
        {
            while (_client.Poll(out NetEvent ev))
            {
                if (ev.Type == NetEventType.Connected)
                {
                    // 连上先要 loading（模板 HandleLoading 由服务端回快照）
                    _client.Send(Protocol.PackC2S(Protocol.CmdLoading, 0, 0, 0, 0));
                }
                else if (ev.Type == NetEventType.Disconnected)
                {
                    Joy.Host.log("[net] disconnected=" + ev.Conv);
                }
                else if (ev.Type == NetEventType.Message && ev.Data != null)
                {
                    if (IsLoadingMessage(ev.Data))
                    {
                        var entities = new List<Protocol.Entity>();
                        int ec = Protocol.UnpackLoading(ev.Data, out int conv, out int frameId, out int eid,
                                                        out int seed, out long randomState, entities, MaxEntities);
                        if (ec >= 0) HandleLoading(conv, frameId, eid, entities, seed, randomState);
                    }
                    else
                    {
                        _s.Runtime.CommandQueue.Enqueue(ev.Data);
                    }
                }
            }
        }

        private static bool IsLoadingMessage(byte[] data)
        {
            MsgPackValue root = MsgPack.Parse(data);
            if (root == null || !root.IsArray || root.Count < 2) return false;
            MsgPackValue first = root.At(0);
            return first != null && first.AsInt() == Protocol.S2CCmdLoading;
        }

        /// <summary>HandleLoading：建立世界 → 保存快照 → 告知服务器本地玩家加入。</summary>
        private void HandleLoading(int conv, int frameId, int eid, List<Protocol.Entity> entities,
                                   int seed, long randomState)
        {
            Joy.Host.log("[net] handle_loading frame=" + frameId + " conv=" + conv);

            _s.Runtime.Ready = true;
            _s.Session.LocalConv = conv;
            _s.LocalConv = conv;
            _s.Runtime.ServerFrameId = frameId;
            // eid 是服务端的 next_entity_id（已跳过已占用 id），客户端从它继续分配
            _s.Global.NextEntityId = eid;

            _s.Player = null;
            _s.Players.Clear();
            _s.Enemies.Clear();
            _s.Bullets.Clear();
            _s.Net.Clear();
            _s.Runtime.CommandQueue.Clear();
            _s.Session.Commands.Clear();

            // 随机状态按服务端恢复，否则刷怪/敌人速度会分叉
            _s.Global.RandomSeed = seed;
            _s.App.Rng.State = (uint)randomState;

            for (int i = 0; i < entities.Count; i++)
            {
                Protocol.Entity e = entities[i];
                if (e.Type == Protocol.S2CTypePlayer)
                {
                    CharacterDef def = CharacterCatalog.Get(e.PlayerCharId);
                    var p = new Player(e.PositionX, e.PositionY)
                    {
                        Id = e.Id,
                        Conv = e.PlayerConv,
                        CharId = e.PlayerCharId,
                        Hp = (int)e.Hp,
                        MaxHp = (int)def.MaxHealth,
                        Speed = Fixed.FromFloat(def.Speed),
                        FireIntervalTicks = Math.Max(1, (int)Math.Round(def.FireInterval / GameRuntime.FixedTimestep)),
                    };
                    _s.Players.Add(p);
                    if (p.Conv == conv) _s.Player = p;
                }
                else if (e.Type == Protocol.S2CTypeEnemy)
                {
                    var en = new Enemy(e.PositionX, e.PositionY)
                    {
                        Id = e.Id,
                        Hp = (int)e.Hp,
                    };
                    // 模板敌人移速由关卡 SpawnDef 派生（确定性，不进协议）；
                    // 本项目没有关卡数据，改用 id 派生的纯函数，恢复时同一公式即一致。
                    en.Speed = SpawnSystem.EnemySpeedFor(_s, e.Id);
                    _s.Enemies.Add(en);
                }
                else
                {
                    // 模板对 S2C_TYPE_NORMAL（子弹）只恢复 Id + 位置，不恢复速度组件 →
                    // 快照里的子弹是"静态实体"，下一 tick 由各自逻辑接管。这里照做。
                    _s.Bullets.Add(new Bullet(e.PositionX, e.PositionY)
                    {
                        Id = e.Id,
                        OwnerConv = e.PlayerConv,
                    });
                }
            }

            // 保存当前快照（模板 net_session.snapshots.insert({server_frameid, snapshots})）
            var snap = new Dictionary<int, SnapshotPoint>();
            for (int i = 0; i < _s.Players.Count; i++)
            {
                Player p = _s.Players[i];
                snap[p.Id] = new SnapshotPoint { X = p.Pos.X, Y = p.Pos.Y };
            }
            _s.Session.Snapshots[frameId] = snap;

            // 告知服务器本地玩家加入（出生点 = 场地中心）
            _client.Send(Protocol.PackC2S(Protocol.CmdPlayerJoin,
                SpawnPointX(), SpawnPointY(), 0, 0, _s.CharacterId));
        }

        // ========== 发送输入（客户端）==========
        private void SendInput()
        {
            if (_client == null) return;

            int dir = _s.Runtime.CurrentInputMask & Protocol.InputDirMask;
            int attack = (_s.Runtime.CurrentInputMask & Protocol.InputAttack) != 0 ? 1 : 0;
            if (_s.Runtime.AttackTriggered) { attack = 1; _s.Runtime.AttackTriggered = false; }

            int yaw = CollectAimYawQ();
            if (dir != 0 || attack != 0 || yaw != _s.Runtime.LastAimYawSent)
            {
                _client.Send(Protocol.PackC2S(Protocol.CmdPlayerInput, 0, 0, dir, attack, 0, yaw));
                _s.Runtime.LastAimYawSent = yaw;
            }
        }

        // ============================================================
        // 服务端 / Host
        // ============================================================

        private void ServerTick()
        {
            if (_server == null) return;
            _server.Update();
            ServerReceive();
        }

        private void ServerReceive()
        {
            while (_server.Poll(out NetEvent ev))
            {
                if (ev.Type == NetEventType.Connected)
                {
                    Joy.Host.log("[net] connected=" + ev.Conv);
                    Connection(ev.Conv);
                }
                else if (ev.Type == NetEventType.Disconnected)
                {
                    Joy.Host.log("[net] disconnected=" + ev.Conv);
                    _connections.RemoveAll(c => c.Conv == ev.Conv);
                    _s.Session.PlayerLeaves.Add(new Protocol.PlayerLeave { Conv = ev.Conv });
                }
                else if (ev.Type == NetEventType.Message && ev.Data != null)
                {
                    if (!Protocol.UnpackC2S(ev.Data, out int cmd, out long joinX, out long joinY,
                                            out int inputDir, out int inputAttack, out int charId, out int inputYaw))
                    {
                        Joy.Host.log("[net] failed to parse message from conv=" + ev.Conv);
                        continue;
                    }

                    switch (cmd)
                    {
                        case Protocol.CmdLoading: HandleCmdLoading(ev.Conv); break;
                        case Protocol.CmdPlayerJoin: HandleCmdPlayerJoin(ev.Conv, joinX, joinY, charId); break;
                        case Protocol.CmdPlayerLeave: HandleCmdPlayerLeave(ev.Conv); break;
                        case Protocol.CmdPlayerInput: HandleCmdPlayerInput(ev.Conv, inputDir, inputAttack, inputYaw); break;
                        case Protocol.CmdPlayerHeart: HandleCmdHeartbeat(ev.Conv); break;
                    }
                }
            }
        }

        private void HandleCmdLoading(int conv)
        {
            Joy.Host.log("[net] C2S_CMD_LOADING conv=" + conv);
            ConnectionComponent conn = Connection(conv);
            conn.IsLoaded = false;
            conn.FrameId = _s.Global.NextFrameId;
        }

        private void HandleCmdPlayerJoin(int conv, long x, long y, int charId)
        {
            _s.Session.PlayerJoins.Add(new Protocol.PlayerJoin
            {
                Conv = conv,
                PositionX = x,
                PositionY = y,
                CharId = charId,
            });
        }

        private void HandleCmdPlayerLeave(int conv)
        {
            _s.Session.PlayerLeaves.Add(new Protocol.PlayerLeave { Conv = conv });
        }

        private void HandleCmdPlayerInput(int conv, int dir, int attack, int yaw)
        {
            _s.Session.PlayerInputs.Add(new Protocol.PlayerInput
            {
                Conv = conv,
                Dir = dir,
                Attack = attack,
                YawQ = yaw,
            });
        }

        private void HandleCmdHeartbeat(int conv)
        {
            Connection(conv);
        }

        private ConnectionComponent Connection(int conv)
        {
            for (int i = 0; i < _connections.Count; i++)
            {
                if (_connections[i].Conv == conv) return _connections[i];
            }
            var conn = new ConnectionComponent { Conv = conv, IsLoaded = false, FrameId = 0 };
            _connections.Add(conn);
            return conn;
        }

        // ========== 收集输入 + 打包命令帧 ==========
        public void Tick()
        {
            if (!_cfg.Authoritative)
            {
                SendInput();
                return;
            }

            int frameId = _s.Global.NextFrameId++;
            if (_cfg.LocalPlayer) CollectLocalInput();
            CollectInput(frameId);
            if (_cfg.Transport == NetTransport.Server) InputForwarding();
        }

        private void CollectInput(int frameId)
        {
            var joins = new List<Protocol.PlayerJoin>();
            var leaves = new List<Protocol.PlayerLeave>();
            var inputs = new List<Protocol.PlayerInput>();

            var pj = _s.Session.PlayerJoins;
            for (int i = 0; i < pj.Count && joins.Count < MaxJoins; i++) joins.Add(pj[i]);
            var pl = _s.Session.PlayerLeaves;
            for (int i = 0; i < pl.Count && leaves.Count < MaxLeaves; i++) leaves.Add(pl[i]);
            var pi = _s.Session.PlayerInputs;
            for (int i = 0; i < pi.Count && inputs.Count < MaxInputs; i++) inputs.Add(pi[i]);

            // 状态指纹：所有带 Id + LogicPosition 的实体（玩家 + 敌人 + 子弹），模拟本帧之前
            List<ChecksumEntry> entries = CollectEntries();
            string checksum = StateChecksum.Compute(entries);

            byte[] command = Protocol.PackS2CCommand(frameId, joins, leaves, inputs, checksum);
            _s.Session.Commands[frameId] = command;
            _s.Runtime.CommandQueue.Enqueue(command);

            // 缓存本帧校验记录（退出时落盘，与客户端对称）
            _s.Session.ChecksumRecords.Add(new ChecksumRecord
            {
                FrameId = frameId,
                Checksum = checksum,
                Inputs = StateChecksum.ServerInputFingerprint(inputs),
                Entities = StateChecksum.EntriesString(entries),
            });

            pj.Clear();
            pl.Clear();
            pi.Clear();

            if (_s.Session.Commands.Count > MaxHistory)
                _s.Session.Commands.Remove(FirstKey(_s.Session.Commands));
        }

        /// <summary>帧同步辅助：落后越多，一次多补几帧（与模板逐行一致）。</summary>
        private static int GetTargetFrameId(int currFrameId, int contextFrameId)
        {
            int diff = contextFrameId - currFrameId;
            if (diff >= 50) return currFrameId + 9;
            if (diff >= 30) return currFrameId;
            if (diff >= 10) return currFrameId + 4;
            if (diff >= 2) return currFrameId + 2;
            return currFrameId;
        }

        /// <summary>转发命令帧 / 给未加载的连接回快照（InputForwarding）。</summary>
        private void InputForwarding()
        {
            if (_server == null) return;

            for (int i = 0; i < _connections.Count; i++)
            {
                ConnectionComponent conn = _connections[i];
                if (conn.IsLoaded)
                {
                    int target = GetTargetFrameId(conn.FrameId, _s.Global.NextFrameId);
                    for (int f = conn.FrameId; f < target; f++)
                    {
                        if (_s.Session.Commands.TryGetValue(f, out byte[] cmd)) _server.Send(conn.Conv, cmd);
                        else Joy.Host.log("[net] frame " + f + " not found in commands, skip sending");
                    }
                    conn.FrameId = target;
                }
                else
                {
                    SendLoading(conn);
                }
            }
        }

        private void SendLoading(ConnectionComponent conn)
        {
            int key = -1;
            foreach (KeyValuePair<int, byte[]> kv in _s.Session.WorldSnapshots)
            {
                if (kv.Key <= conn.FrameId) key = kv.Key;
                else break;
            }

            if (key < 0)
            {
                Joy.Host.log("[net] WARNING: no snapshot cache found for frame " + conn.FrameId +
                             " (client " + conn.Conv + "), sending empty loading");
                _server.Send(conn.Conv, Protocol.PackS2CLoading(conn.Conv, conn.FrameId,
                                                               _s.Global.NextEntityId, null,
                                                               _s.Global.RandomSeed, _s.App.Rng.State));
                conn.IsLoaded = true;
                conn.FrameId = _s.Global.NextFrameId;
                return;
            }

            byte[] world = _s.Session.WorldSnapshots[key];
            var entities = new List<Protocol.Entity>();
            Protocol.UnpackWorld(world, out int eid, entities, MaxEntities);

            // 快照 key 是帧 key 结束时的状态，loading 必须上报 key，客户端从 key+1 开始演算
            _server.Send(conn.Conv, Protocol.PackS2CLoading(conn.Conv, key, eid, entities,
                                                            _s.Global.RandomSeed, _s.App.Rng.State));
            conn.FrameId = key + 1;
            conn.IsLoaded = true;
        }

        // ============================================================
        // 命令消费 / 校验
        // ============================================================

        public bool ConsumeCommandFrame()
        {
            if (!_cfg.Authoritative && !_s.Runtime.Ready) return false;
            if (_s.Runtime.CommandQueue.Count == 0) return false;

            byte[] data = _s.Runtime.CommandQueue.Dequeue();

            var joins = new List<Protocol.PlayerJoin>();
            var leaves = new List<Protocol.PlayerLeave>();
            var inputs = new List<Protocol.PlayerInput>();
            int frameId = Protocol.UnpackCommand(data, joins, MaxJoins, leaves, MaxLeaves,
                                                 inputs, MaxInputs, out string checksum);
            if (frameId < 0) return false;

            // 客户端跳过 <= server_frameid 的帧（shouldSkipFrame）
            if (!_cfg.Authoritative && frameId <= _s.Runtime.ServerFrameId) return false;

            _s.Net.FrameId = frameId;
            _s.Net.NumJoins = joins.Count;
            for (int i = 0; i < joins.Count; i++) _s.Net.Joins[i] = joins[i];
            _s.Net.NumLeaves = leaves.Count;
            for (int i = 0; i < leaves.Count; i++) _s.Net.Leaves[i] = leaves[i];
            _s.Net.NumInputs = inputs.Count;
            for (int i = 0; i < inputs.Count; i++) _s.Net.Inputs[i] = inputs[i];

            VerifyFrameSync(frameId, inputs, checksum);
            return true;
        }

        private void VerifyFrameSync(int frameId, List<Protocol.PlayerInput> inputs, string serverChecksum)
        {
            if (!_cfg.VerifyChecksum) return;

            List<ChecksumEntry> entries = CollectEntries();
            string local = StateChecksum.Compute(entries);

            _s.Session.ChecksumRecords.Add(new ChecksumRecord
            {
                FrameId = frameId,
                Checksum = local,
                Inputs = StateChecksum.ClientInputFingerprint(inputs),
                Entities = StateChecksum.EntriesString(entries),
            });

            if (local != serverChecksum)
            {
                Joy.Host.log("[CHECKSUM] frame=" + frameId + " MISMATCH server=" + serverChecksum +
                             " local=" + local);
            }
        }

        private List<ChecksumEntry> CollectEntries()
        {
            var entries = new List<ChecksumEntry>(_s.Players.Count + _s.Enemies.Count + _s.Bullets.Count);
            for (int i = 0; i < _s.Players.Count; i++)
            {
                Player p = _s.Players[i];
                entries.Add(new ChecksumEntry(p.Id, p.Pos.X, p.Pos.Y));
            }
            for (int i = 0; i < _s.Enemies.Count; i++)
            {
                Enemy e = _s.Enemies[i];
                entries.Add(new ChecksumEntry(e.Id, e.Pos.X, e.Pos.Y));
            }
            for (int i = 0; i < _s.Bullets.Count; i++)
            {
                Bullet b = _s.Bullets[i];
                entries.Add(new ChecksumEntry(b.Id, b.Pos.X, b.Pos.Y));
            }
            return entries;
        }

        // ============================================================
        // 本地玩家 / 本地输入（单机 / Host）
        // ============================================================

        public void InjectLocalJoin()
        {
            _s.Session.LocalConv = 1;
            _s.LocalConv = 1;
            _s.Session.PlayerJoins.Add(new Protocol.PlayerJoin
            {
                Conv = _s.LocalConv,
                PositionX = SpawnPointX(),
                PositionY = SpawnPointY(),
                CharId = _s.CharacterId,
            });
        }

        public void CollectLocalInput()
        {
            int dir = _s.Runtime.CurrentInputMask & Protocol.InputDirMask;
            int attack = (_s.Runtime.CurrentInputMask & Protocol.InputAttack) != 0 ? 1 : 0;
            if (_s.Runtime.AttackTriggered) { attack = 1; _s.Runtime.AttackTriggered = false; }

            int yaw = CollectAimYawQ();
            if (dir != 0 || attack != 0 || yaw != _s.Runtime.LastAimYawSent)
            {
                _s.Session.PlayerInputs.Add(new Protocol.PlayerInput
                {
                    Conv = _s.LocalConv,
                    Dir = dir,
                    Attack = attack,
                    YawQ = yaw,
                });
                _s.Runtime.LastAimYawSent = yaw;
            }
        }

        private int CollectAimYawQ()
        {
            int mask = _s.Runtime.CurrentInputMask & Protocol.InputDirMask;
            if (Protocol.HasDir(mask))
            {
                float dx = 0f, dy = 0f;
                if ((mask & Protocol.InputRight) != 0) dx += 1f;
                if ((mask & Protocol.InputLeft) != 0) dx -= 1f;
                if ((mask & Protocol.InputDown) != 0) dy += 1f;
                if ((mask & Protocol.InputUp) != 0) dy -= 1f;
                float deg = (float)(Math.Atan2(dy, dx) * 180.0 / Math.PI);
                return Protocol.AimYawQuantize(deg);
            }
            if (_s.Runtime.LastAimYawSent >= 0) return _s.Runtime.LastAimYawSent;
            return Protocol.AimYawInvalid;
        }

        private long SpawnPointX() => Fixed.FromFloat(_s.App.Width * 0.5f);
        private long SpawnPointY() => Fixed.FromFloat(_s.App.Height * 0.5f);

        private static int FirstKey(Dictionary<int, byte[]> map)
        {
            int first = int.MaxValue;
            foreach (int k in map.Keys) if (k < first) first = k;
            return first;
        }
    }
}
