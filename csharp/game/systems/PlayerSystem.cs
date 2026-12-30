using ProjectProxy2D.Config;
using ProjectProxy2D.Game.Components;
using ProjectProxy2D.Game.Rules;
using ProjectProxy2D.World;

namespace ProjectProxy2D.Game.Systems
{
    /// <summary>
    /// PlayerComponent 的输入/移动/存活编排：冷却计时、移动、死亡复活，
    /// 攻击输入只写入 PendingAttack / AttackDir，由同帧的 CombatSystem 消费结算。
    /// 只调用纯规则与读写组件，不调用其它 System。
    /// </summary>
    internal static class PlayerSystem
    {
        private static readonly Fp DashStepCells = Sloth.Math.Fixed.FromFloat(0.25f);
        private static readonly Fp Half = Sloth.Math.Fixed.FromFloat(0.5f);

        /// <summary>统一系统入口（对应模板 input_consume + movement）：遍历本类实体。</summary>
        public static void TickAll(BattleWorld world)
        {
            for (int i = 0; i < world.Players.Count; i++)
                Tick(world.Players[i], world);
        }

        public static void Tick(PlayerComponent p, BattleWorld world)
        {
            p.FiredKind = -1;
            p.PendingAttack = false;

            if (p.Dead)
            {
                if (p.DeathTimer > 0) p.DeathTimer--;
                if (p.DeathTimer == 0) Revive(p);
                return;
            }

            if (p.InvulnTicks > 0) p.InvulnTicks--;
            if (p.PrimaryCooldown > 0) p.PrimaryCooldown--;
            if (p.SkillCooldown > 0) p.SkillCooldown--;
            if (p.AttackTimer > 0) p.AttackTimer--;
            if (p.ArrowGoneTicks > 0) p.ArrowGoneTicks--;

            uint bits = p.MoveBits & 0x0Fu;
            if (bits != 0)
            {
                bool up = (bits & 1) != 0;
                bool down = (bits & 2) != 0;
                bool left = (bits & 4) != 0;
                bool right = (bits & 8) != 0;
                bool diagonal = (up || down) && (left || right);
                Fp step = diagonal ? p.DiagonalStep : p.MoveStep;

                Fp dx = 0;
                Fp dy = 0;
                if (up) dy = Sloth.Math.Fixed.Sub(dy, step);
                if (down) dy = Sloth.Math.Fixed.Add(dy, step);
                if (left) dx = Sloth.Math.Fixed.Sub(dx, step);
                if (right) dx = Sloth.Math.Fixed.Add(dx, step);

                MovementRules.Move(p, world.Map, dx, dy);

                if (dx < 0) p.FaceDir = 1;
                else if (dx > 0) p.FaceDir = 2;
                else if (dy < 0) p.FaceDir = 3;
                else if (dy > 0) p.FaceDir = 0;
            }

            UpdateAttack(p, world);
        }

        /// <summary>
        /// 普攻/技能分派：两档共用一套攻击动作计时，但冷却各自独立。
        /// 同帧两者都按下时普攻优先（触屏/键盘同时按住的极端情况）。
        /// </summary>
        private static void UpdateAttack(PlayerComponent p, BattleWorld world)
        {
            bool primary = p.AttackPressed;
            bool skill = !primary && p.SkillPressed;
            p.AttackPressed = false;
            p.SkillPressed = false;
            if (!primary && !skill) return;

            CombatProfile combat = skill ? p.Secondary : p.Primary;
            int cooldown = skill ? p.SkillCooldown : p.PrimaryCooldown;
            p.AttackTimer = GameConfig.AttackDuration;
            p.AttackSkill = skill ? 1 : 0;
            // 与模板 input_consume_input_system 一致：移动中锁定当前方向，站桩沿用身体朝向。
            p.AttackDir = p.MoveBits != 0 ? PlayerRules.InputToDir(p.MoveBits) : p.FaceDir;
            if (cooldown > 0) return;

            // 盾撞的前冲位移属于移动，先在本系统完成；命中结算交给 CombatSystem。
            if (combat.Mode == CombatMode.Bash)
                Dash(p, world.Map, p.AttackDir, Sloth.Math.Fixed.FromFloat(combat.Dash));

            // 请求结算：CombatSystem 按 AttackSkill 选择主/副档案、按 AttackDir/瞄准角结算。
            p.PendingAttack = true;

            if (skill) p.SkillCooldown = combat.Cooldown;
            else p.PrimaryCooldown = combat.Cooldown;
        }

        /// <summary>盾撞前冲：分小步调用 Move，避免一次跨过墙体/穿过敌人。</summary>
        private static void Dash(PlayerComponent p, LevelMap map, int dir, Fp cells)
        {
            if (map == null || cells <= 0) return;

            int steps = Sloth.Math.Fixed.FloorToInt(
                Sloth.Math.Fixed.Div(cells, DashStepCells));
            if (Sloth.Math.Fixed.Mul(Sloth.Math.Fixed.FromInt(steps), DashStepCells) < cells)
                steps++;
            if (steps < 1) steps = 1;

            Fp stepLen = Sloth.Math.Fixed.Div(cells, Sloth.Math.Fixed.FromInt(steps));
            PlayerRules.FaceVector(dir, out Fp ux, out Fp uy);
            for (int i = 0; i < steps; i++)
                MovementRules.Move(p, map, Sloth.Math.Fixed.Mul(ux, stepLen), Sloth.Math.Fixed.Mul(uy, stepLen));
        }

        private static void Revive(PlayerComponent p)
        {
            p.Hp = p.MaxHp;
            p.X = Sloth.Math.Fixed.Sub(p.SpawnX, Sloth.Math.Fixed.Mul(p.Width, Half));
            p.Y = Sloth.Math.Fixed.Sub(p.SpawnY, Sloth.Math.Fixed.Mul(p.Height, Half));
            p.PrevX = p.X;
            p.PrevY = p.Y;
            p.InvulnTicks = GameConfig.SpawnInvulnTicks;
            p.DeathTimer = 0;
            p.MoveBits = 0;
            p.AttackPressed = false;
            p.SkillPressed = false;
        }
    }
}
