using System.Collections.Generic;
using ProjectProxy2D.Config;
using ProjectProxy2D.Net;
using ProjectProxy2D.Numerics;
using ProjectProxy2D.Scenes;
using ProjectProxy2D.World;

using ProjectProxy2D.Game.Snapshot;
namespace ProjectProxy2D.Game.Session
{
    /// <summary>
    /// 客户端模式：非权威 + 本地玩家 + WebSocket 客户端。
    /// 建链/重连、发 loading 与上报输入、收快照重建世界、按命令帧锁步模拟并校验指纹。
    /// 本文件从头到尾就是客户端的全部流程，没有模式判断。
    /// </summary>
    internal sealed class ClientSession : SessionPeer
    {
        private const int MaxEntities = 512;
        /// <summary>断线后重试间隔（秒）。挂钟时间，用 float，不进锁步。</summary>
        private const float ReconnectInterval = 1.0f;
        /// <summary>单次建链超时（秒）：超时未收到 Connected 就销毁重试。</summary>
        private const float ConnectTimeout = 5.0f;

        private NetClient _client;
        private readonly Queue<byte[]> _recvCommands = new Queue<byte[]>();
        private readonly List<Protocol.Entity> _loadingEntities =
            new List<Protocol.Entity>(MaxEntities);
        /// <summary>客户端最后一次 loading 快照帧号（用于丢弃过期命令帧）。</summary>
        private int _serverFrameId;

        private int _lastSentDir = -1;
        private int _lastSentAttack = -1;
        private int _lastSentYaw = -1;

        private float _reconnectTimer;
        private float _connectTimeout;
        private bool _clientConnected;
        private bool _disposed;

        public ClientSession(GameApp app, BattleWorld world) : base(app, world) { }

        public override bool HasLocalPlayer => true;
        public override bool EndOnLocalDeath => false;
        public override bool PauseFreezesSim => false;
        public override bool StartBeacon => false;
        public override bool Authoritative => false;
        public override string LogTag => "checksum_log.txt";
        public override int VisiblePlayerCount => 1;

        public override void Start()
        {
            ConnectClient();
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

        public override void NetworkUpdate(float dt)
        {
            if (_client != null)
            {
                _client.Update();
                ClientReceive();
            }
            UpdateClientLink(dt);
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

        public override void Tick(int localMask, int localYaw)
        {
            SendInput(localMask, localYaw);
        }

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

        /// <summary>清空输入去重缓存。服务端断开时会移除该槽位的输入，重连后若玩家保持
        /// 与断线前相同的按键，不重置哨兵就不会重发，角色会一直不动。</summary>
        private void ResetInputCache()
        {
            _lastSentDir = -1;
            _lastSentAttack = -1;
            _lastSentYaw = -1;
        }

        /// <summary>客户端只有取到命令帧才模拟；丢弃 loading 帧及更早，模拟前校验指纹。</summary>
        public override bool ConsumeCommandFrame()
        {
            if (_recvCommands.Count == 0) return false;

            byte[] data = _recvCommands.Dequeue();
            int frameId = UnpackFrame(data, out string checksum);
            if (frameId < 0) return false;
            if (frameId <= _serverFrameId) return false;

            // 模拟前校验：客户端世界此时应与服务端打包该帧时的状态完全一致。
            _checksums.VerifyClient(frameId, checksum, _world, _frameInputs);

            FrameId = frameId;
            return true;
        }

        public override void AfterStep()
        {
            // 客户端不存快照。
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
                    _serverFrameId = 0;
                    ResetInputCache();
                    _reconnectTimer = ReconnectInterval;
                }
                else if (ev.Type == NetEventType.Message && ev.Data != null)
                {
                    int kind = S2CKind(ev.Data);
                    if (kind == Protocol.S2CCmdLoading)
                    {
                        int n = Protocol.UnpackLoading(ev.Data, out Protocol.LoadingInfo info,
                                                       _loadingEntities, MaxEntities);
                        if (n >= 0) HandleLoading(info, _loadingEntities);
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
            _serverFrameId = info.FrameId;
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
                    _world.Players.Add(SnapshotMapper.RestorePlayer(e, def, spawnX, spawnY));
                }
                else if (e.Type == Protocol.S2CTypeEnemy && enemyDefs.Length > 0)
                {
                    _world.Enemies.Add(SnapshotMapper.RestoreEnemy(e, enemyDefs));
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

        public override void Dispose()
        {
            _disposed = true;
            DisposeClient();
            _recvCommands.Clear();
            WriteChecksumLog();
        }
    }
}
