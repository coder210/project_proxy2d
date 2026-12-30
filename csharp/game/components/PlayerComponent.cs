using ProjectProxy2D.Config;
using ProjectProxy2D.World;

namespace ProjectProxy2D.Game.Components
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

    /// <summary>
    /// 玩家的纯数据组件。行为在 PlayerSystem / CombatSystem，快照搬运在 SnapshotMapper。
    /// 配置段只读；Sim 段进快照；表现段仅供渲染/音效，不参与确定性。
    /// </summary>
    internal sealed class PlayerComponent : ActorComponent
    {
        // 与当前 GameScene / input_consume_join_system 一致：0.8 格碰撞盒。
        private const float SizeCells = 0.8f;

        // ── 配置段：构造期只读，由 CharacterDef / WeaponCatalog 决定，不进快照 ──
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
        /// <summary>角色配置下标；快照下发与远端玩家渲染用。</summary>
        public readonly int CharId;

        // ── 身份/表现段 ──
        /// <summary>本地玩家槽位（单机/房主为 1），命令帧按此槽位绑定输入。</summary>
        public int Slot;
        /// <summary>玩家昵称（仅表现层名牌用，不参与确定性逻辑）。</summary>
        public string Nickname = string.Empty;

        // ── Sim 段：每逻辑帧命令，由 BattleWorld.ApplyNetworkInputs / PlayerRules.SetCommand 写入 ──
        public uint MoveBits;          // 低 4 位方向掩码，见 Protocol.InputUp/Down/Left/Right
        public int AimYaw = -1;        // 量化瞄准角 0..255；-1 表示尚未锁定
        public bool AttackPressed;     // 本帧普攻沿，Tick 后清零
        public bool SkillPressed;      // 本帧技能沿，Tick 后清零

        // ── Sim 段：本帧待结算攻击（PlayerSystem 写入，CombatSystem 同帧消费并清零）──
        public bool PendingAttack;
        // ── Sim 段：攻击与生存计时 ──
        public int AttackTimer;        // 攻击动作剩余 tick
        public int AttackDir;          // 攻击爆发时锁定的 4 向（0=下 1=左 2=右 3=上）
        public int PrimaryCooldown;    // 普攻冷却剩余 tick
        public int SkillCooldown;      // 技能冷却剩余 tick
        public int DeathTimer;         // 死亡到复活的倒计时

        // ── 表现段：仅供武器动画/音效，不进快照、不参与确定性 ──
        /// <summary>本次攻击用的是哪一档：0=普攻 1=技能（纯表现，供武器动画区分）。</summary>
        public int AttackSkill;
        /// <summary>弓：空弦帧剩余 tick（纯表现，供持握渲染）。</summary>
        public int ArrowGoneTicks;
        /// <summary>本逻辑帧发射的弹种：-1=没发射 0=箭 1=魔法弹（纯表现，供音效/渲染）。</summary>
        public int FiredKind = -1;

        public PlayerComponent(int id, CharacterDef def, Fp spawnCenterX, Fp spawnCenterY)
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
    }
}
