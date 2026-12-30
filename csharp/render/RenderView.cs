using System.Collections.Generic;
using ProjectProxy2D.Config;
using ProjectProxy2D.Game.Components;
using ProjectProxy2D.World;

namespace ProjectProxy2D.Render
{
    /// <summary>
    /// 逻辑世界到渲染层的单向视图。这里只存 float / int / 配置引用，
    /// 渲染器只读这些数据，不接触 BattleWorld、PlayerComponent、EnemyComponent、BulletComponent 等逻辑对象。
    /// </summary>
    internal sealed class RenderView
    {
        public readonly List<ViewPlayer> Players = new List<ViewPlayer>();
        public readonly List<ViewEnemy> Enemies = new List<ViewEnemy>();
        public readonly List<ViewBullet> Bullets = new List<ViewBullet>();
        public readonly List<ViewHealBurst> Bursts = new List<ViewHealBurst>();

        public LevelMap Map;
        public ViewPlayer LocalPlayer;
        public bool HasLocalPlayer;

        public int LogicTicks;
        public int LogicFps;
        public int EnemyTotal;
        public int Kills;
        public int AliveEnemies;
        public int NextEntityId;
    }

    /// <summary>玩家渲染快照。尺寸与坐标已经是插值后的像素世界单位（格）。</summary>
    internal sealed class ViewPlayer
    {
        public int Slot;
        public int CharId;
        public string Nickname = string.Empty;
        public int WeaponKind;
        public WeaponDef WeaponInfo;
        public CombatProfile Primary;
        public CombatProfile Secondary;

        public float CenterX;
        public float CenterY;
        public int Hp;
        public int MaxHp;
        public bool Dead;
        public int FaceDir;
        public int MoveBits;
        public int AimYaw;
        public int AttackTimer;
        public int AttackDir;
        public int AttackSkill;
        public int ArrowGoneTicks;
        public int PrimaryCooldown;
        public int SkillCooldown;
        public int DeathTimer;
    }

    /// <summary>敌人渲染快照。</summary>
    internal sealed class ViewEnemy
    {
        public float CenterX;
        public float CenterY;
        public int Hp;
        public int MaxHp;
        public bool Dead;
    }

    /// <summary>子弹渲染快照。子弹不做逻辑帧插值， PrevCenter 只用于无贴图时的线段画法。</summary>
    internal sealed class ViewBullet
    {
        public float CenterX;
        public float CenterY;
        public float PrevCenterX;
        public float PrevCenterY;
        public float Vx;
        public float Vy;
        public int Kind;
    }

    /// <summary>扩散波渲染快照（治疗波/周身范围伤害共用）；Progress 已经是 0..1 的 float。</summary>
    internal sealed class ViewHealBurst
    {
        public float X;
        public float Y;
        public float Radius;
        public float Progress;
        public bool IsAoe;
    }

    /// <summary>扩散波在渲染侧的运行时状态；逻辑世界不再持有它。</summary>
    internal sealed class HealBurstEffect
    {
        public Fp X;
        public Fp Y;
        public Fp Radius;
        public float RemainingTicks;
        public float LifeTicks;
        public float Progress;
        public bool IsAoe;
    }

    /// <summary>
    /// 渲染侧特效队列：消费逻辑发出的 Fp 事件，用渲染帧 dt 推进，
    /// 并在 CopyTo 时完成 Fp → float 转换。
    /// </summary>
    internal sealed class RenderEffectQueue
    {
        private readonly List<HealBurstEffect> _bursts = new List<HealBurstEffect>();

        public void Consume(IList<HealBurstEvent> events)
        {
            if (events == null) return;
            for (int i = 0; i < events.Count; i++)
            {
                HealBurstEvent ev = events[i];
                _bursts.Add(new HealBurstEffect
                {
                    X = ev.X,
                    Y = ev.Y,
                    Radius = ev.Radius,
                    RemainingTicks = ev.LifeTicks,
                    LifeTicks = ev.LifeTicks,
                    Progress = 0f,
                    IsAoe = ev.IsAoe,
                });
            }
            events.Clear();
        }

        public void Advance(float dt)
        {
            float ticks = dt / GameConfig.FixedTimestep;
            for (int i = _bursts.Count - 1; i >= 0; i--)
            {
                HealBurstEffect burst = _bursts[i];
                burst.RemainingTicks -= ticks;
                if (burst.RemainingTicks <= 0f)
                {
                    _bursts.RemoveAt(i);
                    continue;
                }
                burst.Progress = 1f - burst.RemainingTicks /
                    (burst.LifeTicks > 0f ? burst.LifeTicks : 1f);
            }
        }

        public void CopyTo(RenderView view)
        {
            for (int i = 0; i < _bursts.Count; i++)
            {
                HealBurstEffect burst = _bursts[i];
                ViewHealBurst vh = i < view.Bursts.Count ? view.Bursts[i] : new ViewHealBurst();
                if (i >= view.Bursts.Count) view.Bursts.Add(vh);

                vh.X = Sloth.Math.Fixed.ToFloat(burst.X);
                vh.Y = Sloth.Math.Fixed.ToFloat(burst.Y);
                vh.Radius = Sloth.Math.Fixed.ToFloat(burst.Radius);
                vh.Progress = burst.Progress;
                vh.IsAoe = burst.IsAoe;
            }
        }

        public void Clear()
        {
            _bursts.Clear();
        }
    }
}
