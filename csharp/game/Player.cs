using ProjectProxy2D.Config;
using ProjectProxy2D.World;

namespace ProjectProxy2D.Game
{
    /// <summary>一帧玩家输入；单机与联机共用同一条命令管道。</summary>
    internal readonly struct PlayerCommand
    {
        public readonly int PlayerId;
        public readonly uint MoveBits;
        public readonly int AimYaw;
        public readonly bool AttackPressed;
        public readonly bool SkillPressed;

        public PlayerCommand(int playerId, uint moveBits, int aimYaw,
                             bool attackPressed, bool skillPressed = false)
        {
            PlayerId = playerId;
            MoveBits = moveBits;
            AimYaw = aimYaw;
            AttackPressed = attackPressed;
            SkillPressed = skillPressed;
        }
    }

    internal sealed class Player : Actor
    {
        // 与当前 GameScene / input_consume_join_system 一致：0.8 格碰撞盒。
        private const float SizeCells = 0.8f;
        // Dash 分步的格长；逻辑内只用 Fp，配置里的 float 在调用侧转换。
        private static readonly Fp DashStepCells = Sloth.Math.Fixed.FromFloat(0.25f);

        // ---- 构造期配置（来自 CharacterDef / WeaponCatalog，只读） ----
        public readonly Fp SpawnX;     // 地图出生点中心；碰撞盒左上角由它减去半宽得到
        public readonly Fp SpawnY;
        public readonly string Weapon;
        public readonly WeaponDef WeaponInfo;
        public readonly int WeaponKind;   // 0=远程 1=近战 -1=无武器
        /// <summary>普攻档案（Space/A）：来自角色配置的 primary 块。</summary>
        public readonly CombatProfile Primary;
        /// <summary>技能档案（J/X）：来自角色配置的 secondary 块。</summary>
        public readonly CombatProfile Secondary;
        public readonly Fp MoveStep;      // 每逻辑帧移动距离，格/帧
        public readonly Fp DiagonalStep;  // 斜向移动距离，已乘对角系数

        /// <summary>本地玩家槽位（单机/房主为 1），命令帧按此槽位绑定输入。</summary>
        public int Slot;
        /// <summary>角色配置下标；快照下发与远端玩家渲染用。</summary>
        public readonly int CharId;
        /// <summary>玩家昵称（仅表现层名牌用，不参与确定性逻辑）。</summary>
        public string Nickname = string.Empty;

        // ---- 每逻辑帧命令：由 MatchState.ApplyNetworkInputs / SetCommand 写入 ----
        public uint MoveBits;          // 低 4 位方向掩码，见 Protocol.InputUp/Down/Left/Right
        public int AimYaw = -1;        // 量化瞄准角 0..255；-1 表示尚未锁定
        public bool AttackPressed;     // 本帧普攻沿，Tick 后清零
        public bool SkillPressed;      // 本帧技能沿，Tick 后清零

        // ---- 攻击与生存计时 ----
        public int AttackTimer;        // 攻击动作剩余 tick
        public int AttackDir;          // 攻击爆发时锁定的 4 向（0=下 1=左 2=右 3=上）
        /// <summary>本次攻击用的是哪一档：0=普攻 1=技能（纯表现，供武器动画区分）。</summary>
        public int AttackSkill;
        public int ArrowGoneTicks;     // 弓：空弦帧剩余 tick（纯表现，供持握渲染）
        public int PrimaryCooldown;    // 普攻冷却剩余 tick
        public int SkillCooldown;      // 技能冷却剩余 tick
        public int DeathTimer;         // 死亡到复活的倒计时
        /// <summary>本逻辑帧发射的弹种：-1=没发射 0=箭 1=魔法弹（纯表现，供音效/渲染）。</summary>
        public int FiredKind = -1;

        public Player(int id, CharacterDef def, Fp spawnCenterX, Fp spawnCenterY)
        {
            Id = id;
            CharId = def.Id;
            Width = Sloth.Math.Fixed.FromFloat(SizeCells);
            Height = Width;
            SpawnX = spawnCenterX;
            SpawnY = spawnCenterY;
            X = Sloth.Math.Fixed.Sub(spawnCenterX, Sloth.Math.Fixed.Mul(Width, Half));
            Y = Sloth.Math.Fixed.Sub(spawnCenterY, Sloth.Math.Fixed.Mul(Height, Half));
            PrevX = X;
            PrevY = Y;

            MaxHp = def.MaxHp > 0 ? def.MaxHp : 1;
            Hp = MaxHp;

            float speed = def.MoveSpeed > 0f ? def.MoveSpeed : GameConfig.MoveSpeedFallback;
            MoveStep = Sloth.Math.Fixed.Mul(Sloth.Math.Fixed.FromFloat(speed), Sloth.Math.Fixed.FromFloat(GameConfig.FixedTimestep));
            DiagonalStep = Sloth.Math.Fixed.Mul(MoveStep, Sloth.Math.Fixed.FromFloat(GameConfig.DiagonalFactor));

            Weapon = def.Weapon ?? "";
            WeaponInfo = WeaponCatalog.FindByName(Weapon);
            WeaponKind = WeaponInfo != null ? WeaponInfo.Kind : -1;
            Primary = def.Primary ?? CombatProfile.DefaultFor(Weapon);
            Secondary = def.Secondary ?? Primary;
            InvulnTicks = GameConfig.SpawnInvulnTicks;
        }

        /// <summary>快照/加入帧恢复：直接落到指定左上角，重生点仍沿用地图出生点。</summary>
        public void RestorePosition(Fp x, Fp y)
        {
            X = x;
            Y = y;
            PrevX = x;
            PrevY = y;
        }

        public void SetCommand(PlayerCommand command)
        {
            MoveBits = command.MoveBits & 0x0Fu;
            AimYaw = command.AimYaw;
            AttackPressed = command.AttackPressed;
            SkillPressed = command.SkillPressed;
        }

        public void Tick(MatchState world)
        {
            FiredKind = -1;

            if (Dead)
            {
                if (DeathTimer > 0) DeathTimer--;
                if (DeathTimer == 0) Revive();
                return;
            }

            if (InvulnTicks > 0) InvulnTicks--;
            if (PrimaryCooldown > 0) PrimaryCooldown--;
            if (SkillCooldown > 0) SkillCooldown--;
            if (AttackTimer > 0) AttackTimer--;
            if (ArrowGoneTicks > 0) ArrowGoneTicks--;

            uint bits = MoveBits & 0x0Fu;
            if (bits != 0)
            {
                bool up = (bits & 1) != 0;
                bool down = (bits & 2) != 0;
                bool left = (bits & 4) != 0;
                bool right = (bits & 8) != 0;
                bool diagonal = (up || down) && (left || right);
                Fp step = diagonal ? DiagonalStep : MoveStep;

                Fp dx = 0;
                Fp dy = 0;
                if (up) dy = Sloth.Math.Fixed.Sub(dy, step);
                if (down) dy = Sloth.Math.Fixed.Add(dy, step);
                if (left) dx = Sloth.Math.Fixed.Sub(dx, step);
                if (right) dx = Sloth.Math.Fixed.Add(dx, step);

                Move(world.Map, dx, dy);

                if (dx < 0) FaceDir = 1;
                else if (dx > 0) FaceDir = 2;
                else if (dy < 0) FaceDir = 3;
                else if (dy > 0) FaceDir = 0;
            }

            UpdateAttack(world);
        }

        /// <summary>
        /// 普攻/技能分派：两档共用一套攻击动作计时，但冷却各自独立。
        /// 同帧两者都按下时普攻优先（触屏/键盘同时按住的极端情况）。
        /// </summary>
        private void UpdateAttack(MatchState world)
        {
            bool primary = AttackPressed;
            bool skill = !primary && SkillPressed;
            AttackPressed = false;
            SkillPressed = false;
            if (!primary && !skill) return;

            CombatProfile combat = skill ? Secondary : Primary;
            int cooldown = skill ? SkillCooldown : PrimaryCooldown;
            AttackTimer = GameConfig.AttackDuration;
            AttackSkill = skill ? 1 : 0;
            // 与模板 input_consume_input_system 一致：移动中锁定当前方向，站桩沿用身体朝向。
            AttackDir = MoveBits != 0 ? InputToDir(MoveBits) : FaceDir;
            if (cooldown > 0) return;

            switch (combat.Mode)
            {
                case CombatMode.Heal:
                    world.PlayerHeal(this, combat);
                    break;

                case CombatMode.Aoe:
                    world.PlayerAoe(this, combat);
                    break;

                case CombatMode.Execute:
                    world.PlayerExecute(this, AttackDir, combat);
                    break;

                case CombatMode.Bash:
                    Dash(world.Map, AttackDir, Sloth.Math.Fixed.FromFloat(combat.Dash));
                    world.PlayerBash(this, AttackDir, combat);
                    break;

                case CombatMode.Ranged:
                    FireBullet(world, combat);
                    break;

                default:
                    world.PlayerMeleeAttack(this, AimTable.SnapDirection(AimYaw, FaceDir), combat);
                    break;
            }

            if (skill) SkillCooldown = combat.Cooldown;
            else PrimaryCooldown = combat.Cooldown;
        }

        private void FireBullet(MatchState world, CombatProfile combat)
        {
            Fp dirX;
            Fp dirY;
            if (AimYaw >= 0 && AimYaw <= 254)
            {
                AimTable.Direction(AimYaw, out dirX, out dirY);
            }
            else
            {
                // 键盘玩家没有摇杆瞄准数据，退回最后一次移动朝向。
                FaceVector(FaceDir, out dirX, out dirY);
            }

            world.SpawnBullet(this, dirX, dirY, combat);
            ArrowGoneTicks = GameConfig.ArrowGoneTicks;
            // 与模板一致：只有真正生成箭才播弓弦声，被冷却吞掉的连点不响。
            FiredKind = combat.BulletKind;
        }

        /// <summary>盾撞前冲：分小步调用 Move，避免一次跨过墙体/穿过敌人。</summary>
        public void Dash(LevelMap map, int dir, Fp cells)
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
                Move(map, Sloth.Math.Fixed.Mul(ux, stepLen), Sloth.Math.Fixed.Mul(uy, stepLen));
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

        public override void TakeDamage(int amount)
        {
            if (Dead || InvulnTicks > 0) return;
            base.TakeDamage(amount);
            if (Hp <= 0) DeathTimer = GameConfig.PlayerRespawnTicks;
        }

        public void Revive()
        {
            Hp = MaxHp;
            X = Sloth.Math.Fixed.Sub(SpawnX, Sloth.Math.Fixed.Mul(Width, Half));
            Y = Sloth.Math.Fixed.Sub(SpawnY, Sloth.Math.Fixed.Mul(Height, Half));
            PrevX = X;
            PrevY = Y;
            InvulnTicks = GameConfig.SpawnInvulnTicks;
            DeathTimer = 0;
            MoveBits = 0;
            AttackPressed = false;
            SkillPressed = false;
        }
    }
}
