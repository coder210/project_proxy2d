using System.Collections.Generic;
using ProjectProxy2D.Game.Components;
using ProjectProxy2D.Game.Rules;

namespace ProjectProxy2D.Game.Systems
{
    /// <summary>
    /// 模板 separation_system：两两 AABB，沿渗透更浅的轴对半推开。
    /// 位移统一走 MovementRules.Move，撞墙即停；不调用其它 System。
    /// </summary>
    internal static class SeparationSystem
    {
        private static readonly Fp Two = Sloth.Math.Fixed.FromInt(2);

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
                        // 分离位移同样要撞墙即停，避免击退贴墙后把敌人挤进墙格。
                        Fp negHalf = Sloth.Math.Fixed.Sub(0, half);
                        if (bcx >= acx)
                        {
                            MovementRules.Move(a, world.Map, negHalf, 0);
                            MovementRules.Move(b, world.Map, half, 0);
                        }
                        else
                        {
                            MovementRules.Move(a, world.Map, half, 0);
                            MovementRules.Move(b, world.Map, negHalf, 0);
                        }
                        ax0 = a.X;
                        ax1 = Sloth.Math.Fixed.Add(a.X, a.Width);
                    }
                    else
                    {
                        Fp half = Sloth.Math.Fixed.Div(oy, Two);
                        Fp negHalf = Sloth.Math.Fixed.Sub(0, half);
                        Fp acy = Sloth.Math.Fixed.Add(ay0, Sloth.Math.Fixed.Div(a.Height, Two));
                        Fp bcy = Sloth.Math.Fixed.Add(b.Y, Sloth.Math.Fixed.Div(b.Height, Two));
                        if (bcy >= acy)
                        {
                            MovementRules.Move(a, world.Map, 0, negHalf);
                            MovementRules.Move(b, world.Map, 0, half);
                        }
                        else
                        {
                            MovementRules.Move(a, world.Map, 0, half);
                            MovementRules.Move(b, world.Map, 0, negHalf);
                        }
                        ay0 = a.Y;
                        ay1 = Sloth.Math.Fixed.Add(a.Y, a.Height);
                    }
                }
            }
        }
    }
}
