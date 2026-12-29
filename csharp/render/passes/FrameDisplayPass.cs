using ProjectProxy2D.Render;

namespace ProjectProxy2D.Render.Passes
{
    /// <summary>
    /// 逻辑帧信息行 @ (8,36)；Enemies 只数存活敌人（模板死亡实体立即销毁）。
    /// 对应模板 passes/frame_display_pass.h，仅 ShowDebugHud 开启时绘制。
    /// </summary>
    internal static class FrameDisplayPass
    {
        public static void Draw(BattleRenderContext ctx, RenderView view)
        {
            float s = ctx.Scale;
            ctx.DrawTextShadowed("Frame: " + view.LogicTicks + "  LogicFPS: " + view.LogicFps +
                                 "  Enemies: " + view.AliveEnemies + "  EID: " + view.NextEntityId,
                                 8f * s, 36f * s);
        }
    }
}
