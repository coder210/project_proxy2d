using System;
using System.Collections.Generic;
using ProjectProxy2D.Config;
using ProjectProxy2D.Net;
using ProjectProxy2D.Scenes;

namespace ProjectProxy2D.Game.Session
{
    /// <summary>
    /// 权威端与客户端会话的共同骨架：持有世界/配置/校验记录器、帧缓冲与公共消费逻辑。
    /// 两端差异（建链、收包、命令帧生产/消费）由 ServerSession / ClientSession 各自实现。
    /// </summary>
    internal abstract class SessionPeer : IDisposable
    {
        protected const int MaxJoins = 32;
        protected const int MaxLeaves = 32;
        protected const int MaxInputs = 64;

        protected readonly GameApp _app;
        protected readonly BattleWorld _world;
        protected readonly NetModeConfig _cfg;
        protected readonly ChecksumRecorder _checksums;

        protected readonly List<Protocol.PlayerJoin> _frameJoins = new List<Protocol.PlayerJoin>();
        protected readonly List<Protocol.PlayerLeave> _frameLeaves = new List<Protocol.PlayerLeave>();
        protected readonly List<Protocol.PlayerInput> _frameInputs = new List<Protocol.PlayerInput>();

        /// <summary>本地玩家连接槽位；单机/房主固定 1，客户端由 loading 下发。</summary>
        public int LocalSlot = 1;
        public int FrameId { get; protected set; }

        protected SessionPeer(GameApp app, BattleWorld world, NetModeConfig cfg,
                              ChecksumRecorder checksums)
        {
            _app = app;
            _world = world;
            _cfg = cfg;
            _checksums = checksums;
        }

        public abstract void Start();
        public abstract void NetworkUpdate(float dt);
        public abstract void Tick(int localMask, int localYaw);
        public abstract bool ConsumeCommandFrame();
        public abstract void AfterStep();
        public abstract int VisiblePlayerCount { get; }
        public abstract void InjectLocalJoin(Fp x, Fp y, int charId, string nickname = null);
        public abstract void Dispose();

        /// <summary>模板 PreUpdate 的 joins → leaves → inputs 消费顺序（两端一致）。</summary>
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

        /// <summary>输入掩码 → C2S 的动作值：0=无 1=普攻 2=技能。</summary>
        protected static int ActionOf(int mask)
        {
            if ((mask & Protocol.InputAttack) != 0) return 1;
            return (mask & Protocol.InputSkill) != 0 ? 2 : 0;
        }

        /// <summary>解包命令帧到 _frameJoins/_frameLeaves/_frameInputs，返回 frameId（&lt;0 表示非法）。</summary>
        protected int UnpackFrame(byte[] data, out string checksum)
        {
            return Protocol.UnpackCommand(data, _frameJoins, MaxJoins,
                                          _frameLeaves, MaxLeaves, _frameInputs, MaxInputs,
                                          out checksum);
        }
    }
}
