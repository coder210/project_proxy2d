using ProjectProxy2D.Config;
using ProjectProxy2D.Game.Components;
using ProjectProxy2D.Game.Rules;
using ProjectProxy2D.World;

namespace ProjectProxy2D.Game.Systems
{
    /// <summary>
    /// EnemyComponent 的行为：AI 状态机 + A* 追击 + 近战攻击。
    /// 只调用纯规则与读写组件/世界，不调用其它 System。
    /// </summary>
    internal static class EnemySystem
    {
        private static readonly Fp ArriveThreshold = Sloth.Math.Fixed.FromFloat(GameConfig.AiArriveThreshold);
        private static readonly Fp Two = Sloth.Math.Fixed.FromInt(2);

        /// <summary>统一系统入口（对应模板 ai + pathfinding system）：遍历本类实体。</summary>
        public static void TickAll(BattleWorld world)
        {
            for (int i = 0; i < world.Enemies.Count; i++)
                Tick(world.Enemies[i], world);
        }

        public static void Tick(EnemyComponent e, BattleWorld world)
        {
            if (e.Dead) return;
            if (e.AttackTimer > 0) e.AttackTimer--;

            PlayerComponent target = NearestAlivePlayer(e, world, out Fp targetDistSq);
            bool found = target != null && targetDistSq < e.DetectRadiusSq;
            bool inAttack = found && targetDistSq < e.AttackRadiusSq;

            if (inAttack)
            {
                e.AiState = 2;
                e.Path.Clear();
                FaceTowards(e, target);

                // 近战按冷却直接扣血；当前没有独立的近战事件系统。
                if (e.AttackTimer == 0)
                {
                    e.AttackTimer = GameConfig.AttackDuration;
                    CombatRules.TakePlayerDamage(target, GameConfig.EnemyMeleeDamage);
                }
                return;
            }

            if (found)
            {
                e.AiState = 1;
                e.AiTimer = 0;
                FaceTowards(e, target);
                MarkPath(e, Sloth.Math.Fixed.FloorToInt(target.X), Sloth.Math.Fixed.FloorToInt(target.Y));
            }
            else
            {
                e.AiState = 0;
                UpdatePatrol(e, world);
            }

            FollowPath(e, world.Map);
        }

        /// <summary>选出最近的存活玩家，顺带把距离平方带出去，省掉 Tick 里重复计算。</summary>
        private static PlayerComponent NearestAlivePlayer(EnemyComponent e, BattleWorld world, out Fp bestDist)
        {
            PlayerComponent best = null;
            bestDist = 0;

            for (int i = 0; i < world.Players.Count; i++)
            {
                PlayerComponent p = world.Players[i];
                if (p.Dead) continue;

                Fp dist = GeometryRules.DistanceSqTopLeftTo(e, p);
                if (best == null || dist < bestDist)
                {
                    best = p;
                    bestDist = dist;
                }
            }
            return best;
        }

        private static void UpdatePatrol(EnemyComponent e, BattleWorld world)
        {
            e.AiTimer--;
            if (e.AiTimer <= 0)
            {
                uint r1 = world.Rng.Next();
                uint r2 = world.Rng.Next();
                Fp fx = Sloth.Math.Fixed.Sub(Sloth.Math.Fixed.Mul(Sloth.Math.Fixed.FromFraction(r1), Two),
                                             Sloth.Math.Fixed.One());
                Fp fy = Sloth.Math.Fixed.Sub(Sloth.Math.Fixed.Mul(Sloth.Math.Fixed.FromFraction(r2), Two),
                                             Sloth.Math.Fixed.One());
                e.TargetX = Sloth.Math.Fixed.Add(e.SpawnCenterX, Sloth.Math.Fixed.Mul(e.PatrolRadius, fx));
                e.TargetY = Sloth.Math.Fixed.Add(e.SpawnCenterY, Sloth.Math.Fixed.Mul(e.PatrolRadius, fy));
                e.AiTimer = GameConfig.AiPatrolTimer;
            }

            Fp dx = Sloth.Math.Fixed.Sub(e.TargetX, e.X);
            Fp dy = Sloth.Math.Fixed.Sub(e.TargetY, e.Y);

            if (Sloth.Math.Fixed.Abs(dx) > ArriveThreshold || Sloth.Math.Fixed.Abs(dy) > ArriveThreshold)
                MarkPath(e, Sloth.Math.Fixed.FloorToInt(e.TargetX), Sloth.Math.Fixed.FloorToInt(e.TargetY));
            else
                e.Path.Clear();

            FaceDirection(e, dx, dy);
        }

        private static void MarkPath(EnemyComponent e, int gx, int gy)
        {
            e.TargetGx = gx;
            e.TargetGy = gy;
            e.PathDirty = true;
        }

        private static void FollowPath(EnemyComponent e, LevelMap map)
        {
            if (e.PathDirty)
            {
                e.PathDirty = false;
                if (e.RepathCooldown <= 0)
                {
                    e.RepathCooldown = GameConfig.PfRecomputeInterval;
                    e.Path.Clear();
                    e.Path.AddRange(PathFinder.Find(map,
                        Sloth.Math.Fixed.FloorToInt(e.X), Sloth.Math.Fixed.FloorToInt(e.Y), e.TargetGx, e.TargetGy));
                    e.PathIndex = 0;
                }
                else
                {
                    e.RepathCooldown--;
                }
            }

            if (e.Path.Count == 0 || e.PathIndex >= e.Path.Count) return;

            int node = e.Path[e.PathIndex];
            int gx = node % map.Width;
            int gy = node / map.Width;
            Fp tx = Sloth.Math.Fixed.FromInt(gx);
            Fp ty = Sloth.Math.Fixed.FromInt(gy);
            Fp dx = Sloth.Math.Fixed.Sub(tx, e.X);
            Fp dy = Sloth.Math.Fixed.Sub(ty, e.Y);

            Fp adx = Sloth.Math.Fixed.Abs(dx);
            Fp ady = Sloth.Math.Fixed.Abs(dy);
            bool arrive = adx <= e.MoveStep && ady <= e.MoveStep;
            Fp stepX = 0;
            Fp stepY = 0;
            if (arrive)
            {
                stepX = dx;
                stepY = dy;
            }
            else if (adx > ady)
            {
                stepX = dx > 0 ? e.MoveStep : Sloth.Math.Fixed.Sub(0, e.MoveStep);
            }
            else
            {
                stepY = dy > 0 ? e.MoveStep : Sloth.Math.Fixed.Sub(0, e.MoveStep);
            }

            // 击退贴墙后坐标可能带小数，寻路直写坐标会擦进墙角；统一走撞墙即停的 Move。
            Fp oldX = e.X;
            Fp oldY = e.Y;
            MovementRules.Move(e, map, stepX, stepY);
            if (arrive && e.X == tx && e.Y == ty)
            {
                e.PathIndex++;
            }
            else if (e.X == oldX && e.Y == oldY)
            {
                e.PathDirty = true;
                e.RepathCooldown = 0;
            }
        }

        private static void FaceTowards(EnemyComponent e, ActorComponent target)
        {
            FaceDirection(e, Sloth.Math.Fixed.Sub(target.X, e.X), Sloth.Math.Fixed.Sub(target.Y, e.Y));
        }

        private static void FaceDirection(EnemyComponent e, Fp dx, Fp dy)
        {
            e.FaceDir = Sloth.Math.Fixed.Abs(dx) > Sloth.Math.Fixed.Abs(dy)
                ? (dx > 0 ? 2 : 1)
                : (dy > 0 ? 0 : 3);
        }
    }
}
