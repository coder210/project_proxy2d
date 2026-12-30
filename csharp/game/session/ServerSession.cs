using System.Collections.Generic;
using ProjectProxy2D.Net;
using ProjectProxy2D.Scenes;
using ProjectProxy2D.World;

using ProjectProxy2D.Game.Snapshot;
namespace ProjectProxy2D.Game.Session
{
    /// <summary>
    /// 权威端会话（单机 / 房主 / 专用服）：
    /// 建服与收包、每帧打包并广播命令帧、消费本地队列、存世界快照供后加入者回放。
    /// 单机时 _server == null，除不建链/不算指纹外走同一套命令帧管线。
    /// </summary>
    internal sealed class ServerSession : SessionPeer
    {
        private const int MaxHistory = 300;
        private const int MaxEntities = 512;
        private const int MaxFramesPerForward = 8;

        private sealed class Connection
        {
            public int Conv;
            public bool Loaded;
            public int FrameId;
        }

        private struct WorldSnapshot
        {
            public byte[] Data;
            public int Seed;
            public long RandomState;
            public int EnemyQuota;
            public int NextSpawnIdx;
            public int Kills;
        }

        private NetServer _server;
        private readonly List<Connection> _connections = new List<Connection>();
        /// <summary>每个槽位最近一次输入（模板输入组件是持久状态，未上报时沿用）。</summary>
        private readonly Dictionary<int, Protocol.PlayerInput> _inputsBySlot =
            new Dictionary<int, Protocol.PlayerInput>();
        private readonly List<Protocol.PlayerJoin> _pendingJoins = new List<Protocol.PlayerJoin>();
        private readonly List<Protocol.PlayerLeave> _pendingLeaves = new List<Protocol.PlayerLeave>();

        private readonly Dictionary<int, byte[]> _commands = new Dictionary<int, byte[]>();
        private readonly SortedDictionary<int, WorldSnapshot> _snapshots =
            new SortedDictionary<int, WorldSnapshot>();
        private readonly Queue<byte[]> _recvCommands = new Queue<byte[]>();
        private int _nextFrameId = 1;

        // 30Hz 热路径复用缓冲，避免每帧分配 List。
        private readonly List<Protocol.PlayerInput> _packInputs =
            new List<Protocol.PlayerInput>(MaxInputs);
        private readonly List<Protocol.Entity> _snapshotEntities =
            new List<Protocol.Entity>(MaxEntities);
        private readonly List<Protocol.Entity> _loadingEntities =
            new List<Protocol.Entity>(MaxEntities);

        public ServerSession(GameApp app, BattleWorld world, NetModeConfig cfg,
                             ChecksumRecorder checksums)
            : base(app, world, cfg, checksums)
        {
        }

        public override void Start()
        {
            if (_cfg.Transport != NetTransport.Server) return;
            _server = NetFactory.CreateServer(NetServerType.WebSocket, "0.0.0.0",
                                              _app.Settings.ServerPort);
            Sloth.Host.log(_server != null
                ? "[net] server listening on " + _app.Settings.ServerPort
                : "[net] server create FAILED on " + _app.Settings.ServerPort);
        }

        public override int VisiblePlayerCount
        {
            get
            {
                int n = _cfg.LocalPlayer ? 1 : 0;
                if (_server != null) n += _server.ConnectionCount;
                return n < 1 ? 1 : n;
            }
        }

        /// <summary>房主本地玩家加入；与客户端 CMD_PLAYER_JOIN 走同一条 joins 管道。</summary>
        public override void InjectLocalJoin(Fp x, Fp y, int charId, string nickname = null)
        {
            _pendingJoins.Add(new Protocol.PlayerJoin
            {
                Conv = LocalSlot,
                PositionX = x,
                PositionY = y,
                CharId = charId,
                Nickname = nickname ?? string.Empty,
            });
        }

        public override void NetworkUpdate(float dt)
        {
            if (_server == null) return;
            _server.Update();
            ServerReceive();
        }

        public override void Tick(int localMask, int localYaw)
        {
            if (_cfg.LocalPlayer)
            {
                _inputsBySlot[LocalSlot] = new Protocol.PlayerInput
                {
                    Conv = LocalSlot,
                    Dir = localMask & Protocol.InputDirMask,
                    Attack = ActionOf(localMask),
                    YawQ = localYaw,
                };
            }

            int frameId = _nextFrameId++;
            CollectInput(frameId);
            if (_server != null) ForwardInputs();
        }

        private void CollectInput(int frameId)
        {
            _packInputs.Clear();
            foreach (Protocol.PlayerInput input in _inputsBySlot.Values) _packInputs.Add(input);

            // 模拟前算世界指纹供客户端比对；单机 (_server == null) 跳过。
            string checksum = _server != null
                ? _checksums.RecordAuthoritative(frameId, _world, _packInputs)
                : string.Empty;

            byte[] data = Protocol.PackS2CCommand(frameId, _pendingJoins, _pendingLeaves,
                                                  _packInputs, checksum);
            _pendingJoins.Clear();
            _pendingLeaves.Clear();

            _commands[frameId] = data;
            if (_commands.Count > MaxHistory) EvictCommands();
            _recvCommands.Enqueue(data);
        }

        private void EvictCommands()
        {
            int oldest = int.MaxValue;
            foreach (int key in _commands.Keys)
            {
                if (key < oldest) oldest = key;
            }
            if (oldest != int.MaxValue) _commands.Remove(oldest);
        }

        /// <summary>模板 input_forwarding_system。</summary>
        private void ForwardInputs()
        {
            for (int i = 0; i < _connections.Count; i++)
            {
                Connection conn = _connections[i];
                if (!conn.Loaded)
                {
                    SendLoading(conn);
                    continue;
                }

                int sent = 0;
                while (conn.FrameId < _nextFrameId && sent < MaxFramesPerForward)
                {
                    if (_commands.TryGetValue(conn.FrameId, out byte[] data))
                        _server.Send(conn.Conv, data);
                    conn.FrameId++;
                    sent++;
                }
            }
        }

        /// <summary>模板 send_loading：取不大于请求帧号的最近快照。</summary>
        private void SendLoading(Connection conn)
        {
            int key = -1;
            foreach (KeyValuePair<int, WorldSnapshot> kv in _snapshots)
            {
                if (kv.Key <= conn.FrameId) key = kv.Key;
                else break;
            }
            if (key < 0) return;   // 还没有快照，下个逻辑帧再试

            WorldSnapshot snap = _snapshots[key];
            Protocol.UnpackWorld(snap.Data, out int eid, _loadingEntities, MaxEntities);

            _server.Send(conn.Conv, Protocol.PackS2CLoading(
                conn.Conv, key, eid, _loadingEntities, snap.Seed, snap.RandomState,
                snap.EnemyQuota, snap.NextSpawnIdx, snap.Kills));

            conn.Loaded = true;
            conn.FrameId = key + 1;
            Sloth.Host.log("[net] send loading conv=" + conn.Conv + " frame=" + key +
                         " entities=" + _loadingEntities.Count);
        }

        /// <summary>权威端消费自己刚入队的命令帧。</summary>
        public override bool ConsumeCommandFrame()
        {
            if (_recvCommands.Count == 0) return false;
            byte[] data = _recvCommands.Dequeue();
            int frameId = UnpackFrame(data, out _);
            if (frameId < 0) return false;

            FrameId = frameId;
            return true;
        }

        /// <summary>模板 snapshot_system::PostUpdate（仅权威端给后加入的客户端回放）。</summary>
        public override void AfterStep()
        {
            // 没有已连接客户端时不必每帧分配；客户端连上后下一帧就会重新开始记录。
            if (_server == null || _server.ConnectionCount == 0) return;

            int frame = _nextFrameId - 1;
            List<Protocol.Entity> entities = SnapshotMapper.Capture(_world, _snapshotEntities);
            _snapshots[frame] = new WorldSnapshot
            {
                Data = Protocol.PackWorld(_world.NextEntityId, entities, entities.Count),
                Seed = _world.RandomSeed,
                RandomState = (long)_world.Rng.State,
                EnemyQuota = _world.EnemyQuotaRemaining,
                NextSpawnIdx = _world.NextEnemySpawnIdx,
                Kills = _world.Kills,
            };

            while (_snapshots.Count > MaxHistory)
            {
                // SortedDictionary 的键按帧号有序，枚举器第一个键就是最老的快照。
                int oldest = 0;
                foreach (int key in _snapshots.Keys)
                {
                    oldest = key;
                    break;
                }
                _snapshots.Remove(oldest);
            }
        }

        private void ServerReceive()
        {
            while (_server.Poll(out NetEvent ev))
            {
                if (ev.Type == NetEventType.Connected)
                {
                    Sloth.Host.log("[net] client connected conv=" + ev.Conv);
                }
                else if (ev.Type == NetEventType.Disconnected)
                {
                    HandleDisconnect(ev.Conv);
                }
                else if (ev.Type == NetEventType.Message && ev.Data != null)
                {
                    if (!Protocol.UnpackC2S(ev.Data, out int cmd, out Fp joinX, out Fp joinY,
                                            out int inputDir, out int inputAttack,
                                            out int charId, out int inputYaw, out string nickname))
                        continue;

                    switch (cmd)
                    {
                        case Protocol.CmdLoading:
                            HandleLoadingRequest(ev.Conv);
                            break;
                        case Protocol.CmdPlayerJoin:
                            _pendingJoins.Add(new Protocol.PlayerJoin
                            {
                                Conv = ev.Conv,
                                PositionX = joinX,
                                PositionY = joinY,
                                CharId = charId,
                                Nickname = nickname,
                            });
                            Sloth.Host.log("[net] recv join conv=" + ev.Conv + " char=" + charId +
                                         " nick=" + nickname);
                            break;
                        case Protocol.CmdPlayerInput:
                            _inputsBySlot[ev.Conv] = new Protocol.PlayerInput
                            {
                                Conv = ev.Conv,
                                Dir = inputDir,
                                Attack = inputAttack,
                                YawQ = inputYaw,
                            };
                            break;
                    }
                }
            }
        }

        private void HandleLoadingRequest(int conv)
        {
            Connection conn = FindConnection(conv);
            if (conn == null)
            {
                conn = new Connection { Conv = conv };
                _connections.Add(conn);
            }
            conn.Loaded = false;
            conn.FrameId = _nextFrameId;
            Sloth.Host.log("[net] recv loading request conv=" + conv + " at frame=" + _nextFrameId);
        }

        private void HandleDisconnect(int conv)
        {
            Connection conn = FindConnection(conv);
            if (conn != null)
            {
                _connections.Remove(conn);
                if (conn.Loaded) _pendingLeaves.Add(new Protocol.PlayerLeave { Conv = conv });
            }
            _inputsBySlot.Remove(conv);
            Sloth.Host.log("[net] client disconnected conv=" + conv);
        }

        private Connection FindConnection(int conv)
        {
            for (int i = 0; i < _connections.Count; i++)
            {
                if (_connections[i].Conv == conv) return _connections[i];
            }
            return null;
        }

        public override void Dispose()
        {
            _server?.Dispose();
            _server = null;
            _connections.Clear();
            _inputsBySlot.Clear();
            _pendingJoins.Clear();
            _pendingLeaves.Clear();
            _commands.Clear();
            _snapshots.Clear();
            _recvCommands.Clear();
        }
    }
}
