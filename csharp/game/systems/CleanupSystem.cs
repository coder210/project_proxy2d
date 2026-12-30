namespace ProjectProxy2D.Game.Systems
{
    /// <summary>帧末回收：移除死亡敌人并累计击杀、移除已标记的子弹。</summary>
    internal static class CleanupSystem
    {
        public static void Cleanup(BattleWorld world)
        {
            for (int i = world.Enemies.Count - 1; i >= 0; i--)
            {
                if (world.Enemies[i].Dead)
                {
                    world.Enemies.RemoveAt(i);
                    world.Kills++;
                }
            }

            for (int i = world.Bullets.Count - 1; i >= 0; i--)
            {
                if (world.Bullets[i].Removed) world.Bullets.RemoveAt(i);
            }
        }
    }
}
