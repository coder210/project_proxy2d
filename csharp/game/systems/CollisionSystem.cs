using ProjectProxy2D.Game.Components;
using ProjectProxy2D.Game.Rules;
using ProjectProxy2D.World;

namespace ProjectProxy2D.Game.Systems
{
    /// <summary>
    /// 模板 collision_system：帧末兜底，把意外嵌进墙格的玩家/敌人按最小渗透方向推出。
    /// 注册在 separation 之后：分离/击退/寻路万一推入墙格，这里再纠正，保证任何逻辑帧末都不穿墙。
    /// 纯定点、遍历顺序固定，两端逐位一致；只调用纯规则，不调用其它 System。
    /// </summary>
    internal static class CollisionSystem
    {
        public static void ResolveWallCollisions(BattleWorld world)
        {
            LevelMap map = world.Map;
            for (int i = 0; i < world.Players.Count; i++) PushOutOfWalls(world.Players[i], map);
            for (int i = 0; i < world.Enemies.Count; i++) PushOutOfWalls(world.Enemies[i], map);
        }

        private static void PushOutOfWalls(ActorComponent a, LevelMap map)
        {
            Fp eps = Sloth.Math.Fixed.FromFloat(0.001f);
            Fp one = Sloth.Math.Fixed.One();
            Fp half = Sloth.Math.Fixed.FromFloat(0.5f);

            for (int pass = 0; pass < 8; pass++)
            {
                if (!MovementRules.Blocked(a, map, a.X, a.Y)) return;

                Fp x0 = a.X;
                Fp y0 = a.Y;
                Fp x1 = Sloth.Math.Fixed.Add(x0, a.Width);
                Fp y1 = Sloth.Math.Fixed.Add(y0, a.Height);
                int gx0 = Sloth.Math.Fixed.FloorToInt(x0);
                int gx1 = Sloth.Math.Fixed.FloorToInt(Sloth.Math.Fixed.Sub(x1, eps));
                int gy0 = Sloth.Math.Fixed.FloorToInt(y0);
                int gy1 = Sloth.Math.Fixed.FloorToInt(Sloth.Math.Fixed.Sub(y1, eps));

                bool pushed = false;
                for (int gy = gy0; gy <= gy1 && !pushed; gy++)
                {
                    for (int gx = gx0; gx <= gx1 && !pushed; gx++)
                    {
                        bool blocked = gx < 0 || gy < 0 || gx >= map.Width || gy >= map.Height
                                       || map.Collidable(gx, gy);
                        if (!blocked) continue;

                        Fp tx0 = Sloth.Math.Fixed.FromInt(gx);
                        Fp ty0 = Sloth.Math.Fixed.FromInt(gy);
                        Fp tx1 = Sloth.Math.Fixed.Add(tx0, one);
                        Fp ty1 = Sloth.Math.Fixed.Add(ty0, one);

                        Fp ox = Sloth.Math.Fixed.Sub(Sloth.Math.Fixed.Min(x1, tx1),
                                                     Sloth.Math.Fixed.Max(x0, tx0));
                        Fp oy = Sloth.Math.Fixed.Sub(Sloth.Math.Fixed.Min(y1, ty1),
                                                     Sloth.Math.Fixed.Max(y0, ty0));
                        if (ox <= 0 || oy <= 0) continue;

                        if (ox < oy)
                        {
                            Fp acx = Sloth.Math.Fixed.Add(x0, Sloth.Math.Fixed.Mul(a.Width, half));
                            Fp tcx = Sloth.Math.Fixed.Add(tx0, half);
                            Fp shift = acx < tcx
                                ? Sloth.Math.Fixed.Sub(0, ox)
                                : ox;
                            a.X = Sloth.Math.Fixed.Add(a.X, shift);
                        }
                        else
                        {
                            Fp acy = Sloth.Math.Fixed.Add(y0, Sloth.Math.Fixed.Mul(a.Height, half));
                            Fp tcy = Sloth.Math.Fixed.Add(ty0, half);
                            Fp shift = acy < tcy
                                ? Sloth.Math.Fixed.Sub(0, oy)
                                : oy;
                            a.Y = Sloth.Math.Fixed.Add(a.Y, shift);
                        }
                        pushed = true;
                    }
                }
                if (!pushed) return;
            }
        }
    }
}
