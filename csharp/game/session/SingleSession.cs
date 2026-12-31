using ProjectProxy2D.Config;
using ProjectProxy2D.Game.Components;
using ProjectProxy2D.Net;
using ProjectProxy2D.Scenes;

namespace ProjectProxy2D.Game.Session
{
    /// <summary>
    /// 单机模式：权威 + 本地玩家 + 不建链。
    /// 本文件从头到尾就是单机的全部流程，没有「如果是服务器就……」的判断。
    /// </summary>
    internal sealed class SingleSession : SessionPeer
    {
        private readonly System.Collections.Generic.Queue<byte[]> _recvCommands =
            new System.Collections.Generic.Queue<byte[]>();
        private readonly System.Collections.Generic.List<Protocol.PlayerInput> _packInputs =
            new System.Collections.Generic.List<Protocol.PlayerInput>(MaxInputs);
        private int _nextFrameId = 1;

        public SingleSession(GameApp app, BattleWorld world) : base(app, world) { }

        public override bool HasLocalPlayer => true;
        public override bool EndOnLocalDeath => true;
        public override bool PauseFreezesSim => true;
        public override bool StartBeacon => false;
        public override bool Authoritative => true;
        public override string LogTag => "checksum_log.txt";
        public override int VisiblePlayerCount => 1;

        public override void Start()
        {
            _world.Start();
            PlayerComponent player = _world.AddLocalPlayer(
                CharacterCatalog.Get(_app.SelectedCharId), _app.SelectedNickname);
            player.Slot = LocalSlot;
        }

        public override void NetworkUpdate(float dt)
        {
            // 单机不建链。
        }

        public override void Tick(int localMask, int localYaw)
        {
            _packInputs.Clear();
            _packInputs.Add(new Protocol.PlayerInput
            {
                Conv = LocalSlot,
                Dir = localMask & Protocol.InputDirMask,
                Attack = ActionOf(localMask),
                YawQ = localYaw,
            });
            int frameId = _nextFrameId++;
            // 与联机共用同一条命令帧管线，只是没有服务端、joins/leaves/checksum 皆空。
            byte[] data = Protocol.PackS2CCommand(frameId, null, null, _packInputs, "");
            _recvCommands.Enqueue(data);
        }

        public override bool ConsumeCommandFrame()
        {
            if (_recvCommands.Count == 0) return false;
            byte[] data = _recvCommands.Dequeue();
            int frameId = UnpackFrame(data, out _);
            if (frameId < 0) return false;
            FrameId = frameId;
            return true;
        }

        public override void AfterStep()
        {
            // 单机不存快照。
        }

        public override void Dispose()
        {
            _recvCommands.Clear();
            WriteChecksumLog();
        }
    }
}
