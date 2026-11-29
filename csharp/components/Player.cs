using JoyGame.Config;
using JoyGame.Runtime;

namespace JoyGame.Components
{
    /// <summary>玩家：模板 player_component + health_component + action_state_component 的合集。</summary>
    internal sealed class Player
    {
        public int Id;
        public int Conv;
        public int CharId;

        public readonly LogicPosition Pos;

        public int Hp = GameConfig.PlayerMaxHp;
        public int MaxHp = GameConfig.PlayerMaxHp;
        public bool Dead;
        public int RespawnTimer;
        public int SpawnInvuln = GameConfig.SpawnInvulnTicks;

        public long SpawnX;
        public long SpawnY;

        public long Speed;                       // fp（格/秒）
        public int WeaponId = -1;                // 模板 PlayerComponent.weapon_id
        public WeaponKind Weapon = WeaponKind.Melee;

        public int Dir;                          // 0=下 1=左 2=右 3=上
        public int AimYaw = 255;                 // 量化瞄准角，255=无效
        public int AttackTimer;
        public int MeleeCooldown;
        public int BulletCooldown;
        public int ArrowGoneTimer;
        public int KnockbackTimer;
        public long KnockbackX;
        public long KnockbackY;

        public int DirMask;                      // 本帧方向位掩码
        public bool Attack;                      // 本帧是否开火
        public bool HasAttackEvent;              // 模板 PlayerEventInput 的 ATTACK_MELEE

        public Player(long x, long y)
        {
            Pos = new LogicPosition(x, y);
            SpawnX = x;
            SpawnY = y;
        }

        public bool Alive => !Dead && Hp > 0;
    }
}
