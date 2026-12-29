using System.Collections.Generic;
using ProjectProxy2D.Config;

namespace ProjectProxy2D.Game.Components
{
    /// <summary>
    /// 箭/子弹的纯数据组件。行为在 BulletSystem。
    /// 与模板一致，命中/撞墙后先保留一个 tick 供渲染，再移除。
    /// </summary>
    internal sealed class BulletComponent
    {
        private static readonly Fp Half = Sloth.Math.Fixed.FromFloat(0.5f);

        // ── Sim 段：身份与坐标 ──
        public int Id;                 // NextEntityId 分配的实体 ID
        public int OwnerId;            // 发射者 Player.Id
        public Fp X;                   // 碰撞盒左上角，Q32.32 定点
        public Fp Y;

        // ── 表现段：渲染插值用，不进快照 ──
        public Fp PrevX;
        public Fp PrevY;

        // ── Sim 段：运动与碰撞 ──
        public Fp Vx;                  // 速度，格/秒
        public Fp Vy;
        public Fp Width;               // 碰撞盒尺寸
        public Fp Height;
        public int LifeTicks;          // 剩余存活 tick，归零后标记 RemoveAfterTick
        public int Damage;
        public bool Pierce;            // 命中后继续飞行（法师魔弹）
        public readonly List<int> HitIds = new List<int>();   // 已穿透过的敌人，避免同一发重复结算
        public Fp Knockback;           // 击退速度，格/秒；0 表示不击退
        public int KnockbackTicks;     // 击退持续 tick
        public bool RemoveAfterTick;   // 本帧命中/撞墙/超时，下一帧清理（保留一帧供渲染）
        public bool Removed;           // 已清理，Cleanup 会移出列表

        // ── 表现段 ──
        public int Kind;               // 0=箭 1=魔法弹（纯表现，不参与校验和）

        public Fp CenterX => Sloth.Math.Fixed.Add(X, Sloth.Math.Fixed.Mul(Width, Half));
        public Fp CenterY => Sloth.Math.Fixed.Add(Y, Sloth.Math.Fixed.Mul(Height, Half));

        public BulletComponent(int id, int ownerId, Fp x, Fp y, Fp vx, Fp vy, CombatProfile combat)
        {
            Id = id;
            OwnerId = ownerId;
            X = x;
            Y = y;
            PrevX = x;
            PrevY = y;
            Vx = vx;
            Vy = vy;
            Kind = combat.BulletKind;
            if (Kind == 1)
            {
                // 魔法弹：短粗方形弹体，贴图不用箭。
                Width = Sloth.Math.Fixed.FromFloat(GameConfig.BulletHitWid * 2f);
                Height = Width;
            }
            else
            {
                Width = Sloth.Math.Fixed.FromFloat(GameConfig.BulletHitWid);
                Height = Sloth.Math.Fixed.FromFloat(GameConfig.BulletHitLen);
            }
            Damage = combat.Damage;
            Pierce = combat.Pierce;
            Knockback = Sloth.Math.Fixed.FromFloat(combat.Knockback);
            KnockbackTicks = combat.KnockbackTicks;
            LifeTicks = GameConfig.BulletLifeTicks;
        }
    }
}
