using ProjectProxy2D.Game;
using ProjectProxy2D.Net;

namespace ProjectProxy2D.Scenes
{
    /// <summary>
    /// 房主/专用服的局域网房间广播（模板 GameScene::init / Update 的广播节流部分）。
    /// 只有 Transport == Server 的端启动；进入游戏场景才广播，因此房间在选完角色/关卡后才出现在大厅。
    /// 每 200ms 刷新一次人数并驱动 LanDiscovery，真正发包由 LanDiscovery 内部 1s 间隔控制。
    /// </summary>
    internal sealed class LanBeaconHost
    {
        private const float RefreshInterval = 0.2f;
        private float _timer;
        private bool _active;

        /// <summary>按模式决定是否起广播；返回是否启动成功。</summary>
        public bool Start(NetModeConfig cfg, string nickname, int port, int level)
        {
            if (cfg.Transport != NetTransport.Server) return false;

            string roomName = (nickname ?? "玩家") + "的房间";
            bool ok = LanDiscovery.Get().StartBeacon(
                roomName, port, level, LanDiscovery.RoomMaxPlayers);
            _active = true;
            _timer = 0f;
            Sloth.Host.log("[lobby] beacon " + (ok ? "start" : "FAILED") +
                         " name=" + roomName + " port=" + port + " map=" + level);
            return ok;
        }

        /// <summary>每渲染帧调用：暂停时也继续广播，房间不会从大厅消失。</summary>
        public void Update(float dt, int visiblePlayerCount)
        {
            if (!_active || !LanDiscovery.Get().BeaconActive) return;
            _timer -= dt;
            if (_timer > 0f) return;
            _timer = RefreshInterval;
            LanDiscovery.Get().SetBeaconPlayers(visiblePlayerCount);
            LanDiscovery.Get().Update();
        }

        public void Stop()
        {
            LanDiscovery.Get().StopBeacon();
            _active = false;
            _timer = 0f;
        }
    }
}
