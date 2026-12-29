using System;
using System.Collections.Generic;
using ProjectProxy2D.Config;
using ProjectProxy2D.Net;
using ProjectProxy2D.World;
using ProjectProxy2D.Numerics;
using ProjectProxy2D.Scenes;

namespace ProjectProxy2D.Game
{
    /// <summary>
    /// 模板 network_manager + game_scene_common 的联机实现（按 game_scene.cpp 的帧序移植）：
    ///
    /// 房主/专用服（权威端）每逻辑帧：
    ///   next_frame_id++ → 收集本地输入与客户端上报 → 打包命令帧（joins/leaves/inputs）
    ///   → 缓存并广播 → 本地命令入队 → 下一逻辑步消费后模拟 → 存世界快照。
    /// 客户端：
    ///   连上先发 CMD_LOADING → 收到 loading 快照重建世界/RNG/刷怪记账 → 回 CMD_PLAYER_JOIN
    ///   → 每逻辑帧上报变化的输入 → 收到命令帧才模拟（确定性锁步）。
    ///
    /// 每逻辑帧的固定调用顺序（见 GameScene.LogicTick，不可调换）：
    ///   Tick → ConsumeCommandFrame → ApplyFrame → MatchState.Step → AfterStep
    /// 权威端 Tick 内部打包本帧命令并广播；客户端只有取到命令帧才会进入 Step。
    ///
    /// 与模板的唯一增量：loading 额外下发 enemy_quota/next_spawn_idx/kills，
    /// 让客户端从快照帧起能与服务端跑同一套"死一个补一个"的刷怪逻辑。
    /// </summary>
    internal sealed class MatchSession : IDisposable
    {
        private const int MaxHistory = 300;
        private const int MaxEntities = 512;
        private const int MaxJoins = 32;
        private const int MaxLeaves = 32;
        private const int MaxInputs = 64;
        private const int MaxFramesPerForward = 8;
        /// <summary>
        /// 客户端断线后重试间隔（秒）。重连/超时是挂钟时间，不参与锁步，
        /// 因此用 float 而非 Fp；逻辑世界本身不保存 float 状态。
        /// </summary>
        private const float ReconnectInterval = 1.0f;
        /// <summary>单次建链超时（秒）：超时未收到 Connected 就销毁重试。</summary>
        private const float ConnectTimeout = 5.0f;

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

        private readonly GameApp _app;
        private readonly MatchState _world;
        private readonly NetModeConfig _cfg;

        private NetServer _server;
        private NetClient _client;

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

        private readonly List<Protocol.PlayerJoin> _frameJoins = new List<Protocol.PlayerJoin>();
        private readonly List<Protocol.PlayerLeave> _frameLeaves = new List<Protocol.PlayerLeave>();
        private readonly List<Protocol.PlayerInput> _frameInputs = new List<Protocol.PlayerInput>();

        // 30Hz 热路径复用缓冲，避免每帧分配 List。
        private readonly List<Protocol.PlayerInput> _packInputs =
            new List<Protocol.PlayerInput>(MaxInputs);
        private readonly List<ChecksumEntry> _checksumEntries =
            new List<ChecksumEntry>(MaxEntities);
        private readonly List<Protocol.Entity> _snapshotEntities =
            new List<Protocol.Entity>(MaxEntities);
        private readonly List<Protocol.Entity> _loadingEntities =
            new List<Protocol.Entity>(MaxEntities);
        /// <summary>帧同步校验记录，退出时按模板格式落盘。</summary>
        private readonly List<ChecksumRecord> _checksumRecords = new List<ChecksumRecord>();

        /// <summary>本地玩家连接槽位；单机/房主固定 1，客户端由 loading 下发。</summary>
        public int LocalSlot = 1;
        /// <summary>客户端最后一次 loading 快照帧号（用于丢弃过期命令帧）。</summary>
        public int ServerFrameId;

        private int _nextFrameId = 1;
        private int _lastSentDir = -1;
        private int _lastSentAttack = -1;
        private int _lastSentYaw = -1;

        // 客户端自动重连：断线后销毁旧 peer，按间隔重建；建链阶段单独计超时。
        private float _reconnectTimer;
        private float _connectTimeout;
        private bool _clientConnected;
        private bool _disposed;

        public MatchSession(GameApp app, MatchState world, NetModeConfig cfg)
        {
            _app = app;
            _world = world;
            _cfg = cfg;
        }

        /// <summary>模板 initAuthoritative/initClient 的建链部分。</summary>
        public void Start()
        {
            if (_cfg.Transport == NetTransport.Server)
            {
                _server = NetFactory.CreateServer(NetServerType.WebSocket, "0.0.0.0",
                                                  _app.Settings.ServerPort);
                Sloth.Host.log(_server != null
                    ? "[net] server listening on " + _app.Settings.ServerPort
                    : "[net] server create FAILED on " + _app.Settings.ServerPort);
            }
            else if (_cfg.Transport == NetTransport.Client)
            {
                ConnectClient();
            }
        }

        /// <summary>建立（或重建）客户端连接；失败时保持 _client == null 交给重连计时器重试。</summary>
        private void ConnectClient()
        {
            _client = NetFactory.CreateClient(NetClientType.WebSocket,
                                              _app.Settings.ServerIp, _app.Settings.ServerPort);
            _clientConnected = false;
            _connectTimeout = ConnectTimeout;
            Sloth.Host.log(_client != null
                ? "[net] client connecting to " + _app.Settings.ServerIp + ":" +
                  _app.Settings.ServerPort
                : "[net] client create FAILED");
        }

        private void DisposeClient()
        {
            _client?.Dispose();
            _client = null;
            _clientConnected = false;
        }

        /// <summary>房主本地玩家加入；与客户端 CMD_PLAYER_JOIN 走同一条 joins 管道。</summary>
        public void InjectLocalJoin(Fp x, Fp y, int charId, string nickname = null)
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

        public int VisiblePlayerCount
        {
            get
            {
                int n = _cfg.LocalPlayer ? 1 : 0;
                if (_server != null) n += _server.ConnectionCount;
                return n < 1 ? 1 : n;
            }
        }

        /// <summary>模板 networkUpdate()：每渲染帧一次。</summary>
        public void NetworkUpdate(float dt)
        {
            if (_server != null)
            {
                _server.Update();
                ServerReceive();
            }
            else if (_cfg.Transport == NetTransport.Client)
            {
                if (_client != null)
                {
                    _client.Update();
                    ClientReceive();
                }
                UpdateClientLink(dt);
            }
        }

        /// <summary>
        /// 客户端链路维持：未连接时按间隔重建，建链超时则丢弃重试。
        /// 断线重连会重新走 loading，因此世界会按服务端快照重建，不保留断线前的局部状态。
        /// </summary>
        private void UpdateClientLink(float dt)
        {
            if (_disposed) return;

            if (_client == null)
            {
                _reconnectTimer -= dt;
                if (_reconnectTimer > 0f) return;
                _reconnectTimer = ReconnectInterval;
                Sloth.Host.log("[net] reconnect attempt");
                ConnectClient();
                return;
            }

            if (_clientConnected) return;
            _connectTimeout -= dt;
            if (_connectTimeout > 0f) return;
            Sloth.Host.log("[net] connect timeout, retry later");
            DisposeClient();
            _reconnectTimer = ReconnectInterval;
        }

        // ============================================================
        // 每逻辑帧：采集/广播（权威端）或上报输入（客户端）
        // ============================================================

        /// <summary>本地玩家输入采集。客户端只上报自己那一个 Conv，避免破坏帧同步。</summary>
        public void Tick(int localMask, int localYaw)
        {
            if (!_cfg.Authoritative)
            {
                SendInput(localMask, localYaw);
                return;
            }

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

            // 模板：打包命令帧时对模拟前的世界状态取指纹，客户端在 ApplyFrame 前比对。
            string checksum = string.Empty;
            string entities = string.Empty;
            List<ChecksumEntry> entries = null;
            if (_server != null)
            {
                entries = CollectChecksumEntries();
                checksum = StateChecksum.Compute(entries);
                entities = StateChecksum.EntriesString(entries);
            }
            byte[] data = Protocol.PackS2CCommand(frameId, _pendingJoins, _pendingLeaves,
                                                  _packInputs, checksum);
            _pendingJoins.Clear();
            _pendingLeaves.Clear();

            _commands[frameId] = data;
            if (_commands.Count > MaxHistory) EvictCommands();
            _recvCommands.Enqueue(data);

            // 与服务端 checksum_log_server.txt 对称：记录本帧权威指纹与实际输入。
            if (entries != null)
            {
                _checksumRecords.Add(new ChecksumRecord
                {
                    FrameId = frameId,
                    Checksum = checksum,
                    Inputs = StateChecksum.ServerInputFingerprint(_packInputs),
                    Entities = entities,
                });
            }
        }

        /// <summary>与模板 CollectEntries 一致：玩家/敌人/子弹的 Id + 左上角坐标。</summary>
        private List<ChecksumEntry> CollectChecksumEntries()
        {
            _checksumEntries.Clear();
            for (int i = 0; i < _world.Players.Count; i++)
                _checksumEntries.Add(new ChecksumEntry(_world.Players[i].Id,
                                                       _world.Players[i].X,
                                                       _world.Players[i].Y));
            for (int i = 0; i < _world.Enemies.Count; i++)
                _checksumEntries.Add(new ChecksumEntry(_world.Enemies[i].Id,
                                                       _world.Enemies[i].X,
                                                       _world.Enemies[i].Y));
            for (int i = 0; i < _world.Bullets.Count; i++)
                _checksumEntries.Add(new ChecksumEntry(_world.Bullets[i].Id,
                                                       _world.Bullets[i].X,
                                                       _world.Bullets[i].Y));
            return _checksumEntries;
        }

        /// <summary>模板 VerifyFrameSync：在模拟该帧之前用同一公式比对，不一致只记录日志。</summary>
        private void VerifyChecksum(int frameId, string serverChecksum)
        {
            List<ChecksumEntry> entries = CollectChecksumEntries();
            string local = StateChecksum.Compute(entries);

            // 客户端落盘的是本地重算值，与服务端记录同帧 diff。
            _checksumRecords.Add(new ChecksumRecord
            {
                FrameId = frameId,
                Checksum = local,
                Inputs = StateChecksum.ClientInputFingerprint(_frameInputs),
                Entities = StateChecksum.EntriesString(entries),
            });

            if (local != serverChecksum)
            {
                Sloth.Host.log("[CHECKSUM] frame=" + frameId + " MISMATCH server=" +
                             serverChecksum + " local=" + local);
            }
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

        // ============================================================
        // 命令帧消费
        // ============================================================

        public bool ConsumeCommandFrame()
        {
            if (_recvCommands.Count == 0) return false;

            byte[] data = _recvCommands.Dequeue();
            int frameId = Protocol.UnpackCommand(data, _frameJoins, MaxJoins,
                                                 _frameLeaves, MaxLeaves, _frameInputs, MaxInputs,
                                                 out string checksum);
            if (frameId < 0) return false;

            // 客户端丢弃 loading 快照帧及更早的命令帧
            if (!_cfg.Authoritative && frameId <= ServerFrameId) return false;

            // 模拟前校验：客户端世界此时应与服务端打包该帧时的状态完全一致。
            if (!_cfg.Authoritative && _cfg.VerifyChecksum)
                VerifyChecksum(frameId, checksum);

            FrameId = frameId;
            return true;
        }

        public int FrameId { get; private set; }

        /// <summary>模板 PreUpdate 的 joins → leaves → inputs 消费顺序。</summary>
        public void ApplyFrame()
        {
            for (int i = 0; i < _frameJoins.Count; i++)
            {
                Protocol.PlayerJoin join = _frameJoins[i];
                if (_world.FindPlayer(join.Conv) != null) continue;
                _world.AddPlayerFromJoin(join.Conv, join.CharId, join.PositionX, join.PositionY,
                                         join.Nickname);
                Sloth.Host.log("[net] player join conv=" + join.Conv + " char=" + join.CharId +
                             " nick=" + join.Nickname);
            }

            for (int i = 0; i < _frameLeaves.Count; i++)
            {
                _world.RemovePlayer(_frameLeaves[i].Conv);
                Sloth.Host.log("[net] player leave conv=" + _frameLeaves[i].Conv);
            }

            _world.ApplyNetworkInputs(_frameInputs);
        }

        /// <summary>模板 snapshot_system::PostUpdate（仅权威端需要给后加入的客户端回放）。</summary>
        public void AfterStep()
        {
            // 没有已连接客户端时没人消费快照，不必每帧分配；客户端连上后
            // 下一帧就会重新开始记录，加载请求最多晚一个逻辑帧。
            if (_server == null || _server.ConnectionCount == 0) return;

            int frame = _nextFrameId - 1;
            List<Protocol.Entity> entities = _world.CaptureSnapshot(_snapshotEntities);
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

        // ============================================================
        // 客户端：发 loading / 上报输入 / 收 loading 与命令帧
        // ============================================================

        private void SendInput(int mask, int yaw)
        {
            if (_client == null) return;

            int dir = mask & Protocol.InputDirMask;
            int attack = ActionOf(mask);
            if (dir == _lastSentDir && attack == _lastSentAttack && yaw == _lastSentYaw) return;

            _lastSentDir = dir;
            _lastSentAttack = attack;
            _lastSentYaw = yaw;
            _client.Send(Protocol.PackC2S(Protocol.CmdPlayerInput, 0, 0, dir, attack, 0, yaw));
        }

        /// <summary>
        /// 输入掩码 → C2S 的动作值：0=无 1=普攻 2=技能。
        /// 复用协议里 inputAttack 这个 int 字段，包布局与模板保持逐字节一致。
        /// </summary>
        private static int ActionOf(int mask)
        {
            if ((mask & Protocol.InputAttack) != 0) return 1;
            return (mask & Protocol.InputSkill) != 0 ? 2 : 0;
        }

        /// <summary>
        /// 清空输入去重缓存。服务端断开时会移除该槽位的输入，重连后若玩家保持
        /// 与断线前相同的按键，不重置哨兵就不会重发，角色会一直不动。
        /// </summary>
        private void ResetInputCache()
        {
            _lastSentDir = -1;
            _lastSentAttack = -1;
            _lastSentYaw = -1;
        }

        private void ClientReceive()
        {
            NetEvent ev;
            while (_client != null && _client.Poll(out ev))
            {
                if (ev.Type == NetEventType.Connected)
                {
                    // 新连接（含断线重连）：清掉旧会话的去重缓存，保证下一帧重发当前输入。
                    _clientConnected = true;
                    ResetInputCache();
                    Sloth.Host.log("[net] connected, request loading");
                    _client.Send(Protocol.PackC2S(Protocol.CmdLoading, 0, 0, 0, 0));
                }
                else if (ev.Type == NetEventType.Disconnected)
                {
                    Sloth.Host.log("[net] disconnected conv=" + ev.Conv + ", reconnect in " +
                                 ReconnectInterval + "s");
                    DisposeClient();
                    // 旧会话的命令帧不能跨重连继续消费，等新 loading 重建后再模拟。
                    _recvCommands.Clear();
                    ServerFrameId = 0;
                    ResetInputCache();
                    _reconnectTimer = ReconnectInterval;
                }
                else if (ev.Type == NetEventType.Message && ev.Data != null)
                {
                    int kind = S2CKind(ev.Data);
                    if (kind == Protocol.S2CCmdLoading)
                    {
                        var entities = new List<Protocol.Entity>(MaxEntities);
                        int n = Protocol.UnpackLoading(ev.Data, out Protocol.LoadingInfo info,
                                                       entities, MaxEntities);
                        if (n >= 0) HandleLoading(info, entities);
                    }
                    else if (kind == Protocol.S2CCmdCommand)
                    {
                        _recvCommands.Enqueue(ev.Data);
                    }
                }
            }
        }

        private static int S2CKind(byte[] data)
        {
            // 只窥探首元素，避免为分派命令码把整个命令帧解析成一棵值树。
            return MsgPack.TryPeekFirstInt(data, out int kind) ? kind : -1;
        }

        /// <summary>模板 handle_loading：按快照重建世界，再告知服务端本地玩家加入。</summary>
        private void HandleLoading(Protocol.LoadingInfo info, List<Protocol.Entity> entities)
        {
            LocalSlot = info.Conv;
            ServerFrameId = info.FrameId;
            _recvCommands.Clear();
            ResetInputCache();   // 服务端此刻没有本槽位的输入，必须重发一次

            _world.ResetForLoading();
            _world.NextEntityId = info.NextEntityId;
            _world.RandomSeed = info.Seed;
            _world.Rng?.Dispose();
            _world.Rng = new Lcg((ulong)(uint)info.Seed);
            _world.Rng.State = (ulong)info.RandomState;
            _world.EnemyQuotaRemaining = info.EnemyQuota;
            _world.NextEnemySpawnIdx = info.NextSpawnIdx;
            _world.Kills = info.Kills;
            _world.FrameId = info.FrameId;

            _world.Map.PlayerSpawn(out Fp spawnX, out Fp spawnY);
            LevelMap.SpawnDef[] enemyDefs = _world.Map.EnemyDefs();

            for (int i = 0; i < entities.Count; i++)
            {
                Protocol.Entity e = entities[i];
                if (e.Type == Protocol.S2CTypePlayer)
                {
                    CharacterDef def = CharacterCatalog.Get(e.PlayerCharId);
                    var player = new PlayerComponent(e.Id, def, spawnX, spawnY)
                    {
                        Slot = e.PlayerConv,
                        Nickname = e.Nickname,
                    };
                    ActorSystem.RestoreState(player, e.PositionX, e.PositionY, (int)e.Hp,
                                             e.InvulnTicks, e.KnockbackTicks, e.KnockbackVx, e.KnockbackVy);
                    _world.Players.Add(player);
                }
                else if (e.Type == Protocol.S2CTypeEnemy && enemyDefs.Length > 0)
                {
                    int idx = (int)e.AiType;
                    if (idx < 0 || idx >= enemyDefs.Length) idx = 0;
                    var enemy = new EnemyComponent(e.Id, enemyDefs[idx], idx);
                    ActorSystem.RestoreState(enemy, e.PositionX, e.PositionY, (int)e.Hp,
                                             e.InvulnTicks, e.KnockbackTicks, e.KnockbackVx, e.KnockbackVy);
                    EnemySystem.RestoreState(enemy, e.AiState, e.AiTimer, e.AiTargetX, e.AiTargetY,
                                             e.AiAttackTimer, e.TargetGx, e.TargetGy,
                                             e.PathIndex, e.PathDirty != 0, e.RepathCooldown, e.Path);
                    _world.Enemies.Add(enemy);
                }
                // S2C_TYPE_NORMAL（子弹）不进客户端：双方由同一输入确定性生成。
            }

            // 客户端从这一帧起与服务端跑同一套 Step（含刷怪维持与结算）
            _world.BeginNetworkSession();

            Sloth.Host.log("[net] handle_loading frame=" + info.FrameId + " conv=" + info.Conv +
                         " players=" + _world.Players.Count + " enemies=" + _world.Enemies.Count);

            _client.Send(Protocol.PackC2S(Protocol.CmdPlayerJoin,
                                          spawnX, spawnY, 0, 0, _app.SelectedCharId,
                                          nickname: _app.SelectedNickname));
        }

        // ============================================================
        // 服务端收包
        // ============================================================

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

        public void Dispose()
        {
            _disposed = true;
            // 模板退出场景时统一落盘帧同步校验记录（只写有记录的端）。
            WriteChecksumLog();
            _client?.Dispose();
            _server?.Dispose();
            _client = null;
            _server = null;
            _connections.Clear();
            _inputsBySlot.Clear();
            _pendingJoins.Clear();
            _pendingLeaves.Clear();
            _commands.Clear();
            _snapshots.Clear();
            _recvCommands.Clear();
        }

        /// <summary>
        /// 与模板 game_scene.cpp 的退出逻辑一致：
        /// 表头 frame/checksum/inputs/entities，Tab 分隔；没有记录则不生成文件。
        /// 联调后可直接 diff checksum_log_server.txt 与 checksum_log.txt。
        /// </summary>
        private void WriteChecksumLog()
        {
            if (_checksumRecords.Count == 0) return;
            try
            {
                var sb = new System.Text.StringBuilder(_checksumRecords.Count * 96);
                sb.Append("frame\tchecksum\tinputs\tentities\n");
                for (int i = 0; i < _checksumRecords.Count; i++)
                {
                    ChecksumRecord r = _checksumRecords[i];
                    sb.Append(r.FrameId).Append('\t')
                      .Append(r.Checksum).Append('\t')
                      .Append(r.Inputs).Append('\t')
                      .Append(r.Entities).Append('\n');
                }
                System.IO.File.WriteAllText(_cfg.LogTag, sb.ToString());
                Sloth.Host.log("[net] checksum log written: " + _cfg.LogTag +
                             " records=" + _checksumRecords.Count);
            }
            catch (Exception ex)
            {
                Sloth.Host.log("[net] checksum log FAILED: " + ex.Message);
            }
        }
    }
}
