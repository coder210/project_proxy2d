using ProjectProxy2D.Config;
using ProjectProxy2D.Render;
using Font = Sloth.R2d.Font;

namespace ProjectProxy2D.Render.Passes
{
    /// <summary>
    /// 右上角剩余敌人纸片 + 技能冷却提示（对应模板 passes/enemy_counter_hud_pass.h）。
    /// 无论 ShowDebugHud 是否开启都常显。
    /// </summary>
    internal static class EnemyCounterHudPass
    {
        public static void Draw(BattleRenderContext ctx, RenderView view)
        {
            if (view == null) return;
            float s = ctx.Scale;

            int total = view.EnemyTotal;
            int remaining = total - view.Kills;
            if (remaining < 0) remaining = 0;
            if (remaining > total) remaining = total;
            string counter = "剩余 " + remaining + " / " + total;
            Font font = ctx.App.Content.FontSmall;
            if (font != null)
            {
                int tw = ctx.TextWidth(font, counter);
                const float padX = 8f;
                const float padY = 3f;
                float w = tw + padX * 2f * s;
                float h = (14f + padY * 2f) * s;
                // 暂停按钮：右上角 36x36、边距 8；敌人纸片放在它正下方，右对齐。
                float x = ctx.App.Width - w - 8f * s;
                float y = (8f + 36f + 8f) * s;

                Painter.Fill(ctx.App, x + 1.5f * s, y + 1.5f * s, w, h, 0, 0, 0, 25);
                Painter.Fill(ctx.App, x, y, w, h, 250, 250, 250, 150);
                Painter.Stroke(ctx.App, x, y, w, h, 70, 70, 80, 150);
                Painter.Fill(ctx.App, x, y, 3f * s, h, 200, 60, 50, 200);

                // 剩余数量少时用朱砂色，提醒快清完了。
                int tr = remaining <= 10 ? 190 : 40;
                int tg = remaining <= 10 ? 50 : 40;
                int tb = remaining <= 10 ? 40 : 45;
                Painter.Text(ctx.App, counter, x + padX * s, y + padY * s, tr, tg, tb);
            }

            // 技能冷却：普攻(Space/A) 与技能(J/X) 各自独立计时，就绪时显示 READY。
            ViewPlayer localPlayer = view.LocalPlayer;
            if (localPlayer != null)
            {
                string primary = localPlayer.PrimaryCooldown > 0
                    ? BattleRenderContext.Fmt1(localPlayer.PrimaryCooldown * GameConfig.FixedTimestep) + "s" : "READY";
                string skill = localPlayer.SkillCooldown > 0
                    ? BattleRenderContext.Fmt1(localPlayer.SkillCooldown * GameConfig.FixedTimestep) + "s" : "READY";
                ctx.DrawTextShadowed("普攻:" + primary + "  技能:" + skill, 8f * s, 52f * s);
            }
        }
    }
}
