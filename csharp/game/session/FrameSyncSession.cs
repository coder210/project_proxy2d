using System;
using ProjectProxy2D.Config;
using ProjectProxy2D.Net;
using ProjectProxy2D.Scenes;

namespace ProjectProxy2D.Game.Session
{
    /// <summary>
    /// 帧同步会话门面（对应模板 network_manager + game_scene_common 的对外入口）。
    /// 自身不实现协议，按 NetModeConfig 把权威端/客户端职责分派给 ServerSession / ClientSession，
    /// 校验和计算与落盘统一交给 ChecksumRecorder。
    ///
    /// 每逻辑帧的固定调用顺序（见 GameScene.LogicTick，不可调换）：
    ///   Tick → ConsumeCommandFrame → ApplyFrame → BattleWorld.Step → AfterStep
    /// 权威端 Tick 内部打包本帧命令并广播；客户端只有取到命令帧才会进入 Step。
    /// </summary>
    internal sealed class FrameSyncSession : IDisposable
    {
        private readonly NetModeConfig _cfg;
        private readonly ChecksumRecorder _checksums = new ChecksumRecorder();
        private readonly SessionPeer _peer;

        public FrameSyncSession(GameApp app, BattleWorld world, NetModeConfig cfg)
        {
            _cfg = cfg;
            _peer = cfg.Transport == NetTransport.Client
                ? new ClientSession(app, world, cfg, _checksums)
                : new ServerSession(app, world, cfg, _checksums);
        }

        public int LocalSlot
        {
            get => _peer.LocalSlot;
            set => _peer.LocalSlot = value;
        }

        public int VisiblePlayerCount => _peer.VisiblePlayerCount;

        public void Start() => _peer.Start();
        public void NetworkUpdate(float dt) => _peer.NetworkUpdate(dt);
        public void Tick(int localMask, int localYaw) => _peer.Tick(localMask, localYaw);
        public bool ConsumeCommandFrame() => _peer.ConsumeCommandFrame();
        public void ApplyFrame() => _peer.ApplyFrame();
        public void AfterStep() => _peer.AfterStep();
        public void InjectLocalJoin(Fp x, Fp y, int charId, string nickname = null) =>
            _peer.InjectLocalJoin(x, y, charId, nickname);

        public void Dispose()
        {
            // 模板退出场景时统一落盘帧同步校验记录（只写有记录的端）。
            _checksums.WriteLog(_cfg.LogTag);
            _peer.Dispose();
        }
    }
}
