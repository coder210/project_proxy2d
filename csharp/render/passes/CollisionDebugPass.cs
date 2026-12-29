using ProjectProxy2D.Config;
using ProjectProxy2D.Render;
using ProjectProxy2D.World;
using System;

namespace ProjectProxy2D.Render.Passes
{
    /// <summary>
    /// 碰撞框叠加层：ShowCollision 开启时画出地图碰撞格、玩家/敌人/子弹的碰撞盒。
    /// 对应模板 passes/drawing_collision_debug_pass.h。
    /// 坐标与逻辑侧一致（Center 是碰撞盒中心，尺寸见 Player/Enemy/Bullet 的 Width/Height）。
    /// </summary>
    internal static class CollisionDebugPass
    {
        public static void Draw(BattleRenderContext ctx, RenderView view)
        {
            LevelMap map = view.Map;
            if (map == null) return;
            float cell = ctx.Cell;
            float camX = ctx.CamX;
            float camY = ctx.CamY;

            // 地图阻挡格：与 MapPass 占位画法同口径只画可见范围
            int gx0 = Math.Max(0, (int)Math.Floor(camX / cell));
            int gy0 = Math.Max(0, (int)Math.Floor(camY / cell));
            int gx1 = Math.Min(map.Width - 1, (int)Math.Ceiling((camX + ctx.App.Width) / cell));
            int gy1 = Math.Min(map.Height - 1, (int)Math.Ceiling((camY + ctx.App.Height) / cell));
            for (int gy = gy0; gy <= gy1; gy++)
            {
                for (int gx = gx0; gx <= gx1; gx++)
                {
                    if (!map.Collidable(gx, gy)) continue;
                    Painter.Stroke(ctx.App, gx * cell - camX, gy * cell - camY, cell, cell,
                                   200, 60, 50, 200);
                }
            }

            // 玩家碰撞盒（0.8 格，中心 = CenterX/CenterY）
            float playerSide = PlayerPass.PlayerSizeCells * cell;
            for (int i = 0; i < view.Players.Count; i++)
            {
                ViewPlayer p = view.Players[i];
                if (p.Dead) continue;
                float cx = p.CenterX * cell - camX;
                float cy = p.CenterY * cell - camY;
                Painter.Stroke(ctx.App, cx - playerSide * 0.5f, cy - playerSide * 0.5f,
                               playerSide, playerSide, 40, 120, 220, 230);
            }

            // 敌人碰撞盒（0.65625 x 0.46875 格）
            float ew = 0.65625f * cell, eh = 0.46875f * cell;
            for (int i = 0; i < view.Enemies.Count; i++)
            {
                ViewEnemy e = view.Enemies[i];
                if (e.Dead) continue;
                float cx = e.CenterX * cell - camX;
                float cy = e.CenterY * cell - camY;
                Painter.Stroke(ctx.App, cx - ew * 0.5f, cy - eh * 0.5f, ew, eh,
                               220, 90, 40, 230);
            }

            // 子弹碰撞盒（魔法弹正方形，箭为细长矩形）
            for (int i = 0; i < view.Bullets.Count; i++)
            {
                ViewBullet b = view.Bullets[i];
                float bw = (b.Kind == 1 ? GameConfig.BulletHitWid * 2f : GameConfig.BulletHitWid) * cell;
                float bh = (b.Kind == 1 ? GameConfig.BulletHitWid * 2f : GameConfig.BulletHitLen) * cell;
                float cx = b.CenterX * cell - camX;
                float cy = b.CenterY * cell - camY;
                Painter.Stroke(ctx.App, cx - bw * 0.5f, cy - bh * 0.5f, bw, bh,
                               150, 60, 200, 230);
            }
        }
    }
}
