using System.Collections.Generic;
using ProjectProxy2D.Config;
using ProjectProxy2D.World;

namespace ProjectProxy2D.Game
{
    /// <summary>
    /// 敌人：AI 状态机 + A* 追击 + 近战攻击。
    /// 碰撞盒尺寸沿用模板 spawn_enemy_system.h 的可见贴图 bbox。
    /// 定点运算统一用 Sloth.Math.Fixed（C 层唯一实现，绑定为直连调用）。
    /// </summary>
    internal sealed class Enemy : Actor
    {
        private const float HitW = 0.65625f;
        private const float HitH = 0.46875f;
        private const float HitOffY = -0.078125f;

        private static readonly Fp ArriveThreshold = Sloth.Math.Fixed.FromFloat(GameConfig.AiArriveThreshold);
        private static readonly Fp Two = Sloth.Math.Fixed.FromInt(2);

        // ---- 构造期配置（来自 SpawnDef / GameConfig，只读） ----
        public readonly int SpawnIdx;      // 对应 LevelMap 的出生点下标，快照用 AiType 字段携带
        public readonly Fp SpawnCenterX;   // 出生点中心；碰撞盒左上角由它减去半宽/半高得到
        public readonly Fp SpawnCenterY;
        public readonly Fp PatrolRadius;   // 巡逻半径
        public readonly Fp DetectRadius;   // 发现玩家半径
        public readonly Fp AttackRadius;   // 进入近战半径
        /// <summary>半径平方在构造时算好：Tick 每帧都要比较距离，省掉两次乘法。</summary>
        public readonly Fp DetectRadiusSq;
        public readonly Fp AttackRadiusSq;
        public readonly Fp MoveStep;       // 每逻辑帧移动距离，格/帧

        // ---- AI 运行时状态 ----
        // 0=巡逻 1=追击 2=攻击
        public int AiState;
        public int AiTimer;                // 巡逻点切换计时
        public int AttackTimer;            // 近战攻击冷却剩余 tick
        public Fp TargetX;                 // 当前目标点（定点坐标）
        public Fp TargetY;
        public int TargetGx;               // 当前目标格坐标，供 A* 使用
        public int TargetGy;

        // ---- 寻路状态：必须随快照恢复，否则客户端 loading 后会永久偏移 ----
        public readonly List<int> Path = new List<int>();  // A* 路径格索引
        public int PathIndex;              // 当前走到路径的第几个点
        public bool PathDirty;             // 需要重新寻路
        public int RepathCooldown;         // 重新寻路冷却，避免每帧重算

        public Enemy(int id, LevelMap.SpawnDef def, int spawnIdx)
        {
            Id = id;
            SpawnIdx = spawnIdx;
            Width = Sloth.Math.Fixed.FromFloat(HitW);
            Height = Sloth.Math.Fixed.FromFloat(HitH);
            SpawnCenterX = def.X;
            SpawnCenterY = def.Y;

            X = Sloth.Math.Fixed.Sub(def.X, Sloth.Math.Fixed.Mul(Width, Half));
            Y = Sloth.Math.Fixed.Sub(Sloth.Math.Fixed.Add(def.Y, Sloth.Math.Fixed.FromFloat(HitOffY)),
                                    Sloth.Math.Fixed.Mul(Height, Half));
            PrevX = X;
            PrevY = Y;

            MaxHp = GameConfig.EnemyMaxHp;
            Hp = MaxHp;
            PatrolRadius = def.PatrolRadius;
            DetectRadius = def.DetectRadius;
            AttackRadius = def.AttackRadius;
            DetectRadiusSq = Sloth.Math.Fixed.Mul(def.DetectRadius, def.DetectRadius);
            AttackRadiusSq = Sloth.Math.Fixed.Mul(def.AttackRadius, def.AttackRadius);
            TargetX = def.X;
            TargetY = def.Y;
            AiTimer = GameConfig.AiPatrolTimer;
            MoveStep = Sloth.Math.Fixed.Mul(Sloth.Math.Fixed.FromFloat(GameConfig.PfStep),
                                           Sloth.Math.Fixed.FromFloat(GameConfig.FixedTimestep));
        }

        /// <summary>
        /// 快照恢复：位置/血量/AI 状态与寻路状态都按服务端下发。
        /// 路径必须一并恢复，否则客户端会在 loading 后按不同时刻重新寻路，造成永久位置偏移。
        /// </summary>
        public void RestoreState(Fp x, Fp y, int hp, int aiState, int aiTimer,
                                 Fp targetX, Fp targetY, int attackTimer,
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

            Player target = NearestAlivePlayer(world, out Fp targetDistSq);
            bool found = target != null && targetDistSq < DetectRadiusSq;
            bool inAttack = found && targetDistSq < AttackRadiusSq;

            if (inAttack)
            {
                AiState = 2;
                Path.Clear();
                FaceTowards(target);

                // 近战按冷却直接扣血；当前没有独立的近战事件系统。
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
                MarkPath(Sloth.Math.Fixed.FloorToInt(target.X), Sloth.Math.Fixed.FloorToInt(target.Y));
            }
            else
            {
                AiState = 0;
                UpdatePatrol(world);
            }

            FollowPath(world.Map);
        }

        /// <summary>选出最近的存活玩家，顺带把距离平方带出去，省掉 Tick 里重复计算。</summary>
        private Player NearestAlivePlayer(MatchState world, out Fp bestDist)
        {
            Player best = null;
            bestDist = 0;

            for (int i = 0; i < world.Players.Count; i++)
            {
                Player p = world.Players[i];
                if (p.Dead) continue;

                Fp dist = DistanceSqTopLeftTo(p);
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
                Fp fx = Sloth.Math.Fixed.Sub(Sloth.Math.Fixed.Mul(Sloth.Math.Fixed.FromFraction(r1), Two),
                                             Sloth.Math.Fixed.One());
                Fp fy = Sloth.Math.Fixed.Sub(Sloth.Math.Fixed.Mul(Sloth.Math.Fixed.FromFraction(r2), Two),
                                             Sloth.Math.Fixed.One());
                TargetX = Sloth.Math.Fixed.Add(SpawnCenterX, Sloth.Math.Fixed.Mul(PatrolRadius, fx));
                TargetY = Sloth.Math.Fixed.Add(SpawnCenterY, Sloth.Math.Fixed.Mul(PatrolRadius, fy));
                AiTimer = GameConfig.AiPatrolTimer;
            }

            Fp dx = Sloth.Math.Fixed.Sub(TargetX, X);
            Fp dy = Sloth.Math.Fixed.Sub(TargetY, Y);

            if (Sloth.Math.Fixed.Abs(dx) > ArriveThreshold || Sloth.Math.Fixed.Abs(dy) > ArriveThreshold)
                MarkPath(Sloth.Math.Fixed.FloorToInt(TargetX), Sloth.Math.Fixed.FloorToInt(TargetY));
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
                        Sloth.Math.Fixed.FloorToInt(X), Sloth.Math.Fixed.FloorToInt(Y), TargetGx, TargetGy));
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
            Fp tx = Sloth.Math.Fixed.FromInt(gx);
            Fp ty = Sloth.Math.Fixed.FromInt(gy);
            Fp dx = Sloth.Math.Fixed.Sub(tx, X);
            Fp dy = Sloth.Math.Fixed.Sub(ty, Y);

            Fp adx = Sloth.Math.Fixed.Abs(dx);
            Fp ady = Sloth.Math.Fixed.Abs(dy);
            if (adx <= MoveStep && ady <= MoveStep)
            {
                X = tx;
                Y = ty;
                PathIndex++;
            }
            else if (adx > ady)
            {
                X = dx > 0 ? Sloth.Math.Fixed.Add(X, MoveStep) : Sloth.Math.Fixed.Sub(X, MoveStep);
            }
            else
            {
                Y = dy > 0 ? Sloth.Math.Fixed.Add(Y, MoveStep) : Sloth.Math.Fixed.Sub(Y, MoveStep);
            }
        }

        private void FaceTowards(Actor target)
        {
            FaceDirection(Sloth.Math.Fixed.Sub(target.X, X), Sloth.Math.Fixed.Sub(target.Y, Y));
        }

        private void FaceDirection(Fp dx, Fp dy)
        {
            FaceDir = Sloth.Math.Fixed.Abs(dx) > Sloth.Math.Fixed.Abs(dy)
                ? (dx > 0 ? 2 : 1)
                : (dy > 0 ? 0 : 3);
        }
    }
}
