using JoyGame.Config;

namespace JoyGame.Game
{
    /// <summary>一帧玩家输入；单机与联机共用同一条命令管道。</summary>
    internal readonly struct PlayerCommand
    {
        public readonly int PlayerId;
        public readonly uint MoveBits;
        public readonly int AimYaw;
        public readonly bool AttackPressed;

        public PlayerCommand(int playerId, uint moveBits, int aimYaw, bool attackPressed)
        {
            PlayerId = playerId;
            MoveBits = moveBits;
            AimYaw = aimYaw;
            AttackPressed = attackPressed;
        }
    }

    internal sealed class Player : Actor
    {
        // 与当前 PlayScene / input_consume_join_system 一致：0.8 格碰撞盒。
        private const float SizeCells = 0.8f;

        public readonly Fp SpawnX;
        public readonly Fp SpawnY;
        public readonly string Weapon;
        public readonly WeaponDef WeaponInfo;
        public readonly int WeaponKind;   // 0=远程 1=近战 -1=无武器
        public readonly Fp MoveStep;
        public readonly Fp DiagonalStep;

        /// <summary>本地玩家槽位（单机/房主为 1），命令帧按此槽位绑定输入。</summary>
        public int Slot;
        /// <summary>角色配置下标；快照下发与远端玩家渲染用。</summary>
        public readonly int CharId;

        public uint MoveBits;
        public int AimYaw = -1;
        public bool AttackPressed;
        public int AttackTimer;
        public int AttackDir;         // 攻击爆发时锁定的 4 向（0=下 1=左 2=右 3=上）
        public int ArrowGoneTicks;    // 弓：空弦帧剩余 tick（纯表现，供持握渲染）
        public int AttackCooldown;
        public int BulletCooldown;
        public int MeleeCooldown;
        public int DeathTimer;
        /// <summary>本逻辑帧是否真正发射了远程武器（纯表现，供场景播弓箭音效）。</summary>
        public bool FiredThisTick;

        public Player(int id, CharacterDef def, Fp spawnCenterX, Fp spawnCenterY)
        {
            Id = id;
            CharId = def.Id;
            Width = Joy.JMath.Fixed.FromFloat(SizeCells);
            Height = Width;
            SpawnX = spawnCenterX;
            SpawnY = spawnCenterY;
            X = Joy.JMath.Fixed.Sub(spawnCenterX, Joy.JMath.Fixed.Mul(Width, Half));
            Y = Joy.JMath.Fixed.Sub(spawnCenterY, Joy.JMath.Fixed.Mul(Height, Half));
            PrevX = X;
            PrevY = Y;

            MaxHp = def.MaxHp > 0 ? def.MaxHp : 1;
            Hp = MaxHp;

            float speed = def.MoveSpeed > 0f ? def.MoveSpeed : GameConfig.MoveSpeedFallback;
            MoveStep = Joy.JMath.Fixed.Mul(Joy.JMath.Fixed.FromFloat(speed), Joy.JMath.Fixed.FromFloat(GameConfig.FixedTimestep));
            DiagonalStep = Joy.JMath.Fixed.Mul(MoveStep, Joy.JMath.Fixed.FromFloat(GameConfig.DiagonalFactor));

            Weapon = def.Weapon ?? "";
            WeaponInfo = WeaponCatalog.FindByName(Weapon);
            WeaponKind = WeaponInfo != null ? WeaponInfo.Kind : -1;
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
        }

        public void Tick(MatchState world)
        {
            FiredThisTick = false;

            if (Dead)
            {
                if (DeathTimer > 0) DeathTimer--;
                if (DeathTimer == 0) Revive();
                return;
            }

            if (InvulnTicks > 0) InvulnTicks--;
            if (AttackCooldown > 0) AttackCooldown--;
            if (AttackTimer > 0) AttackTimer--;
            if (ArrowGoneTicks > 0) ArrowGoneTicks--;
            if (BulletCooldown > 0) BulletCooldown--;
            if (MeleeCooldown > 0) MeleeCooldown--;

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
                if (up) dy = Joy.JMath.Fixed.Sub(dy, step);
                if (down) dy = Joy.JMath.Fixed.Add(dy, step);
                if (left) dx = Joy.JMath.Fixed.Sub(dx, step);
                if (right) dx = Joy.JMath.Fixed.Add(dx, step);

                Move(world.Map, dx, dy);

                if (dx < 0) FaceDir = 1;
                else if (dx > 0) FaceDir = 2;
                else if (dy < 0) FaceDir = 3;
                else if (dy > 0) FaceDir = 0;
            }

            UpdateAttack(world);
        }

        private void UpdateAttack(MatchState world)
        {
            if (!AttackPressed) return;
            AttackPressed = false;
            AttackTimer = GameConfig.AttackDuration;
            // 与模板 input_consume_input_system 一致：移动中锁定当前方向，站桩沿用身体朝向。
            AttackDir = MoveBits != 0 ? InputToDir(MoveBits) : FaceDir;

            if (WeaponKind == 1)
            {
                if (MeleeCooldown > 0) return;
                int dir = AimTable.SnapDirection(AimYaw, FaceDir);
                world.PlayerMeleeAttack(this, dir);
                MeleeCooldown = GameConfig.MeleeCooldown;
                return;
            }

            if (WeaponKind != 0) return;
            if (BulletCooldown > 0) return;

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

            world.SpawnBullet(this, dirX, dirY);
            BulletCooldown = GameConfig.BulletCooldown;
            ArrowGoneTicks = GameConfig.ArrowGoneTicks;
            // 与模板一致：只有真正生成箭才播弓弦声，被冷却吞掉的连点不响。
            FiredThisTick = true;
        }

        /// <summary>模板 protocol.h 的 input_to_dir：0=下 1=左 2=右 3=上。</summary>
        private static int InputToDir(uint bits)
        {
            if ((bits & (uint)JoyGame.Net.Protocol.InputDown) != 0) return 0;
            if ((bits & (uint)JoyGame.Net.Protocol.InputLeft) != 0) return 1;
            if ((bits & (uint)JoyGame.Net.Protocol.InputRight) != 0) return 2;
            if ((bits & (uint)JoyGame.Net.Protocol.InputUp) != 0) return 3;
            return 0;
        }

        private static void FaceVector(int faceDir, out Fp dx, out Fp dy)
        {
            dx = 0;
            dy = 0;
            switch (faceDir)
            {
                case 0: dy = Joy.JMath.Fixed.One(); break;                    // 下
                case 1: dx = Joy.JMath.Fixed.Sub(0, Joy.JMath.Fixed.One()); break;      // 左
                case 2: dx = Joy.JMath.Fixed.One(); break;                    // 右
                default: dy = Joy.JMath.Fixed.Sub(0, Joy.JMath.Fixed.One()); break;     // 上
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
            X = Joy.JMath.Fixed.Sub(SpawnX, Joy.JMath.Fixed.Mul(Width, Half));
            Y = Joy.JMath.Fixed.Sub(SpawnY, Joy.JMath.Fixed.Mul(Height, Half));
            PrevX = X;
            PrevY = Y;
            InvulnTicks = GameConfig.SpawnInvulnTicks;
            DeathTimer = 0;
            MoveBits = 0;
            AttackPressed = false;
        }
    }
}
