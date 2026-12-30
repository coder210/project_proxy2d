using ProjectProxy2D.Game.Components;

namespace ProjectProxy2D.Game.Systems
{
    /// <summary>
    /// 帧首系统：保留上一帧坐标供渲染插值。
    /// 只写数据字段，不调用任何其它 System/规则。
    /// </summary>
    internal static class BeginTickSystem
    {
        public static void BeginTickAll(BattleWorld world)
        {
            for (int i = 0; i < world.Players.Count; i++) BeginTickActor(world.Players[i]);
            for (int i = 0; i < world.Enemies.Count; i++) BeginTickActor(world.Enemies[i]);
            for (int i = 0; i < world.Bullets.Count; i++)
            {
                BulletComponent b = world.Bullets[i];
                b.PrevX = b.X;
                b.PrevY = b.Y;
            }
        }

        private static void BeginTickActor(ActorComponent a)
        {
            a.PrevX = a.X;
            a.PrevY = a.Y;
        }
    }
}
