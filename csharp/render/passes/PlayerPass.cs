using ProjectProxy2D.Config;
using ProjectProxy2D.Net;
using ProjectProxy2D.Render;
using System.Collections.Generic;

namespace ProjectProxy2D.Render.Passes
{
    /// <summary>每个玩家（本地 + 远端）各一份的纯渲染状态，按实体 Slot 缓存。</summary>
    internal sealed class PlayerVisual
    {
        public PlayerAnimator Anim;
        public HeldWeaponRenderer Weapon;
        public bool PrevAttack;
    }

    /// <summary>
    /// 玩家序列帧动画推进与绘制（对应模板 passes/draw_player_pass.h，
    /// 动画部分现在直接用 PlayerAnimator 的状态机）。纯渲染，不写回任何逻辑状态。
    /// </summary>
    internal static class PlayerPass
    {
        // 语义：1 格 = 1 米。玩家可见本体与碰撞盒都取 0.8 格，
        // 避免以后只改视觉或只改碰撞导致两者错位。
        internal const float PlayerSizeCells = 0.8f;
        // 玩家贴图是 64x64，不透明本体只有 43x42（约占画布 0.67），四周是透明留白。
        // 目标：可见本体 = 一格宽度的 80%（0.8 * 16 = 12.8 px），
        // 所以绘制尺寸要按 "目标占比 / 本体占比" 反推，而不是直接用 0.8 格去画。
        // 这段只服务于"没有序列帧素材时"的占位画法。
        private const float PlayerBodyRatio = 43.0f / 64.0f;
        private const float PlayerVisibleCells = PlayerSizeCells;
        private const float PlayerDrawCells = PlayerVisibleCells / PlayerBodyRatio;   // ≈ 1.19 格

        /// <summary>
        /// 模板 player_render_pass 里的动画推进：参数只取"是否在移动 / 朝向 / 攻击沿"，
        /// 用渲染帧 dt 推进（12 FPS 取帧）。攻击 trigger 取按键/触屏的按下沿（松开再按才算一次）。
        /// </summary>
        public static void UpdateAnimation(BattleRenderContext ctx, float dt, RenderView view, int localMask)
        {
            if (view == null) return;

            int moveMask = localMask & Protocol.InputDirMask;
            // 只按左右改变朝向；上下沿用上一次朝向，避免上下走时左右抖动（与模板一致）。
            if ((moveMask & Protocol.InputRight) != 0) ctx.FaceDir = 2;
            else if ((moveMask & Protocol.InputLeft) != 0) ctx.FaceDir = 1;

            bool localAttackHeld = (localMask & Protocol.InputAttack) != 0;
            bool localAttackTrigger = localAttackHeld && !ctx.PrevAttack;
            ctx.PrevAttack = localAttackHeld;

            for (int i = 0; i < view.Players.Count; i++)
            {
                ViewPlayer p = view.Players[i];
                PlayerVisual visual = EnsureVisual(ctx, p);
                if (visual?.Anim == null) continue;

                if (p == view.LocalPlayer)
                {
                    visual.Anim.Update(dt, moveMask != 0, ctx.FaceDir,
                                       localAttackTrigger, false, p.Dead);
                }
                else
                {
                    // 远端玩家：用命令帧写入的逻辑状态驱动动画。
                    bool attacking = p.AttackTimer > 0 && !p.Dead;
                    bool trigger = attacking && !visual.PrevAttack;
                    visual.PrevAttack = attacking;
                    visual.Anim.Update(dt, p.MoveBits != 0, p.FaceDir, trigger, false, p.Dead);
                }
            }
        }

        public static void Draw(BattleRenderContext ctx, RenderView view)
        {
            RemoveStaleVisuals(ctx, view);
            float cell = ctx.Cell;

            // 玩家实体（本地 + 远端）都按视图里插值后的位置绘制。
            for (int i = 0; i < view.Players.Count; i++)
            {
                ViewPlayer player = view.Players[i];
                PlayerVisual visual = EnsureVisual(ctx, player);
                if (visual?.Anim == null) continue;

                float playerPx = player.CenterX * cell - ctx.CamX;
                float playerPy = player.CenterY * cell - ctx.CamY;
                bool hasSprite = visual.Anim.Available;
                float roleScale = hasSprite ? visual.Anim.RoleScale(cell) : cell / 64f;

                // 模板绘制顺序：攻击必在身前；待机时近战垫在身后（肩后竖举），
                // 远程(弓)持于身前画在身前，保证不同角色的武器始终可见。
                bool attacking = player.AttackTimer > 0 && !player.Dead;
                bool weaponFront = attacking || player.WeaponKind == 0;
                if (hasSprite && visual.Weapon != null && !weaponFront)
                    visual.Weapon.Draw(player, playerPx, playerPy, roleScale, cell,
                                       visual.Anim.FlipH);

                if (hasSprite)
                {
                    // 模板 draw_player_pass：帧高 = 1 格，绕帧中心绘制，朝右时水平翻转
                    visual.Anim.Draw(playerPx, playerPy, cell);
                }
                else
                {
                    // 序列帧素材缺失时才退回旧的静态色块/整图绘制
                    Painter.Sprite(ctx.App, ctx.App.Content.PlayerImage, playerPx, playerPy,
                                   cell * PlayerDrawCells,
                                   UiPalette.PlayerR, UiPalette.PlayerG, UiPalette.PlayerB);
                }

                if (hasSprite && visual.Weapon != null && weaponFront)
                    visual.Weapon.Draw(player, playerPx, playerPy, roleScale, cell,
                                       visual.Anim.FlipH);

                // 玩家血条与敌人一致：水平悬浮在精灵正上方（约 1 格高处）。
                ctx.HpBars.DrawPlayer(player, playerPx, playerPy, cell, cell);
            }
        }

        private static PlayerVisual EnsureVisual(BattleRenderContext ctx, ViewPlayer p)
        {
            // 键必须用 Slot：RemoveStaleVisuals 按视图里的 Slot 判断，
            // 而 Player.Id 是 entity id（单机里是 11），按 Id 存会每帧被误判为离场并重建。
            if (ctx.Visuals.TryGetValue(p.Slot, out PlayerVisual visual)) return visual;

            CharacterDef def = CharacterCatalog.Get(p.CharId);
            visual = new PlayerVisual
            {
                Anim = new PlayerAnimator(ctx.App, def),
                Weapon = new HeldWeaponRenderer(ctx.App, def),
            };
            ctx.Visuals[p.Slot] = visual;
            return visual;
        }

        /// <summary>清理已离场玩家的动画缓存，避免长时间房间内字典无限增长。</summary>
        private static void RemoveStaleVisuals(BattleRenderContext ctx, RenderView view)
        {
            if (ctx.Visuals.Count == 0) return;
            ctx.StaleIds.Clear();
            foreach (KeyValuePair<int, PlayerVisual> kv in ctx.Visuals)
            {
                bool stillPresent = false;
                for (int i = 0; i < view.Players.Count; i++)
                {
                    if (view.Players[i].Slot == kv.Key) { stillPresent = true; break; }
                }
                if (!stillPresent) ctx.StaleIds.Add(kv.Key);
            }
            for (int i = 0; i < ctx.StaleIds.Count; i++)
            {
                if (ctx.Visuals.TryGetValue(ctx.StaleIds[i], out PlayerVisual stale))
                {
                    stale.Weapon?.Destroy();
                    ctx.Visuals.Remove(ctx.StaleIds[i]);
                }
            }
        }
    }
}
