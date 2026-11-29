using JoyGame.Components;
using JoyGame.Config;
using JoyGame.Runtime;

namespace JoyGame.Systems
{
    /// <summary>
    /// 子弹推进 + 命中判定（照抄 systems/bullet_system.h 的要点）：
    /// 位移 fp_mul(v, dt)，寿命按 life_ticks 递减，出界即销毁；命中扣整数血。
    /// </summary>
    internal static class BulletSystem
    {
        public static void Update(PlayState s, float dt)
        {
            long tick = Fixed.FromFloat(dt);
            long kill = Fixed.FromFloat(GameConfig.BulletKillMargin);
            long minX = Fixed.Sub(Fixed.FromInt(0), kill);
            long minY = Fixed.Sub(Fixed.FromInt(0), kill);
            long maxX = Fixed.Add(Fixed.FromInt(s.App.Width), kill);
            long maxY = Fixed.Add(Fixed.FromInt(s.App.Height), kill);

            for (int i = s.Bullets.Count - 1; i >= 0; i--)
            {
                Bullet b = s.Bullets[i];
                b.Pos.X = Fixed.Add(b.Pos.X, Fixed.Mul(b.Vx, tick));
                b.Pos.Y = Fixed.Add(b.Pos.Y, Fixed.Mul(b.Vy, tick));
                b.LifeTicks--;

                if (b.LifeTicks <= 0 ||
                    b.Pos.X < minX || b.Pos.Y < minY || b.Pos.X > maxX || b.Pos.Y > maxY)
                {
                    s.Bullets.RemoveAt(i);
                }
            }
        }

        public static void ResolveHits(PlayState s)
        {
            long rr = Fixed.FromFloat(GameConfig.EnemyRadius + GameConfig.BulletRadius);
            long rr2 = Fixed.Mul(rr, rr);

            for (int bi = s.Bullets.Count - 1; bi >= 0; bi--)
            {
                Bullet b = s.Bullets[bi];

                for (int ei = s.Enemies.Count - 1; ei >= 0; ei--)
                {
                    Enemy e = s.Enemies[ei];
                    long dx = Fixed.Sub(e.Pos.X, b.Pos.X);
                    long dy = Fixed.Sub(e.Pos.Y, b.Pos.Y);
                    if (Fixed.Add(Fixed.Mul(dx, dx), Fixed.Mul(dy, dy)) > rr2) continue;

                    e.Hp -= b.Damage;
                    s.Bullets.RemoveAt(bi);

                    if (e.Hp <= 0)
                    {
                        s.Enemies.RemoveAt(ei);
                        s.Kills++;
                    }
                    break;
                }
            }
        }
    }
}
