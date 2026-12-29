using ProjectProxy2D.Config;
using ProjectProxy2D.World;

using ProjectProxy2D.Game.Components;
namespace ProjectProxy2D.Game.Systems
{
    /// <summary>
    /// PlayerComponent 的行为：输入命令、移动、攻击分派、死亡复活。
    /// 全部只读写传入的组件与世界，不持有实体状态。
    /// </summary>
    internal static class PlayerSystem
    {
        private static readonly Fp DashStepCells = Sloth.Math.Fixed.FromFloat(0.25f);

        /// <summary>快照/加入帧恢复：直接落到指定左上角，重生点仍沿用地图出生点。</summary>
        public static void RestorePosition(PlayerComponent p, Fp x, Fp y)
        {
            p.X = x;
            p.Y = y;
            p.PrevX = x;
            p.PrevY = y;
        }

        public static void SetCommand(PlayerComponent p, PlayerCommand command)
        {
            p.MoveBits = command.MoveBits & 0x0Fu;
            p.AimYaw = command.AimYaw;
            p.AttackPressed = command.AttackPressed;
            p.SkillPressed = command.SkillPressed;
        }

        public static void Tick(PlayerComponent p, BattleWorld world)
        {
            p.FiredKind = -1;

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

                ActorSystem.Move(p, world.Map, dx, dy);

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
            p.AttackDir = p.MoveBits != 0 ? InputToDir(p.MoveBits) : p.FaceDir;
            if (cooldown > 0) return;

            switch (combat.Mode)
            {
                case CombatMode.Heal:
                    CombatSystem.PlayerHeal(world, p, combat);
                    break;

                case CombatMode.Aoe:
                    CombatSystem.PlayerAoe(world, p, combat);
                    break;

                case CombatMode.Execute:
                    CombatSystem.PlayerExecute(world, p, p.AttackDir, combat);
                    break;

                case CombatMode.Bash:
                    Dash(p, world.Map, p.AttackDir, Sloth.Math.Fixed.FromFloat(combat.Dash));
                    CombatSystem.PlayerBash(world, p, p.AttackDir, combat);
                    break;

                case CombatMode.Ranged:
                    FireBullet(p, world, combat);
                    break;

                default:
                    CombatSystem.PlayerMeleeAttack(world, p, AimTable.SnapDirection(p.AimYaw, p.FaceDir), combat);
                    break;
            }

            if (skill) p.SkillCooldown = combat.Cooldown;
            else p.PrimaryCooldown = combat.Cooldown;
        }

        private static void FireBullet(PlayerComponent p, BattleWorld world, CombatProfile combat)
        {
            Fp dirX;
            Fp dirY;
            if (p.AimYaw >= 0 && p.AimYaw <= 254)
            {
                AimTable.Direction(p.AimYaw, out dirX, out dirY);
            }
            else
            {
                // 键盘玩家没有摇杆瞄准数据，退回最后一次移动朝向。
                FaceVector(p.FaceDir, out dirX, out dirY);
            }

            CombatSystem.SpawnBullet(world, p, dirX, dirY, combat);
            p.ArrowGoneTicks = GameConfig.ArrowGoneTicks;
            // 与模板一致：只有真正生成箭才播弓弦声，被冷却吞掉的连点不响。
            p.FiredKind = combat.BulletKind;
        }

        /// <summary>盾撞前冲：分小步调用 Move，避免一次跨过墙体/穿过敌人。</summary>
        public static void Dash(PlayerComponent p, LevelMap map, int dir, Fp cells)
        {
            if (map == null || cells <= 0) return;

            int steps = Sloth.Math.Fixed.FloorToInt(
                Sloth.Math.Fixed.Div(cells, DashStepCells));
            if (Sloth.Math.Fixed.Mul(Sloth.Math.Fixed.FromInt(steps), DashStepCells) < cells)
                steps++;
            if (steps < 1) steps = 1;

            Fp stepLen = Sloth.Math.Fixed.Div(cells, Sloth.Math.Fixed.FromInt(steps));
            FaceVector(dir, out Fp ux, out Fp uy);
            for (int i = 0; i < steps; i++)
                ActorSystem.Move(p, map, Sloth.Math.Fixed.Mul(ux, stepLen), Sloth.Math.Fixed.Mul(uy, stepLen));
        }

        /// <summary>模板 protocol.h 的 input_to_dir：0=下 1=左 2=右 3=上。</summary>
        private static int InputToDir(uint bits)
        {
            if ((bits & (uint)ProjectProxy2D.Net.Protocol.InputDown) != 0) return 0;
            if ((bits & (uint)ProjectProxy2D.Net.Protocol.InputLeft) != 0) return 1;
            if ((bits & (uint)ProjectProxy2D.Net.Protocol.InputRight) != 0) return 2;
            if ((bits & (uint)ProjectProxy2D.Net.Protocol.InputUp) != 0) return 3;
            return 0;
        }

        private static void FaceVector(int faceDir, out Fp dx, out Fp dy)
        {
            dx = 0;
            dy = 0;
            switch (faceDir)
            {
                case 0: dy = Sloth.Math.Fixed.One(); break;                              // 下
                case 1: dx = Sloth.Math.Fixed.Sub(0, Sloth.Math.Fixed.One()); break;      // 左
                case 2: dx = Sloth.Math.Fixed.One(); break;                              // 右
                default: dy = Sloth.Math.Fixed.Sub(0, Sloth.Math.Fixed.One()); break;     // 上
            }
        }

        public static void TakeDamage(PlayerComponent p, int amount)
        {
            if (p.Dead || p.InvulnTicks > 0) return;
            ActorSystem.TakeDamage(p, amount);
            if (p.Hp <= 0) p.DeathTimer = GameConfig.PlayerRespawnTicks;
        }

        public static void Revive(PlayerComponent p)
        {
            p.Hp = p.MaxHp;
            p.X = Sloth.Math.Fixed.Sub(p.SpawnX, Sloth.Math.Fixed.Mul(p.Width, ActorSystem.Half));
            p.Y = Sloth.Math.Fixed.Sub(p.SpawnY, Sloth.Math.Fixed.Mul(p.Height, ActorSystem.Half));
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
