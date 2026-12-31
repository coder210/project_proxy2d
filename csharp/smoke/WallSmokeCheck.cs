using System;
using ProjectProxy2D.Config;
using ProjectProxy2D.Game;
using ProjectProxy2D.Game.Components;
using ProjectProxy2D.Game.Rules;
using ProjectProxy2D.Game.Systems;
using ProjectProxy2D.World;

namespace ProjectProxy2D.Smoke
{
    /// <summary>
    /// 击退贴墙穿墙回归（只在 PROXY2D_WALL_SMOKE=1 下运行）：
    /// 敌人被击退到墙边后，击退/分离/寻路三条位移链路都不得把碰撞盒送进墙格。
    /// 全部用内存合成地图 + 固定种子，不依赖关卡资源与随机运行。
    /// </summary>
    internal static class WallSmokeCheck
    {
        internal static bool Passed { get; private set; }
        internal static string Detail { get; private set; } = "not-run";

        private static readonly Fp One = Sloth.Math.Fixed.One();
        private static readonly Fp KnockSpeed = Sloth.Math.Fixed.FromFloat(10f);

        internal static void Run()
        {
            string stage = "init";
            try
            {
                stage = "knockback-only";
                CheckKnockbackOnly();

                stage = "knockback-separation";
                CheckKnockbackSeparation();

                stage = "follow-path-corner";
                CheckFollowPathCorner();

                stage = "fuzz-full-step";
                CheckFuzzFullStep();

                stage = "manifest-and-fallback";
                CheckManifestAndFallback();

                Passed = true;
                Detail = "knockback=ok separation=ok follow-path=ok fuzz=ok manifest+collision=ok";
                Sloth.Host.log("[wall-smoke] PASS " + Detail);
                Sloth.Host.set_exit_code(0);
            }
            catch (Exception ex)
            {
                Passed = false;
                Detail = stage + ": " + ex.Message;
                Sloth.Host.log("[wall-smoke] FAIL " + Detail);
                Sloth.Host.set_exit_code(1);
            }
        }

        /// <summary>仅击退：单敌人贴墙被推向墙，碰撞盒不得进入墙格。</summary>
        private static void CheckKnockbackOnly()
        {
            LevelMap map = MakeMap(8, 8);
            WallColumn(map, 4, 0, 8);
            EnemyComponent e = MakeEnemy(1, 3.34375f, 3.2f);
            CombatRules.ApplyKnockback(e, One, 0, KnockSpeed, 18);

            for (int i = 0; i < 40; i++)
            {
                MovementRules.TickKnockback(e, map);
                Check(!MovementRules.Blocked(e, map, e.X, e.Y),
                      "knockback-only penetrated wall at tick " + i +
                      " x=" + FpFloat(e.X) + " y=" + FpFloat(e.Y));
            }
        }

        /// <summary>击退 + 敌人分离：贴墙敌人被另一只挤向墙，分离不得推进墙。</summary>
        private static void CheckKnockbackSeparation()
        {
            BattleWorld world = MakeWorld(8, 8);
            WallColumn(world.Map, 4, 0, 8);
            EnemyComponent a = AddEnemy(world, 3.34375f, 3.2f);   // 右缘紧贴墙
            EnemyComponent b = AddEnemy(world, 2.95f, 3.22f);     // 与 a 在 X 轴浅重叠
            CombatRules.ApplyKnockback(a, One, 0, KnockSpeed, 18);
            CombatRules.ApplyKnockback(b, 0, One,
                Sloth.Math.Fixed.FromFloat(2f), 5);

            for (int i = 0; i < 40; i++)
            {
                MovementRules.TickKnockback(a, world.Map);
                MovementRules.TickKnockback(b, world.Map);
                SeparationSystem.SeparateEnemies(world);
                Check(!MovementRules.Blocked(a, world.Map, a.X, a.Y),
                      "separation pushed A into wall at tick " + i +
                      " x=" + FpFloat(a.X) + " y=" + FpFloat(a.Y));
                Check(!MovementRules.Blocked(b, world.Map, b.X, b.Y),
                      "separation pushed B into wall at tick " + i +
                      " x=" + FpFloat(b.X) + " y=" + FpFloat(b.Y));
            }
        }

        /// <summary>击退后残留小数 Y：追击沿墙拐角移动不得擦进墙格。</summary>
        private static void CheckFollowPathCorner()
        {
            LevelMap map = MakeMap(8, 8);
            WallColumn(map, 4, 5, 8);      // (4,4) 可走，(4,5) 是墙
            EnemyComponent e = MakeEnemy(1, 3.34375f, 4.6f);
            e.TargetX = Sloth.Math.Fixed.FromFloat(4.5f);
            e.TargetY = Sloth.Math.Fixed.FromFloat(4.5f);
            e.AiTimer = GameConfig.AiPatrolTimer;
            e.RepathCooldown = 0;

            BattleWorld world = MakeWorld(8, 8);
            for (int i = 0; i < map.Width * map.Height; i++)
                world.Map.Grid[i] = map.Grid[i];

            for (int i = 0; i < 30; i++)
            {
                EnemySystem.Tick(e, world);
                Check(!MovementRules.Blocked(e, world.Map, e.X, e.Y),
                      "follow-path corner clipped wall at tick " + i +
                      " x=" + FpFloat(e.X) + " y=" + FpFloat(e.Y));
            }
        }

        /// <summary>
        /// 确定性随机地图 + 多敌人 + 贴墙击退 + 完整逻辑帧：
        /// 覆盖击退/分离/寻路交错时的所有穿墙组合。
        /// </summary>
        private static void CheckFuzzFullStep()
        {
            const int w = 12, h = 10, seeds = 24, frames = 90;
            for (int seed = 1; seed <= seeds; seed++)
            {
                uint rng = (uint)(seed * 2654435761u);
                BattleWorld world = MakeWorld(w, h);
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        rng = Next(ref rng);
                        world.Map.Grid[y * w + x] =
                            (x == 0 || y == 0 || x == w - 1 || y == h - 1) ||
                            (rng % 100u) < 22u ? '#' : '.';
                    }
                }

                // 在可通行格心附近放 3 只敌人，随后抽查合法初值。
                for (int k = 0; k < 3; k++)
                {
                    for (int tries = 0; tries < 40; tries++)
                    {
                        rng = Next(ref rng);
                        int gx = 1 + (int)(rng % (uint)(w - 2));
                        rng = Next(ref rng);
                        int gy = 1 + (int)(rng % (uint)(h - 2));
                        if (world.Map.Collidable(gx, gy)) continue;
                        EnemyComponent e = AddEnemy(world, gx + 0.171875f, gy + 0.1875f);
                        if (MovementRules.Blocked(e, world.Map, e.X, e.Y))
                        {
                            world.Enemies.RemoveAt(world.Enemies.Count - 1);
                            continue;
                        }
                        rng = Next(ref rng);
                        int dir = (int)(rng % 4u);
                        Fp ux = dir == 2 ? One : (dir == 1 ? Sloth.Math.Fixed.Sub(0, One) : 0);
                        Fp uy = dir == 0 ? One : (dir == 3 ? Sloth.Math.Fixed.Sub(0, One) : 0);
                        CombatRules.ApplyKnockback(e, ux, uy, KnockSpeed, 18);
                        break;
                    }
                }

                for (int f = 0; f < frames; f++)
                {
                    world.Step();
                    for (int k = 0; k < world.Enemies.Count; k++)
                    {
                        EnemyComponent e = world.Enemies[k];
                        Check(!MovementRules.Blocked(e, world.Map, e.X, e.Y),
                              "fuzz seed=" + seed + " frame=" + f + " enemy#" + e.Id +
                              " x=" + FpFloat(e.X) + " y=" + FpFloat(e.Y));
                    }
                }
                world.Dispose();
            }
        }

        /// <summary>
        /// 声明式清单 + 帧末碰撞兜底：
        /// 系统按阶段/顺序装配，且被强塞进墙格的实体经 collision_system 推出。
        /// </summary>
        private static void CheckManifestAndFallback()
        {
            BattleWorld world = MakeWorld(8, 8);
            string[] expected = {
                "spawn_initial", "begin_tick", "player_system", "combat_system",
                // "enemy_system", // 临时禁用：联机敌人 AI 不同步（见 BattleWorld.RegisterSystems）
                "bullet_system", "knockback_system",
                "separation_system", "collision_system", "cleanup_system",
                "enemy_maintain", "evaluate_result",
            };
            Check(world.Systems.Count == expected.Length,
                  "manifest system count mismatch: " + world.Systems.Count);
            for (int i = 0; i < expected.Length; i++)
            {
                Check(world.Systems[i].Name == expected[i],
                      "manifest order mismatch at " + i + ": " + world.Systems[i].Name);
            }

            WallColumn(world.Map, 4, 0, 8);
            EnemyComponent e = AddEnemy(world, 3.7f, 3.2f);   // 右缘 4.35625，已嵌进墙格 4
            Check(MovementRules.Blocked(e, world.Map, e.X, e.Y), "fixture not embedded");
            CollisionSystem.ResolveWallCollisions(world);
            Check(!MovementRules.Blocked(e, world.Map, e.X, e.Y),
                  "collision fallback did not push actor out of wall: x=" + FpFloat(e.X));
        }

        private static uint Next(ref uint s)
        {
            s ^= s << 13;
            s ^= s >> 17;
            s ^= s << 5;
            return s;
        }

        private static LevelMap MakeMap(int w, int h)
        {
            var map = new LevelMap { Width = w, Height = h };
            for (int i = 0; i < w * h; i++) map.Grid[i] = '.';
            return map;
        }

        /// <summary>BattleWorld 构造会加载真实关卡，这里覆盖为合成格网以隔离测试。</summary>
        private static BattleWorld MakeWorld(int w, int h)
        {
            var world = new BattleWorld(1, 12345);
            world.Map.Width = w;
            world.Map.Height = h;
            for (int i = 0; i < w * h; i++) world.Map.Grid[i] = '.';
            world.Enemies.Clear();
            world.Players.Clear();
            world.Bullets.Clear();
            return world;
        }

        private static void WallColumn(LevelMap map, int col, int row0, int row1)
        {
            for (int y = row0; y < row1; y++) map.Grid[y * map.Width + col] = '#';
        }

        private static EnemyComponent MakeEnemy(int id, float x, float y)
        {
            var e = new EnemyComponent(id, new LevelMap.SpawnDef
            {
                X = Sloth.Math.Fixed.FromFloat(x),
                Y = Sloth.Math.Fixed.FromFloat(y),
                PatrolRadius = Sloth.Math.Fixed.FromFloat(3f),
                DetectRadius = Sloth.Math.Fixed.FromFloat(6f),
                AttackRadius = Sloth.Math.Fixed.FromFloat(1.5f),
            }, 0);
            e.X = Sloth.Math.Fixed.FromFloat(x);
            e.Y = Sloth.Math.Fixed.FromFloat(y);
            e.PrevX = e.X;
            e.PrevY = e.Y;
            return e;
        }

        private static EnemyComponent AddEnemy(BattleWorld world, float x, float y)
        {
            EnemyComponent e = MakeEnemy(world.NextEntityId++, x, y);
            world.Enemies.Add(e);
            return e;
        }

        private static float FpFloat(Fp v) => Sloth.Math.Fixed.ToFloat(v);

        private static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }
    }
}
