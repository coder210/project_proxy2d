using System.Collections.Generic;
using ProjectProxy2D.Config;
using ProjectProxy2D.Game.Snapshot;
using ProjectProxy2D.Net;
using ProjectProxy2D.World;

namespace ProjectProxy2D.Game.Session
{
    /// <summary>
    /// 权威 WebSocket 服务端的共享机制（建服、收包、命令帧历史、转发、loading、快照库）。
    /// 只含服务端通用机制，没有任何模式判断：HostSession 与 DedicatedServerSession
    /// 各自按自己的线性流程组合调用本类；单机与客户端完全不接触它。
    /// </summary>
    internal sealed class ServerHost : System.IDisposable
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
        public int NextFrameId = 1;

        // 30Hz 热路径复用缓冲，避免每帧分配 List。
        private readonly List<Protocol.PlayerInput> _packInputs =
            new List<Protocol.PlayerInput>(64);
        private readonly List<Protocol.Entity> _snapshotEntities =
            new List<Protocol.Entity>(MaxEntities);
        private readonly List<Protocol.Entity> _loadingEntities =
            new List<Protocol.Entity>(MaxEntities);

        public int ConnectionCount => _server.ConnectionCount;

        public void StartServer(int port)
        {
            _server = NetFactory.CreateServer(NetServerType.WebSocket, "0.0.0.0", port);
            Sloth.Host.log(_server != null
                ? "[net] server listening on " + port
                : "[net] server create FAILED on " + port);
        }

        /// <summary>驱动收发并解包客户端消息到内部缓冲。</summary>
        public void Update()
        {
            if (_server == null) return;
            _server.Update();
            ServerReceive();
        }

        /// <summary>房主本地玩家加入；与客户端 CMD_PLAYER_JOIN 走同一条 joins 管道。</summary>
        public void InjectLocalJoin(int slot, Fp x, Fp y, int charId, string nickname)
        {
            _pendingJoins.Add(new Protocol.PlayerJoin
            {
                Conv = slot,
                PositionX = x,
                PositionY = y,
                CharId = charId,
                Nickname = nickname ?? string.Empty,
            });
        }

        /// <summary>仅由持有本地玩家的权威端（房主）在 Tick 首调用。</summary>
        public void SetLocalInput(Protocol.PlayerInput input)
        {
            _inputsBySlot[input.Conv] = input;
        }

        /// <summary>
        /// 汇总本帧全部输入、算权威指纹、打包命令帧，存入历史供回放并压入本地消费队列。
        /// </summary>
        public void CommitCommandFrame(int frameId, ChecksumRecorder checksums, BattleWorld world)
        {
            _packInputs.Clear();
            foreach (Protocol.PlayerInput input in _inputsBySlot.Values) _packInputs.Add(input);

            string checksum = checksums.RecordAuthoritative(frameId, world, _packInputs);
            byte[] data = Protocol.PackS2CCommand(frameId, _pendingJoins, _pendingLeaves,
                                                  _packInputs, checksum);
            _pendingJoins.Clear();
            _pendingLeaves.Clear();

            _commands[frameId] = data;
            if (_commands.Count > MaxHistory) EvictCommands();
            _recvCommands.Enqueue(data);
        }

        /// <summary>模板 input_forwarding_system：把命令帧发给已加载客户端，未加载者先发 loading。</summary>
        public void ForwardInputs()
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
                while (conn.FrameId < NextFrameId && sent < MaxFramesPerForward)
                {
                    if (_commands.TryGetValue(conn.FrameId, out byte[] data))
                        _server.Send(conn.Conv, data);
                    conn.FrameId++;
                    sent++;
                }
            }
        }

        /// <summary>取本端待消费的命令帧字节；队列空返回 false。</summary>
        public bool TryDequeueCommand(out byte[] data)
        {
            if (_recvCommands.Count == 0)
            {
                data = null;
                return false;
            }
            data = _recvCommands.Dequeue();
            return true;
        }

        /// <summary>模板 snapshot_system::PostUpdate：存一帧世界快照供后加入者回放。</summary>
        public void StoreSnapshot(int frame, BattleWorld world)
        {
            List<Protocol.Entity> entities = SnapshotMapper.Capture(world, _snapshotEntities);
            _snapshots[frame] = new WorldSnapshot
            {
                Data = Protocol.PackWorld(world.NextEntityId, entities, entities.Count),
                Seed = world.RandomSeed,
                RandomState = (long)world.Rng.State,
                EnemyQuota = world.EnemyQuotaRemaining,
                NextSpawnIdx = world.NextEnemySpawnIdx,
                Kills = world.Kills,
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

        public void Dispose()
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

        private void EvictCommands()
        {
            int oldest = int.MaxValue;
            foreach (int key in _commands.Keys)
            {
                if (key < oldest) oldest = key;
            }
            if (oldest != int.MaxValue) _commands.Remove(oldest);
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
            conn.FrameId = NextFrameId;
            Sloth.Host.log("[net] recv loading request conv=" + conv + " at frame=" + NextFrameId);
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
    }
}
