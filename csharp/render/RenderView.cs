using System.Collections.Generic;
using ProjectProxy2D.Config;
using ProjectProxy2D.Game;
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

    /// <summary>
    /// 定点数 → 浮点数的转换边界之一（另一处是 RenderEffectQueue）。
    /// 只在渲染帧调用，不写任何逻辑状态。
    /// </summary>
    internal static class ViewBuilder
    {
        public static void Build(RenderView view, BattleWorld battle, PlayerComponent localPlayer,
                                 float renderAlpha, int logicTicks, int logicFps, int levelId,
                                 RenderEffectQueue effects)
        {
            view.Players.Clear();
            view.Enemies.Clear();
            view.Bullets.Clear();
            view.Bursts.Clear();
            view.Map = battle?.Map;
            view.LocalPlayer = null;
            view.HasLocalPlayer = localPlayer != null;
            view.LogicTicks = logicTicks;
            view.LogicFps = logicFps;
            view.EnemyTotal = LevelMap.EnemyTotal(levelId);
            view.Kills = battle != null ? battle.Kills : 0;
            view.AliveEnemies = 0;
            view.NextEntityId = battle != null ? battle.NextEntityId : 0;

            if (battle == null) return;

            for (int i = 0; i < battle.Players.Count; i++)
            {
                PlayerComponent p = battle.Players[i];
                ViewPlayer vp = i < view.Players.Count ? view.Players[i] : new ViewPlayer();
                if (i >= view.Players.Count) view.Players.Add(vp);

                vp.Slot = p.Slot;
                vp.CharId = p.CharId;
                vp.Nickname = p.Nickname ?? string.Empty;
                vp.WeaponKind = p.WeaponKind;
                vp.WeaponInfo = p.WeaponInfo;
                vp.Primary = p.Primary;
                vp.Secondary = p.Secondary;
                vp.CenterX = LerpCenter(p.PrevX, p.X, p.Width, renderAlpha);
                vp.CenterY = LerpCenter(p.PrevY, p.Y, p.Height, renderAlpha);
                vp.Hp = p.Hp;
                vp.MaxHp = p.MaxHp;
                vp.Dead = p.Dead;
                vp.FaceDir = p.FaceDir;
                vp.MoveBits = (int)p.MoveBits;
                vp.AimYaw = p.AimYaw;
                vp.AttackTimer = p.AttackTimer;
                vp.AttackDir = p.AttackDir;
                vp.AttackSkill = p.AttackSkill;
                vp.ArrowGoneTicks = p.ArrowGoneTicks;
                vp.PrimaryCooldown = p.PrimaryCooldown;
                vp.SkillCooldown = p.SkillCooldown;
                vp.DeathTimer = p.DeathTimer;

                if (p == localPlayer) view.LocalPlayer = vp;
            }

            for (int i = 0; i < battle.Enemies.Count; i++)
            {
                EnemyComponent e = battle.Enemies[i];
                ViewEnemy ve = i < view.Enemies.Count ? view.Enemies[i] : new ViewEnemy();
                if (i >= view.Enemies.Count) view.Enemies.Add(ve);

                ve.CenterX = LerpCenter(e.PrevX, e.X, e.Width, renderAlpha);
                ve.CenterY = LerpCenter(e.PrevY, e.Y, e.Height, renderAlpha);
                ve.Hp = e.Hp;
                ve.MaxHp = e.MaxHp;
                ve.Dead = e.Dead;
                if (!e.Dead) view.AliveEnemies++;
            }

            for (int i = 0; i < battle.Bullets.Count; i++)
            {
                BulletComponent b = battle.Bullets[i];
                ViewBullet vb = i < view.Bullets.Count ? view.Bullets[i] : new ViewBullet();
                if (i >= view.Bullets.Count) view.Bullets.Add(vb);

                vb.CenterX = Sloth.Math.Fixed.ToFloat(b.CenterX);
                vb.CenterY = Sloth.Math.Fixed.ToFloat(b.CenterY);
                vb.PrevCenterX = Sloth.Math.Fixed.ToFloat(b.PrevX) +
                                 Sloth.Math.Fixed.ToFloat(b.Width) * 0.5f;
                vb.PrevCenterY = Sloth.Math.Fixed.ToFloat(b.PrevY) +
                                 Sloth.Math.Fixed.ToFloat(b.Height) * 0.5f;
                vb.Vx = Sloth.Math.Fixed.ToFloat(b.Vx);
                vb.Vy = Sloth.Math.Fixed.ToFloat(b.Vy);
                vb.Kind = b.Kind;
            }

            effects?.CopyTo(view);
        }

        private static float LerpCenter(Fp prev, Fp current, Fp size, float alpha)
        {
            return Sloth.Math.Ft.Lerp(Sloth.Math.Fixed.ToFloat(prev),
                                     Sloth.Math.Fixed.ToFloat(current), alpha) +
                   Sloth.Math.Fixed.ToFloat(size) * 0.5f;
        }
    }
}
