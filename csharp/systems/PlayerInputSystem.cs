using JoyGame.Components;
using JoyGame.Net;

namespace JoyGame.Systems
{
    /// <summary>
    /// input_consume_input_system：把本帧输入写到玩家身上。
    /// 每 tick 先把所有玩家清成"无方向 / 不开火"，再套用本帧实际输入 ——
    /// 收集端在没有方向/攻击时不发包，因此"没有输入"就等于"松手/静止"。
    /// </summary>
    internal static class PlayerInputSystem
    {
        public static void Apply(PlayState s)
        {
            for (int i = 0; i < s.Players.Count; i++)
            {
                Player p = s.Players[i];
                p.DirMask = 0;
                p.Attack = false;
            }

            NetComponent net = s.Net;
            for (int i = 0; i < net.NumInputs; i++)
            {
                Protocol.PlayerInput input = net.Inputs[i];
                Player player = s.FindPlayer(input.Conv);
                if (player == null || !player.Alive) continue;
                player.DirMask = input.Dir & Protocol.InputDirMask;
                player.Attack = input.Attack != 0;
            }
            net.NumInputs = 0;
        }
    }
}
