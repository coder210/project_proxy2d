using System;
using ProjectProxy2D.Config;
using ProjectProxy2D.World;
using ProjectProxy2D.Game.Components;

namespace ProjectProxy2D.Game.Systems
{
    /// <summary>
    /// 模板 spawn_enemy_system + enemy_maintain_system 的 OOP 版本：
    /// 开局铺满 MaintainEnemyCount，之后死一个补一个，直到击杀配额用完。
    /// </summary>
    internal static class EnemySpawnSystem
    {
        public static void SpawnInitial(BattleWorld world)
        {
            LevelMap.SpawnDef[] defs = world.Map.EnemyDefs();
            world.EnemyQuotaRemaining = LevelMap.EnemyTotal(world.Level);
            if (defs.Length == 0) return;

            int n = Math.Min(GameConfig.MaintainEnemyCount, world.EnemyQuotaRemaining);
            for (int i = 0; i < n; i++)
            {
                int idx = i % defs.Length;
                world.Enemies.Add(new EnemyComponent(world.NextEntityId++, defs[idx], idx));
            }

            world.EnemyQuotaRemaining -= n;
            world.NextEnemySpawnIdx = n % defs.Length;
        }

        public static void Maintain(BattleWorld world)
        {
            LevelMap.SpawnDef[] defs = world.Map.EnemyDefs();
            if (defs.Length == 0) return;

            int alive = AliveCount(world);
            int need = GameConfig.MaintainEnemyCount - alive;
            if (need <= 0) return;
            if (need > world.EnemyQuotaRemaining) need = world.EnemyQuotaRemaining;
            if (need <= 0) return;

            for (int i = 0; i < need; i++)
            {
                int idx = world.NextEnemySpawnIdx % defs.Length;
                world.NextEnemySpawnIdx = (world.NextEnemySpawnIdx + 1) % defs.Length;
                world.Enemies.Add(new EnemyComponent(world.NextEntityId++, defs[idx], idx));
            }

            world.EnemyQuotaRemaining -= need;
        }

        private static int AliveCount(BattleWorld world)
        {
            int alive = 0;
            for (int i = 0; i < world.Enemies.Count; i++)
            {
                if (!world.Enemies[i].Dead) alive++;
            }
            return alive;
        }
    }
}
