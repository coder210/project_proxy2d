using JoyGame.Components;
using JoyGame.Config;
using JoyGame.Runtime;

namespace JoyGame.Systems
{
    /// <summary>
    /// 模板 spawn_enemy_system.h：spawn_one_enemy 的 C# 移植。
    /// 敌人位置是碰撞盒左上角 = 出生格中心 - 半宽/半高（0.65625 / 0.46875）。
    /// </summary>
    internal static class SpawnSystem
    {
        public static void Init(PlayState s)
        {
            s.World = GameWorld.Load(s.Level.Id);
            s.Global.RandomSeed = (int)(0x9E3779B1u + (uint)s.Level.Id * 2654435761u);
            s.Rng = new Lcg((ulong)(uint)s.Global.RandomSeed);
            s.Global.EnemyQuotaRemaining = GameWorld.EnemyTotal(s.Level.Id);
            s.Global.NextEnemySpawnIdx = 0;

            GameWorld.SpawnDef[] defs = s.World.EnemyDefs();
            if (defs.Length == 0) return;
            int n = GameConfig.MaintainEnemyCount;
            if (n > s.Global.EnemyQuotaRemaining) n = s.Global.EnemyQuotaRemaining;
            for (int i = 0; i < n; i++)
                s.Enemies.Add(CreateFromDef(s, i % defs.Length, defs[i % defs.Length]));
            s.Global.EnemyQuotaRemaining -= n;
        }

        public static Enemy CreateFromDef(PlayState s, int idx, GameWorld.SpawnDef d)
        {
            long x = Fixed.Sub(d.X, Fixed.FromFloat(0.65625f * 0.5f));
            long y = Fixed.Sub(d.Y, Fixed.FromFloat(-0.078125f + 0.46875f * 0.5f));
            Enemy e = CreateEnemy(s, idx, x, y);
            e.SpawnX = d.X;
            e.SpawnY = d.Y;
            e.PatrolCenterX = d.X;
            e.PatrolCenterY = d.Y;
            e.TargetX = d.X;
            e.TargetY = d.Y;
            e.PatrolRadius = d.PatrolRadius;
            e.DetectRadius = d.DetectRadius;
            e.AttackRadius = d.AttackRadius;
            return e;
        }

        public static Enemy CreateEnemy(PlayState s, int idx, long x, long y)
        {
            var e = new Enemy(x, y)
            {
                Id = s.Global.NextEntityId++,
                Hp = GameConfig.EnemyMaxHp,
                MaxHp = GameConfig.EnemyMaxHp,
                SpawnIdx = idx,
                PatrolRadius = Fixed.FromFloat(GameConfig.PatrolRadius),
                DetectRadius = Fixed.FromFloat(GameConfig.DetectRadius),
                AttackRadius = Fixed.FromFloat(GameConfig.AttackRadius),
            };
            return e;
        }

        /// <summary>冒烟夹具：低血量敌人，位置/顺序固定，验证移动/射击/击杀链路。</summary>
        public static Enemy CreateSmokeEnemy(PlayState s, long x, long y, int hp)
        {
            Enemy e = CreateEnemy(s, s.Enemies.Count, x, y);
            e.Hp = hp;
            e.MaxHp = hp;
            e.SpawnX = x;
            e.SpawnY = y;
            e.PatrolCenterX = x;
            e.PatrolCenterY = y;
            e.TargetX = x;
            e.TargetY = y;
            return e;
        }
    }
}
