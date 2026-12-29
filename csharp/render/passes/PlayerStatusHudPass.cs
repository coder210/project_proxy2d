using ProjectProxy2D.Config;
using ProjectProxy2D.Render;

namespace ProjectProxy2D.Render.Passes
{
    /// <summary>
    /// 玩家状态行 @ (8,20)，POS 用视图里已经算好的实体中心（格）。
    /// 对应模板 passes/player_status_hud_pass.h，仅 ShowDebugHud 开启时绘制。
    /// </summary>
    internal static class PlayerStatusHudPass
    {
        public static void Draw(BattleRenderContext ctx, RenderView view)
        {
            float s = ctx.Scale;
            ViewPlayer localPlayer = view.LocalPlayer;
            string status;
            if (localPlayer == null)
            {
                status = "HP: --  POS:(--, --)  ST: --";
            }
            else
            {
                string pos = "POS:(" + BattleRenderContext.Fmt1(localPlayer.CenterX) + ", " +
                             BattleRenderContext.Fmt1(localPlayer.CenterY) + ")";
                if (localPlayer.Dead)
                {
                    // 模板：respawn_timer / 逻辑帧率 → 秒
                    status = "HP: 0/" + localPlayer.MaxHp + "  " + pos + "  ST:DEAD 重生" +
                             BattleRenderContext.Fmt1(localPlayer.DeathTimer * GameConfig.FixedTimestep) + "s";
                }
                else
                {
                    string st = localPlayer.AttackTimer > 0 ? "ATTACK"
                              : (localPlayer.MoveBits != 0 ? "WALK" : "IDLE");
                    string dir = localPlayer.FaceDir == 0 ? "D"
                               : localPlayer.FaceDir == 1 ? "L"
                               : localPlayer.FaceDir == 2 ? "R" : "U";
                    status = "HP: " + localPlayer.Hp + "/" + localPlayer.MaxHp + "  " + pos +
                             "  ST:" + st + " " + dir;
                }
            }
            ctx.DrawTextShadowed(status, 8f * s, 20f * s);
        }
    }
}
