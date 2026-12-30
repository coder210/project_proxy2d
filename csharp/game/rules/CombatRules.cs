using ProjectProxy2D.Config;
using ProjectProxy2D.Game.Components;

namespace ProjectProxy2D.Game.Rules
{
    /// <summary>
    /// 纯战斗数据规则：扣血（含玩家死亡倒计时）、施加击退。
    /// 只改传入组件的字段，不扫描列表、不发事件、不调用任何 System。
    /// </summary>
    internal static class CombatRules
    {
        public static void TakeDamage(ActorComponent a, int amount)
        {
            if (a.Dead || a.InvulnTicks > 0) return;
            a.Hp -= amount;
            if (a.Hp < 0) a.Hp = 0;
        }

        /// <summary>玩家受击：扣血并在归零时设置复活倒计时。</summary>
        public static void TakePlayerDamage(PlayerComponent p, int amount)
        {
            if (p.Dead || p.InvulnTicks > 0) return;
            TakeDamage(p, amount);
            if (p.Hp <= 0) p.DeathTimer = GameConfig.PlayerRespawnTicks;
        }

        /// <summary>沿单位方向施加击退；速度按秒计，tick 内再乘固定步长。</summary>
        public static void ApplyKnockback(ActorComponent a, Fp unitX, Fp unitY, Fp speed, int ticks)
        {
            a.KnockbackVx = Sloth.Math.Fixed.Mul(unitX, speed);
            a.KnockbackVy = Sloth.Math.Fixed.Mul(unitY, speed);
            a.KnockbackTicks = ticks;
        }
    }
}
