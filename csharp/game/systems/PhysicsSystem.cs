using System.Collections.Generic;

using ProjectProxy2D.Game.Components;
namespace ProjectProxy2D.Game.Systems
{
    /// <summary>
    /// 逻辑帧末尾的实体分离与清理（对应模板 separation_system / Cleanup）。
    /// 只读写传入的 BattleWorld 列表，不持有世界状态。
    /// </summary>
    internal static class PhysicsSystem
    {
        private static readonly Fp Two = Sloth.Math.Fixed.FromInt(2);

        /// <summary>模板 separation_system：两两 AABB，沿渗透更浅的轴对半推开。</summary>
        public static void SeparateEnemies(BattleWorld world)
        {
            List<EnemyComponent> alive = world.AliveEnemiesBuffer;
            alive.Clear();
            for (int i = 0; i < world.Enemies.Count; i++)
            {
                if (!world.Enemies[i].Dead) alive.Add(world.Enemies[i]);
            }

            for (int i = 0; i < alive.Count; i++)
            {
                EnemyComponent a = alive[i];
                Fp ax0 = a.X, ay0 = a.Y;
                Fp ax1 = Sloth.Math.Fixed.Add(a.X, a.Width);
                Fp ay1 = Sloth.Math.Fixed.Add(a.Y, a.Height);

                for (int j = i + 1; j < alive.Count; j++)
                {
                    EnemyComponent b = alive[j];

                    Fp ox = Sloth.Math.Fixed.Sub(Sloth.Math.Fixed.Min(ax1, Sloth.Math.Fixed.Add(b.X, b.Width)), Sloth.Math.Fixed.Max(ax0, b.X));
                    if (ox <= 0) continue;
                    Fp oy = Sloth.Math.Fixed.Sub(Sloth.Math.Fixed.Min(ay1, Sloth.Math.Fixed.Add(b.Y, b.Height)), Sloth.Math.Fixed.Max(ay0, b.Y));
                    if (oy <= 0) continue;

                    if (ox < oy)
                    {
                        Fp half = Sloth.Math.Fixed.Div(ox, Two);
                        Fp acx = Sloth.Math.Fixed.Add(ax0, Sloth.Math.Fixed.Div(a.Width, Two));
                        Fp bcx = Sloth.Math.Fixed.Add(b.X, Sloth.Math.Fixed.Div(b.Width, Two));
                        if (bcx >= acx)
                        {
                            a.X = Sloth.Math.Fixed.Sub(a.X, half);
                            b.X = Sloth.Math.Fixed.Add(b.X, half);
                        }
                        else
                        {
                            a.X = Sloth.Math.Fixed.Add(a.X, half);
                            b.X = Sloth.Math.Fixed.Sub(b.X, half);
                        }
                        ax0 = a.X;
                        ax1 = Sloth.Math.Fixed.Add(a.X, a.Width);
                    }
                    else
                    {
                        Fp half = Sloth.Math.Fixed.Div(oy, Two);
                        Fp acy = Sloth.Math.Fixed.Add(ay0, Sloth.Math.Fixed.Div(a.Height, Two));
                        Fp bcy = Sloth.Math.Fixed.Add(b.Y, Sloth.Math.Fixed.Div(b.Height, Two));
                        if (bcy >= acy)
                        {
                            a.Y = Sloth.Math.Fixed.Sub(a.Y, half);
                            b.Y = Sloth.Math.Fixed.Add(b.Y, half);
                        }
                        else
                        {
                            a.Y = Sloth.Math.Fixed.Add(a.Y, half);
                            b.Y = Sloth.Math.Fixed.Sub(b.Y, half);
                        }
                        ay0 = a.Y;
                        ay1 = Sloth.Math.Fixed.Add(a.Y, a.Height);
                    }
                }
            }
        }

        /// <summary>回收死亡敌人并累计击杀、回收已移除的子弹。</summary>
        public static void Cleanup(BattleWorld world)
        {
            for (int i = world.Enemies.Count - 1; i >= 0; i--)
            {
                if (world.Enemies[i].Dead)
                {
                    world.Enemies.RemoveAt(i);
                    world.Kills++;
                }
            }

            for (int i = world.Bullets.Count - 1; i >= 0; i--)
            {
                if (world.Bullets[i].Removed) world.Bullets.RemoveAt(i);
            }
        }
    }
}
