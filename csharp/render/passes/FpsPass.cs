using ProjectProxy2D.Render;

namespace ProjectProxy2D.Render.Passes
{
    /// <summary>
    /// 顶行 FPS @ (8,4)；0.5s 均值刷新在 GameApp::Tick 里。
    /// 对应模板 passes/draw_fps_pass.h，仅 ShowDebugHud 开启时绘制。
    /// </summary>
    internal static class FpsPass
    {
        public static void Draw(BattleRenderContext ctx, RenderView view)
        {
            float s = ctx.Scale;
            ctx.DrawTextShadowed("FPS: " + (int)(ctx.App.Fps + 0.5f), 8f * s, 4f * s);
        }
    }
}
