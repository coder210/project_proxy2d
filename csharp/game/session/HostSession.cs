using ProjectProxy2D.Config;
using ProjectProxy2D.Net;
using ProjectProxy2D.Scenes;

namespace ProjectProxy2D.Game.Session
{
    /// <summary>
    /// 房主模式：权威 + 本地玩家 + WebSocket 服务端 + 局域网广播。
    /// 本文件从头到尾就是房主的全部流程，没有模式判断。
    /// </summary>
    internal sealed class HostSession : SessionPeer
    {
        private readonly ServerHost _host = new ServerHost();

        public HostSession(GameApp app, BattleWorld world) : base(app, world) { }

        public override bool HasLocalPlayer => true;
        public override bool EndOnLocalDeath => false;
        public override bool PauseFreezesSim => false;
        public override bool StartBeacon => true;
        public override bool Authoritative => true;
        public override string LogTag => "checksum_log_server.txt";
        public override int VisiblePlayerCount => 1 + _host.ConnectionCount;

        public override void Start()
        {
            _world.Start();
            _host.StartServer(_app.Settings.ServerPort);
            _world.Map.PlayerSpawn(out Fp joinX, out Fp joinY);
            _host.InjectLocalJoin(LocalSlot, joinX, joinY,
                                  _app.SelectedCharId, _app.SelectedNickname);
        }

        public override void NetworkUpdate(float dt)
        {
            _host.Update();
        }

        public override void Tick(int localMask, int localYaw)
        {
            _host.SetLocalInput(new Protocol.PlayerInput
            {
                Conv = LocalSlot,
                Dir = localMask & Protocol.InputDirMask,
                Attack = ActionOf(localMask),
                YawQ = localYaw,
            });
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
