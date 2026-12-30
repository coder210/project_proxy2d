using ProjectProxy2D.Game.Rules;

namespace ProjectProxy2D.Game.Systems
{
    /// <summary>
    /// 模板 knockback_system：伤害结算之后统一推进敌人击退位移。
    /// 只调用纯规则，不调用其它 System。
    /// </summary>
    internal static class KnockbackSystem
    {
        public static void TickAll(BattleWorld world)
        {
            for (int i = 0; i < world.Enemies.Count; i++)
                MovementRules.TickKnockback(world.Enemies[i], world.Map);
        }
    }
}
