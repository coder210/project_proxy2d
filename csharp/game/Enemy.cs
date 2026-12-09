using System.Collections.Generic;
using JoyGame.Config;
using JoyGame.World;

namespace JoyGame.Game
{
    /// <summary>
    /// 敌人：AI 状态机 + A* 追击 + 近战攻击。
    /// 碰撞盒尺寸沿用模板 spawn_enemy_system.h 的可见贴图 bbox。
    /// </summary>
    internal sealed class Enemy : Actor
    {
        private const float HitW = 0.65625f;
        private const float HitH = 0.46875f;
        private const float HitOffY = -0.078125f;

        public readonly int SpawnIdx;
        public readonly long SpawnCenterX;
        public readonly long SpawnCenterY;
        public readonly long PatrolRadius;
        public readonly long DetectRadius;
        public readonly long AttackRadius;
        public readonly long MoveStep;

        // 0=巡逻 1=追击 2=攻击
        public int AiState;
        public int AiTimer;
        public int AttackTimer;
        public long TargetX;
        public long TargetY;
        public int TargetGx;
        public int TargetGy;

        public readonly List<int> Path = new List<int>();
        public int PathIndex;
        public bool PathDirty;
        public int RepathCooldown;

        public Enemy(int id, LevelMap.SpawnDef def, int spawnIdx)
        {
            Id = id;
            SpawnIdx = spawnIdx;
            Width = Joy.Jmath.Fp.FromFloat(HitW);
            Height = Joy.Jmath.Fp.FromFloat(HitH);
            SpawnCenterX = def.X;
            SpawnCenterY = def.Y;

            X = Joy.Jmath.Fp.Sub(def.X, Joy.Jmath.Fp.Mul(Width, Half));
            Y = Joy.Jmath.Fp.Sub(Joy.Jmath.Fp.Add(def.Y, Joy.Jmath.Fp.FromFloat(HitOffY)), Joy.Jmath.Fp.Mul(Height, Half));
            PrevX = X;
            PrevY = Y;

            MaxHp = GameConfig.EnemyMaxHp;
            Hp = MaxHp;
            PatrolRadius = def.PatrolRadius;
            DetectRadius = def.DetectRadius;
            AttackRadius = def.AttackRadius;
            TargetX = def.X;
            TargetY = def.Y;
            AiTimer = GameConfig.AiPatrolTimer;
            MoveStep = Joy.Jmath.Fp.Mul(Joy.Jmath.Fp.FromFloat(GameConfig.PfStep),
                                Joy.Jmath.Fp.FromFloat(GameConfig.FixedTimestep));
        }

        /// <summary>
        /// 快照恢复：位置/血量/AI 状态与寻路状态都按服务端下发。
        /// 路径必须一并恢复，否则客户端会在 loading 后按不同时刻重新寻路，造成永久位置偏移。
        /// </summary>
        public void RestoreState(long x, long y, int hp, int aiState, int aiTimer,
                                 long targetX, long targetY, int attackTimer,
                                 int targetGx, int targetGy, int pathIndex,
                                 bool pathDirty, int repathCooldown, int[] path)
        {
            X = x;
            Y = y;
            PrevX = x;
            PrevY = y;
            if (hp > 0) Hp = hp;
            AiState = aiState;
            AiTimer = aiTimer;
            AttackTimer = attackTimer;
            TargetX = targetX;
            TargetY = targetY;
            TargetGx = targetGx;
            TargetGy = targetGy;

            Path.Clear();
            if (path != null && path.Length > 0) Path.AddRange(path);
            PathIndex = pathIndex;
            PathDirty = pathDirty;
            RepathCooldown = repathCooldown;
        }

        public void Tick(MatchState world)
        {
            if (Dead) return;
            if (AttackTimer > 0) AttackTimer--;

            Player target = NearestAlivePlayer(world);
            bool found = target != null &&
                         DistanceSqTopLeftTo(target) < Joy.Jmath.Fp.Mul(DetectRadius, DetectRadius);
            bool inAttack = found &&
                            DistanceSqTopLeftTo(target) < Joy.Jmath.Fp.Mul(AttackRadius, AttackRadius);

            if (inAttack)
            {
                AiState = 2;
                Path.Clear();
                FaceTowards(target);

                // P0 先用冷却式接触攻击占位；P2 换成模板的近战事件系统。
                if (AttackTimer == 0)
                {
                    AttackTimer = GameConfig.AttackDuration;
                    target.TakeDamage(GameConfig.EnemyMeleeDamage);
                }
                return;
            }

            if (found)
            {
                AiState = 1;
                AiTimer = 0;
                FaceTowards(target);
                MarkPath(Joy.Jmath.Fp.FloorToInt(target.X), Joy.Jmath.Fp.FloorToInt(target.Y));
            }
            else
            {
                AiState = 0;
                UpdatePatrol(world);
            }

            FollowPath(world.Map);
        }

        private Player NearestAlivePlayer(MatchState world)
        {
            Player best = null;
            long bestDist = 0;

            for (int i = 0; i < world.Players.Count; i++)
            {
                Player p = world.Players[i];
                if (p.Dead) continue;

                long dist = DistanceSqTopLeftTo(p);
                if (best == null || dist < bestDist)
                {
                    best = p;
                    bestDist = dist;
                }
            }
            return best;
        }

        private void UpdatePatrol(MatchState world)
        {
            AiTimer--;
            if (AiTimer <= 0)
            {
                uint r1 = world.Rng.Next();
                uint r2 = world.Rng.Next();
                long fx = Joy.Jmath.Fp.Sub(Joy.Jmath.Fp.Mul(Joy.Jmath.Fp.FromFraction(r1), Joy.Jmath.Fp.FromFloat(2.0f)), Joy.Jmath.Fp.One());
                long fy = Joy.Jmath.Fp.Sub(Joy.Jmath.Fp.Mul(Joy.Jmath.Fp.FromFraction(r2), Joy.Jmath.Fp.FromFloat(2.0f)), Joy.Jmath.Fp.One());
                TargetX = Joy.Jmath.Fp.Add(SpawnCenterX, Joy.Jmath.Fp.Mul(PatrolRadius, fx));
                TargetY = Joy.Jmath.Fp.Add(SpawnCenterY, Joy.Jmath.Fp.Mul(PatrolRadius, fy));
                AiTimer = GameConfig.AiPatrolTimer;
            }

            long dx = Joy.Jmath.Fp.Sub(TargetX, X);
            long dy = Joy.Jmath.Fp.Sub(TargetY, Y);
            long threshold = Joy.Jmath.Fp.FromFloat(GameConfig.AiArriveThreshold);

            if (Joy.Jmath.Fp.Abs(dx) > threshold || Joy.Jmath.Fp.Abs(dy) > threshold)
                MarkPath(Joy.Jmath.Fp.FloorToInt(TargetX), Joy.Jmath.Fp.FloorToInt(TargetY));
            else
                Path.Clear();

            FaceDirection(dx, dy);
        }

        private void MarkPath(int gx, int gy)
        {
            TargetGx = gx;
            TargetGy = gy;
            PathDirty = true;
        }

        private void FollowPath(LevelMap map)
        {
            if (PathDirty)
            {
                PathDirty = false;
                if (RepathCooldown <= 0)
                {
                    RepathCooldown = GameConfig.PfRecomputeInterval;
                    Path.Clear();
                    Path.AddRange(PathFinder.Find(map,
                        Joy.Jmath.Fp.FloorToInt(X), Joy.Jmath.Fp.FloorToInt(Y), TargetGx, TargetGy));
                    PathIndex = 0;
                }
                else
                {
                    RepathCooldown--;
                }
            }

            if (Path.Count == 0 || PathIndex >= Path.Count) return;

            int node = Path[PathIndex];
            int gx = node % map.Width;
            int gy = node / map.Width;
            long tx = Joy.Jmath.Fp.FromInt(gx);
            long ty = Joy.Jmath.Fp.FromInt(gy);
            long dx = Joy.Jmath.Fp.Sub(tx, X);
            long dy = Joy.Jmath.Fp.Sub(ty, Y);

            if (Joy.Jmath.Fp.Abs(dx) <= MoveStep && Joy.Jmath.Fp.Abs(dy) <= MoveStep)
            {
                X = tx;
                Y = ty;
                PathIndex++;
            }
            else if (Joy.Jmath.Fp.Abs(dx) > Joy.Jmath.Fp.Abs(dy))
            {
                X = dx > 0 ? Joy.Jmath.Fp.Add(X, MoveStep) : Joy.Jmath.Fp.Sub(X, MoveStep);
            }
            else
            {
                Y = dy > 0 ? Joy.Jmath.Fp.Add(Y, MoveStep) : Joy.Jmath.Fp.Sub(Y, MoveStep);
            }
        }

        private void FaceTowards(Actor target)
        {
            FaceDirection(Joy.Jmath.Fp.Sub(target.X, X), Joy.Jmath.Fp.Sub(target.Y, Y));
        }

        private void FaceDirection(long dx, long dy)
        {
            FaceDir = Joy.Jmath.Fp.Abs(dx) > Joy.Jmath.Fp.Abs(dy)
                ? (dx > 0 ? 2 : 1)
                : (dy > 0 ? 0 : 3);
        }
    }
}
