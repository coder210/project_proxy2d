using System.Collections.Generic;
using JoyGame.Config;
using JoyGame.Runtime;
using JoyGame.Systems;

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

        public Enemy(int id, GameWorld.SpawnDef def, int spawnIdx)
        {
            Id = id;
            SpawnIdx = spawnIdx;
            Width = Fixed.FromFloat(HitW);
            Height = Fixed.FromFloat(HitH);
            SpawnCenterX = def.X;
            SpawnCenterY = def.Y;

            X = Fixed.Sub(def.X, Fixed.Mul(Width, Half));
            Y = Fixed.Sub(Fixed.Add(def.Y, Fixed.FromFloat(HitOffY)), Fixed.Mul(Height, Half));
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
            MoveStep = Fixed.Mul(Fixed.FromFloat(GameConfig.PfStep),
                                Fixed.FromFloat(GameConfig.FixedTimestep));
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

        public void Tick(BattleWorld world)
        {
            if (Dead) return;
            if (AttackTimer > 0) AttackTimer--;

            Player target = NearestAlivePlayer(world);
            bool found = target != null &&
                         DistanceSqTopLeftTo(target) < Fixed.Mul(DetectRadius, DetectRadius);
            bool inAttack = found &&
                            DistanceSqTopLeftTo(target) < Fixed.Mul(AttackRadius, AttackRadius);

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
                MarkPath(Fixed.FloorToInt(target.X), Fixed.FloorToInt(target.Y));
            }
            else
            {
                AiState = 0;
                UpdatePatrol(world);
            }

            FollowPath(world.Map);
        }

        private Player NearestAlivePlayer(BattleWorld world)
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

        private void UpdatePatrol(BattleWorld world)
        {
            AiTimer--;
            if (AiTimer <= 0)
            {
                uint r1 = world.Rng.Next();
                uint r2 = world.Rng.Next();
                long fx = Fixed.Sub(Fixed.Mul(Fixed.FromFraction(r1), Fixed.FromFloat(2.0f)), Fixed.One);
                long fy = Fixed.Sub(Fixed.Mul(Fixed.FromFraction(r2), Fixed.FromFloat(2.0f)), Fixed.One);
                TargetX = Fixed.Add(SpawnCenterX, Fixed.Mul(PatrolRadius, fx));
                TargetY = Fixed.Add(SpawnCenterY, Fixed.Mul(PatrolRadius, fy));
                AiTimer = GameConfig.AiPatrolTimer;
            }

            long dx = Fixed.Sub(TargetX, X);
            long dy = Fixed.Sub(TargetY, Y);
            long threshold = Fixed.FromFloat(GameConfig.AiArriveThreshold);

            if (Fixed.Abs(dx) > threshold || Fixed.Abs(dy) > threshold)
                MarkPath(Fixed.FloorToInt(TargetX), Fixed.FloorToInt(TargetY));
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

        private void FollowPath(GameWorld map)
        {
            if (PathDirty)
            {
                PathDirty = false;
                if (RepathCooldown <= 0)
                {
                    RepathCooldown = GameConfig.PfRecomputeInterval;
                    Path.Clear();
                    Path.AddRange(PathFinder.Find(map,
                        Fixed.FloorToInt(X), Fixed.FloorToInt(Y), TargetGx, TargetGy));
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
            long tx = Fixed.FromInt(gx);
            long ty = Fixed.FromInt(gy);
            long dx = Fixed.Sub(tx, X);
            long dy = Fixed.Sub(ty, Y);

            if (Fixed.Abs(dx) <= MoveStep && Fixed.Abs(dy) <= MoveStep)
            {
                X = tx;
                Y = ty;
                PathIndex++;
            }
            else if (Fixed.Abs(dx) > Fixed.Abs(dy))
            {
                X = dx > 0 ? Fixed.Add(X, MoveStep) : Fixed.Sub(X, MoveStep);
            }
            else
            {
                Y = dy > 0 ? Fixed.Add(Y, MoveStep) : Fixed.Sub(Y, MoveStep);
            }
        }

        private void FaceTowards(Actor target)
        {
            FaceDirection(Fixed.Sub(target.X, X), Fixed.Sub(target.Y, Y));
        }

        private void FaceDirection(long dx, long dy)
        {
            FaceDir = Fixed.Abs(dx) > Fixed.Abs(dy)
                ? (dx > 0 ? 2 : 1)
                : (dy > 0 ? 0 : 3);
        }
    }
}
