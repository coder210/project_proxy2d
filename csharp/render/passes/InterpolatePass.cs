using ProjectProxy2D.Game;
using ProjectProxy2D.Game.Components;
using ProjectProxy2D.Render;
using ProjectProxy2D.World;

namespace ProjectProxy2D.Render.Passes
{
    /// <summary>
    /// 定点数 → 浮点数的转换边界之一（另一处是 RenderEffectQueue）。
    /// 按 renderAlpha 把 30Hz 逻辑帧位置插值成渲染帧位置；只在渲染帧调用，不写任何逻辑状态。
    /// 对应模板 passes/interpolate_pass.h（原 ViewBuilder）。
    /// </summary>
    internal static class InterpolatePass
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
