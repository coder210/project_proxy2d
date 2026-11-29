using JoyGame.Components;

namespace JoyGame.Systems
{
    /// <summary>input_consume_leave_system：按 conv 移除玩家。</summary>
    internal static class PlayerLeaveSystem
    {
        public static void Apply(PlayState s)
        {
            NetComponent net = s.Net;
            for (int i = 0; i < net.NumLeaves; i++)
            {
                int conv = net.Leaves[i].Conv;
                Player player = s.FindPlayer(conv);
                if (player == null) continue;
                s.Players.Remove(player);
                if (ReferenceEquals(s.Player, player)) s.Player = null;
            }
            net.NumLeaves = 0;
        }
    }
}
