using ProjectProxy2D.Render;
using System;
using Image = Sloth.R2d.Image;

namespace ProjectProxy2D.Render.Passes
{
    /// <summary>
    /// 飞行中的箭与魔法弹（对应模板 passes/draw_bullet_pass.h：
    /// tilesheet row9 col7 箭贴图，按速度方向旋转）。
    /// </summary>
    internal static class BulletPass
    {
        public static void Draw(BattleRenderContext ctx, RenderView view)
        {
            float cell = ctx.Cell;
            Image arrow = GetArrowImage(ctx);
            for (int i = 0; i < view.Bullets.Count; i++)
            {
                ViewBullet bullet = view.Bullets[i];
                float x1 = bullet.CenterX * cell - ctx.CamX;
                float y1 = bullet.CenterY * cell - ctx.CamY;

                if (arrow != null || bullet.Kind == 1)
                {
                    if (bullet.Kind == 1)
                    {
                        // 魔法弹：亮紫方块 + 白色内芯（不套箭贴图）。
                        float side = cell * 0.45f;
                        Painter.Fill(ctx.App, x1 - side * 0.5f, y1 - side * 0.5f, side, side, 196, 138, 255, 235);
                        float core = side * 0.45f;
                        Painter.Fill(ctx.App, x1 - core * 0.5f, y1 - core * 0.5f, core, core, 255, 244, 255, 255);
                        continue;
                    }

                    float vx = bullet.Vx;
                    float vy = bullet.Vy;
                    float ang = (vx == 0f && vy == 0f)
                        ? 0f
                        : (float)Math.Atan2(vy, vx) + (float)(Math.PI * 0.5);
                    float scale = cell / 64f;   // 箭贴图 1 米 = 1 格
                    Sloth.R2d.R2dRenderer.ImageDrawExScalar(arrow, 448f, 576f, 64f, 64f,
                        x1, y1, ang, scale, scale, 32f, 32f);
                }
                else
                {
                    // 图集缺失时的替代画法：上一帧中心到当前帧中心的线段
                    float x0 = bullet.PrevCenterX * cell - ctx.CamX;
                    float y0 = bullet.PrevCenterY * cell - ctx.CamY;
                    Painter.Line(ctx.App, x0, y0, x1, y1,
                                 UiPalette.AccentR, UiPalette.AccentG, UiPalette.AccentB, 255);
                }
            }
        }

        /// <summary>懒加载飞行箭贴图（tilesheet.png）；失败返回 null，调用方退回线段画法。</summary>
        private static Image GetArrowImage(BattleRenderContext ctx)
        {
            if (ctx.ArrowImageTried) return ctx.ArrowImage;
            ctx.ArrowImageTried = true;
            try { ctx.ArrowImage = Sloth.R2d.Image.Create(ctx.App.R2d, "tilesheet.png"); }
            catch (InvalidOperationException) { ctx.ArrowImage = null; }
            return ctx.ArrowImage;
        }
    }
}
