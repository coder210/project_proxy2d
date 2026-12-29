using ProjectProxy2D.Render;

namespace ProjectProxy2D.Render.Passes
{
    /// <summary>
    /// 扩散波特效：以施法者为中心的方框，随进度向外扩散并淡出。
    /// 治疗波绿色、周身范围伤害橙红，共用 RenderEffectQueue 的特效队列。
    /// </summary>
    internal static class BurstPass
    {
        public static void Draw(BattleRenderContext ctx, RenderView view)
        {
            float cell = ctx.Cell;
            for (int i = 0; i < view.Bursts.Count; i++)
            {
                ViewHealBurst burst = view.Bursts[i];
                float bx = burst.X * cell - ctx.CamX;
                float by = burst.Y * cell - ctx.CamY;
                float p = burst.Progress;   // 0 → 1
                float half = burst.Radius * cell * (0.25f + 0.75f * p);
                int alpha = (int)(220f * (1f - p));
                if (alpha <= 0) continue;
                if (burst.IsAoe)
                    Painter.Stroke(ctx.App, bx - half, by - half, half * 2f, half * 2f,
                                   230, 110, 60, alpha);
                else
                    Painter.Stroke(ctx.App, bx - half, by - half, half * 2f, half * 2f,
                                   90, 230, 140, alpha);
            }
        }
    }
}
