using ProjectProxy2D.Scenes;

namespace ProjectProxy2D.Game.Session
{
    /// <summary>
    /// 唯一的模式分流处：按 GameModeKind 选出对应的会话类，此后全程无模式判断。
    /// 单机 / 房主 / 专用服 / 客户端各自的完整流程都在自己的类里，顺着往下读即可。
    /// </summary>
    internal static class FrameSyncSession
    {
        public static SessionPeer Create(GameApp app, BattleWorld world, GameModeKind mode)
        {
            switch (mode)
            {
                case GameModeKind.Single: return new SingleSession(app, world);
                case GameModeKind.Host: return new HostSession(app, world);
                case GameModeKind.Client: return new ClientSession(app, world);
                case GameModeKind.Server: return new DedicatedServerSession(app, world);
                default: return new SingleSession(app, world);
            }
        }
    }
}
