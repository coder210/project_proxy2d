using JoyGame.Components;
using JoyGame.Config;
using JoyGame.Net;
using JoyGame.Runtime;

namespace JoyGame.Systems
{
    /// <summary>
    /// input_consume_join_system：按 conv 创建玩家。
    /// 该 conv 已存在（客户端已由加载快照创建）时不重复创建。
    /// </summary>
    internal static class PlayerJoinSystem
    {
        public static void Apply(PlayState s)
        {
            NetComponent net = s.Net;
            for (int i = 0; i < net.NumJoins; i++)
            {
                Protocol.PlayerJoin join = net.Joins[i];

                if (s.FindPlayer(join.Conv) != null) continue;

                CharacterDef def = CharacterCatalog.Get(join.CharId);
                var player = new Player(join.PositionX, join.PositionY)
                {
                    Id = s.Global.NextEntityId++,
                    Conv = join.Conv,
                    CharId = join.CharId,
                    Hp = (int)def.MaxHealth,
                    MaxHp = (int)def.MaxHealth,
                    Speed = Fixed.FromFloat(def.Speed),
                    FireIntervalTicks = System.Math.Max(
                        1, (int)System.Math.Round(def.FireInterval / GameConfig.FixedTimestep)),
                };

                s.Players.Add(player);
                if (player.Conv == s.LocalConv) s.Player = player;
                Joy.Host.log("[net] creating player conv=" + player.Conv + " id=" + player.Id);
            }
            net.NumJoins = 0;
        }
    }
}
