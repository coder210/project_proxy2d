using JoyGame.Components;
using JoyGame.Config;
using JoyGame.Runtime;

namespace JoyGame.Systems
{
    /// <summary>敌人追击最近的存活玩家并做接触伤害（位移全程 fp 运算）。</summary>
    internal static class EnemySystem
    {
        private static readonly long Epsilon = Fixed.FromFloat(0.001f);

        public static void Update(PlayState s, float dt)
        {
            long tick = Fixed.FromFloat(dt);
            long touch = Fixed.FromFloat(GameConfig.PlayerRadius + GameConfig.EnemyRadius);

            for (int i = 0; i < s.Enemies.Count; i++)
            {
                Enemy e = s.Enemies[i];
                Player target = NearestAlivePlayer(s, e.Pos.X, e.Pos.Y);
                if (target == null) continue;

                long dx = Fixed.Sub(target.Pos.X, e.Pos.X);
                long dy = Fixed.Sub(target.Pos.Y, e.Pos.Y);
                long len = Fixed.Sqrt(Fixed.Add(Fixed.Mul(dx, dx), Fixed.Mul(dy, dy)));

                if (len > Epsilon)
                {
                    long step = Fixed.Mul(e.Speed, tick);
                    e.Pos.X = Fixed.Add(e.Pos.X, Fixed.Div(Fixed.Mul(dx, step), len));
                    e.Pos.Y = Fixed.Add(e.Pos.Y, Fixed.Div(Fixed.Mul(dy, step), len));
                }

                if (len < touch)
                {
                    target.Hp -= GameConfig.EnemyContactDamage;
                }
            }
        }

        private static Player NearestAlivePlayer(PlayState s, long x, long y)
        {
            Player best = null;
            long bestDist = 0;

            for (int i = 0; i < s.Players.Count; i++)
            {
                Player p = s.Players[i];
                if (!p.Alive) continue;

                long dx = Fixed.Sub(p.Pos.X, x);
                long dy = Fixed.Sub(p.Pos.Y, y);
                long d = Fixed.Add(Fixed.Mul(dx, dx), Fixed.Mul(dy, dy));

                if (best == null || d < bestDist)
                {
                    best = p;
                    bestDist = d;
                }
            }
            return best;
        }
    }
}
