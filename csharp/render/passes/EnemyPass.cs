using ProjectProxy2D.Render;

namespace ProjectProxy2D.Render.Passes
{
    /// <summary>
    /// 敌人实体与头顶血条（对应模板 passes/draw_enemy_pass.h 的占位表现，
    /// 贴图缺失时退回墨色方块）。
    /// </summary>
    internal static class EnemyPass
    {
        private const float EnemyDrawCells = 1.0f;

        public static void Draw(BattleRenderContext ctx, RenderView view)
        {
            float cell = ctx.Cell;
            for (int i = 0; i < view.Enemies.Count; i++)
            {
                ViewEnemy enemy = view.Enemies[i];
                if (enemy.Dead) continue;

                // 敌人同样使用插值后的位置，消除 30Hz 逻辑步进的顿挫。
                float ex = enemy.CenterX * cell - ctx.CamX;
                float ey = enemy.CenterY * cell - ctx.CamY;
                Painter.Sprite(ctx.App, ctx.App.Content.EnemyImage, ex, ey,
                               cell * EnemyDrawCells, 40, 40, 45);

                // 模板 draw_enemy_pass：与玩家同款胶囊血条，水平悬浮在精灵正上方。
                ctx.HpBars.DrawEnemy(enemy, ex, ey, cell, cell * EnemyDrawCells);
            }
        }
    }
}
