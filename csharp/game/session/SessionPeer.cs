using System;
using System.Collections.Generic;
using ProjectProxy2D.Config;
using ProjectProxy2D.Net;
using ProjectProxy2D.Scenes;

namespace ProjectProxy2D.Game.Session
{
    /// <summary>
    /// 所有模式会话的共同骨架：只持有世界/校验记录器/帧缓冲等公共状态与纯工具，
    /// 不含任何模式判断，也不编排流程。
    /// 四种模式（SingleSession / HostSession / DedicatedServerSession / ClientSession）
    /// 各自完整实现一套线性生命周期；场景层只读下面的能力属性，不碰模式配置。
    /// </summary>
    internal abstract class SessionPeer : IDisposable
    {
        protected const int MaxJoins = 32;
        protected const int MaxLeaves = 32;
        protected const int MaxInputs = 64;

        protected readonly GameApp _app;
        protected readonly BattleWorld _world;
        protected readonly ChecksumRecorder _checksums = new ChecksumRecorder();

        protected readonly List<Protocol.PlayerJoin> _frameJoins = new List<Protocol.PlayerJoin>();
        protected readonly List<Protocol.PlayerLeave> _frameLeaves = new List<Protocol.PlayerLeave>();
        protected readonly List<Protocol.PlayerInput> _frameInputs = new List<Protocol.PlayerInput>();

        /// <summary>本地玩家连接槽位；单机/房主固定 1，客户端由 loading 下发。</summary>
        public int LocalSlot = 1;
        public int FrameId { get; protected set; }

        // ── 模式能力：各具体类直接给常量，场景层据此决定建 UI / 结算 / 广播等 ──
        public abstract bool HasLocalPlayer { get; }
        public abstract bool EndOnLocalDeath { get; }
        public abstract bool PauseFreezesSim { get; }
        public abstract bool StartBeacon { get; }
        public abstract bool Authoritative { get; }
        public abstract string LogTag { get; }
        public abstract int VisiblePlayerCount { get; }

        protected SessionPeer(GameApp app, BattleWorld world)
        {
            _app = app;
            _world = world;
        }

        // ── 生命周期：由各模式类按自身顺序线性实现 ──
        public abstract void Start();
        public abstract void NetworkUpdate(float dt);
        public abstract void Tick(int localMask, int localYaw);
        public abstract bool ConsumeCommandFrame();
        public abstract void AfterStep();
        public abstract void Dispose();

        // ── 纯工具：无模式判断 ──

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

        /// <summary>把本端记录的世界指纹落盘；退出时由各模式类的 Dispose 调用。</summary>
        protected void WriteChecksumLog()
        {
            _checksums.WriteLog(LogTag);
        }
    }
}
