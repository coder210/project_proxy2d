using System;
using System.Collections.Generic;
using JoyGame.Components;
using JoyGame.Config;
using JoyGame.Runtime;

namespace JoyGame.Systems
{
    /// <summary>
    /// 模板 ai_system.h / pathfinding_system.h 的 C# 移植：
    /// 目标搜索（detect_radius^2 严格小于）、攻击/追击/巡逻三态、
    /// LCG 巡逻目标、A* 重算周期 30、每 tick 沿较大轴逼近 0.125 格。
    /// </summary>
    internal static class AiSystem
    {
        public static void Update(PlayState s)
        {
            long detectSq = Fixed.Mul(Fixed.FromFloat(GameConfig.DetectRadius), Fixed.FromFloat(GameConfig.DetectRadius));
            long attackSq = Fixed.Mul(Fixed.FromFloat(GameConfig.AttackRadius), Fixed.FromFloat(GameConfig.AttackRadius));

            for (int i = 0; i < s.Enemies.Count; i++)
            {
                Enemy e = s.Enemies[i];
                if (e.Hp <= 0) continue;

                if (e.AttackTimer > 0) e.AttackTimer--;

                Player nearest = null;
                long bestSq = detectSq;
                for (int j = 0; j < s.Players.Count; j++)
                {
                    Player p = s.Players[j];
                    if (!p.Alive) continue;
                    long dx = Fixed.Sub(p.Pos.X, e.Pos.X);
                    long dy = Fixed.Sub(p.Pos.Y, e.Pos.Y);
                    long d = Fixed.Add(Fixed.Mul(dx, dx), Fixed.Mul(dy, dy));
                    if (d < bestSq) { bestSq = d; nearest = p; }
                }

                bool inAttack = nearest != null && bestSq < attackSq;
                if (inAttack)
                {
                    e.AiState = 2;
                    if (e.AttackTimer == 0) e.AttackTimer = GameConfig.AttackDuration;
                    e.Dir = Direction(e.Pos.X, e.Pos.Y, nearest.Pos.X, nearest.Pos.Y);
                }
                else if (nearest != null)
                {
                    e.AiState = 1;
                    e.TargetX = Fixed.FromFloat((long)Fixed.ToFloat(nearest.Pos.X));
                    e.TargetY = Fixed.FromFloat((long)Fixed.ToFloat(nearest.Pos.Y));
                    e.PathDirty = true;
                    e.AiTimer = 0;
                    e.Dir = Direction(e.Pos.X, e.Pos.Y, nearest.Pos.X, nearest.Pos.Y);
                }
                else
                {
                    e.AiState = 0;
                    e.AiTimer--;
                    if (e.AiTimer <= 0)
                    {
                        uint r1 = s.Rng.Next();
                        uint r2 = s.Rng.Next();
                        long fx = Fixed.Sub(Fixed.Mul(Fixed.FromFraction(r1), Fixed.FromInt(2)), Fixed.One);
                        long fy = Fixed.Sub(Fixed.Mul(Fixed.FromFraction(r2), Fixed.FromInt(2)), Fixed.One);
                        e.TargetX = Fixed.Add(e.PatrolCenterX, Fixed.Mul(e.PatrolRadius, fx));
                        e.TargetY = Fixed.Add(e.PatrolCenterY, Fixed.Mul(e.PatrolRadius, fy));
                        e.AiTimer = GameConfig.AiPatrolTimer;
                    }
                    long dx = Fixed.Sub(e.TargetX, e.Pos.X);
                    long dy = Fixed.Sub(e.TargetY, e.Pos.Y);
                    long arrive = Fixed.FromFloat(GameConfig.AiArriveThreshold);
                    if (Fixed.Abs(dx) > arrive || Fixed.Abs(dy) > arrive)
                    {
                        e.TargetX = Fixed.FromFloat((long)Fixed.ToFloat(e.TargetX));
                        e.TargetY = Fixed.FromFloat((long)Fixed.ToFloat(e.TargetY));
                        e.PathDirty = true;
                    }
                    else e.PathLen = 0;
                    e.Dir = Direction(e.Pos.X, e.Pos.Y, e.TargetX, e.TargetY);
                }
            }
        }

        private static int Direction(long x, long y, long tx, long ty)
        {
            long dx = Fixed.Sub(tx, x);
            long dy = Fixed.Sub(ty, y);
            return Fixed.Abs(dx) > Fixed.Abs(dy) ? (dx > 0 ? 2 : 1) : (dy > 0 ? 0 : 3);
        }
    }

    /// <summary>模板 pathfinding_system.h：A* 4 邻域，30 tick 重算，沿较大轴逐格移动。</summary>
    internal static class PathSystem
    {
        private const int MaxPath = 1024;

        public static void Update(PlayState s)
        {
            GameWorld world = s.World;
            long step = Fixed.Mul(Fixed.FromFloat(GameConfig.PfStep), Fixed.FromFloat(GameConfig.FixedTimestep));
            for (int i = 0; i < s.Enemies.Count; i++)
            {
                Enemy e = s.Enemies[i];
                if (e.Hp <= 0 || e.AiState != 1)
                {
                    e.PathLen = 0;
                    e.NextIndex = 0;
                    e.PathDirty = false;
                    continue;
                }

                if (e.PathDirty)
                {
                    e.PathDirty = false;
                    if (e.RecomputeCooldown <= 0)
                    {
                        e.RecomputeCooldown = GameConfig.PfRecomputeInterval;
                        int sx = (int)Fixed.ToFloat(e.Pos.X);
                        int sy = (int)Fixed.ToFloat(e.Pos.Y);
                        int tx = (int)Fixed.ToFloat(e.TargetX);
                        int ty = (int)Fixed.ToFloat(e.TargetY);
                        e.PathLen = AStar(world, sx, sy, tx, ty, e.Path);
                        e.NextIndex = 0;
                    }
                    else e.RecomputeCooldown--;
                }

                if (e.NextIndex >= e.PathLen) continue;
                int cell = e.Path[e.NextIndex];
                long gx = Fixed.FromInt(cell % world.Width);
                long gy = Fixed.FromInt(cell / world.Width);
                long dx = Fixed.Sub(gx, e.Pos.X);
                long dy = Fixed.Sub(gy, e.Pos.Y);

                if (Fixed.Abs(dx) <= step && Fixed.Abs(dy) <= step)
                {
                    e.Pos.X = gx;
                    e.Pos.Y = gy;
                    e.NextIndex++;
                    continue;
                }
                if (Fixed.Abs(dx) > Fixed.Abs(dy))
                    e.Pos.X = Fixed.Add(e.Pos.X, dx > 0 ? step : Fixed.Sub(0, step));
                else
                    e.Pos.Y = Fixed.Add(e.Pos.Y, dy > 0 ? step : Fixed.Sub(0, step));
            }
        }

        private static int AStar(GameWorld world, int sx, int sy, int tx, int ty, int[] path)
        {
            int w = world.Width, h = world.Height;
            if (sx < 0 || sy < 0 || tx < 0 || ty < 0 || sx >= w || sy >= h || tx >= w || ty >= h) return 0;
            if (world.Collidable(sx, sy) || world.Collidable(tx, ty)) return 0;
            int n = w * h;
            int[] g = new int[n];
            int[] f = new int[n];
            int[] came = new int[n];
            bool[] closed = new bool[n];
            bool[] open = new bool[n];
            var heap = new List<int>();
            for (int i = 0; i < n; i++) { g[i] = int.MaxValue; f[i] = int.MaxValue; came[i] = -1; }
            int start = sy * w + sx, goal = ty * w + tx;
            g[start] = 0;
            f[start] = Math.Abs(sx - tx) + Math.Abs(sy - ty);
            heap.Add(start);
            open[start] = true;

            while (heap.Count > 0)
            {
                int cur = -1;
                for (int i = 0; i < heap.Count; i++) if (f[heap[i]] < f[cur == -1 ? heap[i] : cur]) cur = i;
                int node = heap[cur];
                heap.RemoveAt(cur);
                open[node] = false;
                if (node == goal)
                {
                    var rev = new List<int>();
                    int c = node;
                    while (came[c] >= 0 && came[c] != start) { rev.Add(came[c]); c = came[c]; }
                    if (came[c] == start) rev.Add(start);
                    int len = Math.Min(rev.Count, MaxPath);
                    for (int i = 0; i < len; i++) path[i] = rev[len - 1 - i];
                    return len;
                }
                closed[node] = true;
                int cx = node % w, cy = node / w;
                int[][] dirs = { new[] { 1, 0 }, new[] { -1, 0 }, new[] { 0, 1 }, new[] { 0, -1 } };
                for (int d = 0; d < 4; d++)
                {
                    int nx = cx + dirs[d][0], ny = cy + dirs[d][1];
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    int ni = ny * w + nx;
                    if (closed[ni] || world.Collidable(nx, ny)) continue;
                    int ng = g[node] + 1;
                    if (ng >= g[ni]) continue;
                    g[ni] = ng;
                    f[ni] = ng + Math.Abs(nx - tx) + Math.Abs(ny - ty);
                    came[ni] = node;
                    if (!open[ni]) { heap.Add(ni); open[ni] = true; }
                }
            }
            return 0;
        }
    }

    /// <summary>模板 movement_system.h：位掩码方向、斜向归一化、先 Y 后 X、地图格碰撞。</summary>
    internal static class MovementSystem
    {
        public static void Update(PlayState s)
        {
            long tick = Fixed.FromFloat(GameConfig.FixedTimestep);
            for (int i = 0; i < s.Players.Count; i++)
            {
                Player p = s.Players[i];
                if (p.Dead) continue;
                int bits = p.DirMask & 0x0F;
                if (bits == 0) continue;
                long step = Fixed.Mul(p.Speed, tick);
                bool diag = ((bits & 0x3) != 0) && ((bits & 0xC) != 0);
                long axis = diag ? Fixed.Mul(step, Fixed.FromFloat(GameConfig.DiagonalFactor)) : step;

                if ((bits & 0x1) != 0 || (bits & 0x2) != 0)
                {
                    long cand = p.Pos.Y;
                    int dir = 0;
                    if ((bits & 0x1) != 0) { cand = Fixed.Sub(cand, axis); dir = -1; }
                    if ((bits & 0x2) != 0) { cand = Fixed.Add(cand, axis); dir = 1; }
                    if (!Blocked(s.World, p.Pos.X, cand, Fixed.One, Fixed.One)) p.Pos.Y = cand;
                    else p.Pos.Y = Snap(p.Pos.Y, Fixed.One, cand, dir);
                }
                if ((bits & 0x4) != 0 || (bits & 0x8) != 0)
                {
                    long cand = p.Pos.X;
                    int dir = 0;
                    if ((bits & 0x4) != 0) { cand = Fixed.Sub(cand, axis); dir = -1; }
                    if ((bits & 0x8) != 0) { cand = Fixed.Add(cand, axis); dir = 1; }
                    if (!Blocked(s.World, cand, p.Pos.Y, Fixed.One, Fixed.One)) p.Pos.X = cand;
                    else p.Pos.X = Snap(p.Pos.X, Fixed.One, cand, dir);
                }
            }
        }

        public static bool Blocked(GameWorld world, long x, long y, long w, long h)
        {
            long eps = Fixed.FromFloat(0.001f);
            int gx0 = (int)Fixed.ToFloat(x);
            int gy0 = (int)Fixed.ToFloat(y);
            int gx1 = (int)Fixed.ToFloat(Fixed.Sub(Fixed.Add(x, w), eps));
            int gy1 = (int)Fixed.ToFloat(Fixed.Sub(Fixed.Add(y, h), eps));
            for (int gy = gy0; gy <= gy1; gy++)
                for (int gx = gx0; gx <= gx1; gx++)
                    if (world.Collidable(gx, gy)) return true;
            return false;
        }

        private static long Snap(long pos, long size, long cand, int dir)
        {
            int g = (int)Fixed.ToFloat(dir < 0 ? cand : Fixed.Sub(Fixed.Add(cand, size), Fixed.FromFloat(0.001f)));
            return dir < 0 ? Fixed.FromInt(g + 1) : Fixed.Sub(Fixed.FromInt(g), size);
        }
    }

    /// <summary>模板 separation_system.h：敌人两两按浅轴推开 overlap/2。</summary>
    internal static class SeparationSystem
    {
        public static void Update(PlayState s)
        {
            int n = s.Enemies.Count;
            var px = new long[n];
            var py = new long[n];
            for (int i = 0; i < n; i++) { px[i] = s.Enemies[i].Pos.X; py[i] = s.Enemies[i].Pos.Y; }
            long two = Fixed.FromInt(2);
            for (int i = 0; i < n; i++)
            {
                for (int j = i + 1; j < n; j++)
                {
                    long ox = Fixed.Sub(Fixed.Min(Fixed.Add(px[i], Fixed.One), Fixed.Add(px[j], Fixed.One)),
                                        Fixed.Max(px[i], px[j]));
                    long oy = Fixed.Sub(Fixed.Min(Fixed.Add(py[i], Fixed.One), Fixed.Add(py[j], Fixed.One)),
                                        Fixed.Max(py[i], py[j]));
                    if (ox <= 0 || oy <= 0) continue;
                    if (ox < oy)
                    {
                        long half = Fixed.Div(ox, two);
                        long acx = Fixed.Add(px[i], Fixed.FromFloat(0.5f));
                        long bcx = Fixed.Add(px[j], Fixed.FromFloat(0.5f));
                        if (bcx >= acx) { px[i] = Fixed.Sub(px[i], half); px[j] = Fixed.Add(px[j], half); }
                        else { px[i] = Fixed.Add(px[i], half); px[j] = Fixed.Sub(px[j], half); }
                    }
                    else
                    {
                        long half = Fixed.Div(oy, two);
                        long acy = Fixed.Add(py[i], Fixed.FromFloat(0.5f));
                        long bcy = Fixed.Add(py[j], Fixed.FromFloat(0.5f));
                        if (bcy >= acy) { py[i] = Fixed.Sub(py[i], half); py[j] = Fixed.Add(py[j], half); }
                        else { py[i] = Fixed.Add(py[i], half); py[j] = Fixed.Sub(py[j], half); }
                    }
                }
            }
            for (int i = 0; i < n; i++) { s.Enemies[i].Pos.X = px[i]; s.Enemies[i].Pos.Y = py[i]; }
        }
    }

    /// <summary>模板 player_death_system.h：玩家 60 tick 后回出生点 + 40 tick 无敌；敌人 hp<=0 立即销毁。</summary>
    internal static class DeathSystem
    {
        public static void Update(PlayState s)
        {
            for (int i = 0; i < s.Players.Count; i++)
            {
                Player p = s.Players[i];
                if (!p.Dead && p.Hp <= 0)
                {
                    p.Dead = true;
                    p.RespawnTimer = GameConfig.PlayerRespawnTicks;
                }
                if (p.SpawnInvuln > 0) p.SpawnInvuln--;
                if (!p.Dead) continue;

                p.RespawnTimer--;
                if (p.RespawnTimer > 0) continue;
                p.Dead = false;
                p.Hp = p.MaxHp;
                p.SpawnInvuln = GameConfig.SpawnInvulnTicks;
                p.Pos.X = Fixed.Sub(p.SpawnX, Fixed.FromFloat(0.4f));
                p.Pos.Y = Fixed.Sub(p.SpawnY, Fixed.FromFloat(0.4f));
                p.Pos.PrevX = p.Pos.X;
                p.Pos.PrevY = p.Pos.Y;
                p.DirMask = 0;
                p.Dir = 0;
                p.AttackTimer = 0;
                p.MeleeCooldown = 0;
            }
            for (int i = s.Enemies.Count - 1; i >= 0; i--)
            {
                if (s.Enemies[i].Hp > 0) continue;
                s.Enemies.RemoveAt(i);
                s.Kills++;
            }
        }
    }

    /// <summary>模板 enemy_maintain_system.h：权威端维持 10 只存活敌人，按配额与轮转 SpawnDef 补兵。</summary>
    internal static class EnemyMaintainSystem
    {
        public static void Update(PlayState s)
        {
            if (!s.ModeConfig.Authoritative) return;
            int alive = 0;
            for (int i = 0; i < s.Enemies.Count; i++) if (s.Enemies[i].Hp > 0) alive++;
            int need = GameConfig.MaintainEnemyCount - alive;
            if (need <= 0 || s.Global.EnemyQuotaRemaining <= 0) return;
            if (need > s.Global.EnemyQuotaRemaining) need = s.Global.EnemyQuotaRemaining;

            GameWorld.SpawnDef[] defs = s.World.EnemyDefs();
            if (defs.Length == 0) return;
            for (int i = 0; i < need; i++)
            {
                int idx = s.Global.NextEnemySpawnIdx % defs.Length;
                s.Global.NextEnemySpawnIdx = (s.Global.NextEnemySpawnIdx + 1) % defs.Length;
                GameWorld.SpawnDef d = defs[idx];
                Enemy e = SpawnSystem.CreateEnemy(s, idx, d.X, d.Y);
                e.SpawnX = d.X;
                e.SpawnY = d.Y;
                e.PatrolCenterX = d.X;
                e.PatrolCenterY = d.Y;
                e.TargetX = d.X;
                e.TargetY = d.Y;
                e.PatrolRadius = d.PatrolRadius;
                e.DetectRadius = d.DetectRadius;
                e.AttackRadius = d.AttackRadius;
                s.Enemies.Add(e);
            }
            s.Global.EnemyQuotaRemaining -= need;
        }
    }
}
