using ProjectProxy2D.Render;

namespace ProjectProxy2D.Render.Passes
{
    /// <summary>
    /// 相机跟随"插值后"的玩家；客户端在 loading/join 完成前先把地图摆到中间。
    /// 对应模板 passes/camera_follow_pass.h。
    /// </summary>
    internal static class CameraFollowPass
    {
        public static void Update(BattleRenderContext ctx, RenderView view)
        {
            if (view == null || view.Map == null) return;
            float cell = ctx.Cell;
            float mapW = view.Map.Width * cell;
            float mapH = view.Map.Height * cell;

            ViewPlayer focus = view.LocalPlayer;
            if (focus == null && view.Players.Count > 0) focus = view.Players[0];
            if (focus == null)
            {
                ctx.CamX = mapW > ctx.App.Width ? (mapW - ctx.App.Width) * 0.5f : 0f;
                ctx.CamY = mapH > ctx.App.Height ? (mapH - ctx.App.Height) * 0.5f : 0f;
                return;
            }

            // 视图坐标已经是插值后的 float，相机不再碰定点数。
            float px = focus.CenterX * cell;
            float py = focus.CenterY * cell;

            ctx.CamX = mapW > ctx.App.Width ? Clamp(px - ctx.App.Width * 0.5f, 0f, mapW - ctx.App.Width)
                                            : (mapW - ctx.App.Width) * 0.5f;
            ctx.CamY = mapH > ctx.App.Height ? Clamp(py - ctx.App.Height * 0.5f, 0f, mapH - ctx.App.Height)
                                             : (mapH - ctx.App.Height) * 0.5f;
        }

        private static float Clamp(float v, float lo, float hi)
        {
            return v < lo ? lo : (v > hi ? hi : v);
        }
    }
}
