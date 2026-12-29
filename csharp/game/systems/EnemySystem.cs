using ProjectProxy2D.Config;
using ProjectProxy2D.World;

using ProjectProxy2D.Game.Components;
namespace ProjectProxy2D.Game.Systems
{
    /// <summary>
    /// EnemyComponent 的行为：AI 状态机 + A* 追击 + 近战攻击。
    /// 全部只读写传入的组件与世界，不持有实体状态。
    /// </summary>
    internal static class EnemySystem
    {
        private static readonly Fp ArriveThreshold = Sloth.Math.Fixed.FromFloat(GameConfig.AiArriveThreshold);
        private static readonly Fp Two = Sloth.Math.Fixed.FromInt(2);

        /// <summary>
        /// 快照恢复 AI 与寻路状态（位置/血量/无敌/击退由 ActorSystem.RestoreState 恢复）。
        /// 路径必须一并恢复，否则客户端会在 loading 后按不同时刻重新寻路，造成永久位置偏移。
        /// </summary>
        public static void RestoreState(EnemyComponent e, int aiState, int aiTimer,
                                        Fp targetX, Fp targetY, int attackTimer,
                                        int targetGx, int targetGy, int pathIndex,
                                        bool pathDirty, int repathCooldown, int[] path)
        {
            e.AiState = aiState;
            e.AiTimer = aiTimer;
            e.AttackTimer = attackTimer;
            e.TargetX = targetX;
            e.TargetY = targetY;
            e.TargetGx = targetGx;
            e.TargetGy = targetGy;

            e.Path.Clear();
            if (path != null && path.Length > 0) e.Path.AddRange(path);
            e.PathIndex = pathIndex;
            e.PathDirty = pathDirty;
            e.RepathCooldown = repathCooldown;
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
                    PlayerSystem.TakeDamage(target, GameConfig.EnemyMeleeDamage);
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

                Fp dist = ActorSystem.DistanceSqTopLeftTo(e, p);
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
            if (adx <= e.MoveStep && ady <= e.MoveStep)
            {
                e.X = tx;
                e.Y = ty;
                e.PathIndex++;
            }
            else if (adx > ady)
            {
                e.X = dx > 0 ? Sloth.Math.Fixed.Add(e.X, e.MoveStep) : Sloth.Math.Fixed.Sub(e.X, e.MoveStep);
            }
            else
            {
                e.Y = dy > 0 ? Sloth.Math.Fixed.Add(e.Y, e.MoveStep) : Sloth.Math.Fixed.Sub(e.Y, e.MoveStep);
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
