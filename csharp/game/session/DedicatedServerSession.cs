using ProjectProxy2D.Scenes;

namespace ProjectProxy2D.Game.Session
{
    /// <summary>
    /// 专用服模式：权威 + 无本地玩家 + WebSocket 服务端 + 局域网广播。
    /// 与房主共用 ServerHost 的服务端机制，但自身流程独立、线性，没有本地玩家分支。
    /// </summary>
    internal sealed class DedicatedServerSession : SessionPeer
    {
        private readonly ServerHost _host = new ServerHost();

        public DedicatedServerSession(GameApp app, BattleWorld world) : base(app, world) { }

        public override bool HasLocalPlayer => false;
        public override bool EndOnLocalDeath => false;
        public override bool PauseFreezesSim => false;
        public override bool StartBeacon => true;
        public override bool Authoritative => true;
        public override string LogTag => "checksum_log_server.txt";
        public override int VisiblePlayerCount => _host.ConnectionCount < 1 ? 1 : _host.ConnectionCount;

        public override void Start()
        {
            _world.Start();
            _host.StartServer(_app.Settings.ServerPort);
        }

        public override void NetworkUpdate(float dt)
        {
            _host.Update();
        }

        public override void Tick(int localMask, int localYaw)
        {
            int frameId = _host.NextFrameId++;
            _host.CommitCommandFrame(frameId, _checksums, _world);
            _host.ForwardInputs();
        }

        public override bool ConsumeCommandFrame()
        {
            if (!_host.TryDequeueCommand(out byte[] data)) return false;
            int frameId = UnpackFrame(data, out _);
            if (frameId < 0) return false;
            FrameId = frameId;
            return true;
        }

        public override void AfterStep()
        {
            if (_host.ConnectionCount == 0) return;
            _host.StoreSnapshot(_host.NextFrameId - 1, _world);
        }

        public override void Dispose()
        {
            _host.Dispose();
            WriteChecksumLog();
        }
    }
}
