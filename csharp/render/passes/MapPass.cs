using ProjectProxy2D.Config;
using ProjectProxy2D.Render;
using ProjectProxy2D.World;
using System;

namespace ProjectProxy2D.Render.Passes
{
    /// <summary>
    /// 地图底与瓦片层（对应模板 passes/drawing_map_pass.h）。
    /// 模板 draw_map_pass 是整张地图一次画完，因此 Background/Foreground 都在实体之前。
    /// </summary>
    internal static class MapPass
    {
        public static void Draw(BattleRenderContext ctx, RenderView view)
        {
            float cell = ctx.Cell;
            // 画瓦片前先整屏铺统一中性灰白底，Background 层空瓦片透明处透出此底色。
            Painter.FillPageBackground(ctx.App);

            LevelMap map = view.Map;
            if (map == null) return;

            // 有图集时由 joy 的 tilemap 渲染器画瓦片层（动画瓦片按 ElapsedSeconds 取帧）；
            // 缺图时退回“碰撞格涂墨 + 网格线”的占位画法，避免渲染器退化成洋红占位块。
            bool tiles = DrawTileLayer(ctx, map, "Background", cell);
            if (tiles)
            {
                DrawTileLayer(ctx, map, "Foreground", cell);
            }
            else
            {
                DrawGridPlaceholder(ctx, map, cell);
            }
        }

        /// <summary>
        /// 借 joy 的 tilemap 渲染器画一层瓦片。返回 false 表示这一帧画不了瓦片
        /// （无图集 / 渲染器建不出来 / 该层不存在），调用方据此退回占位画法。
        /// </summary>
        private static bool DrawTileLayer(BattleRenderContext ctx, LevelMap map, string layerName, float cell)
        {
            if (ctx.TileRenderFailed || map == null || map.Tilemap == null || !map.TileArtAvailable)
                return false;

            if (ctx.TileRender == null)
            {
                try
                {
                    ctx.TileRender = Sloth.Scene.TilemapRender.Create(ctx.App.R2d, AssetPaths.TileBase, null, null);
                }
                catch (InvalidOperationException)
                {
                    ctx.TileRenderFailed = true;
                    return false;
                }
            }

            // 每格画布像素随窗口缩放变化，逐帧同步；相机是画布像素偏移。
            Sloth.Scene.TilemapRender.SetTilePx(ctx.TileRender, cell);
            return Sloth.Scene.TilemapRender.Layer(ctx.TileRender, map.Tilemap, layerName,
                                                ctx.CamX, ctx.CamY, (uint)(ctx.ElapsedSeconds * 1000f));
        }

        /// <summary>没有瓦片图时的占位画法：碰撞格涂墨 + 淡色网格线。</summary>
        private static void DrawGridPlaceholder(BattleRenderContext ctx, LevelMap map, float cell)
        {
            float camX = ctx.CamX;
            float camY = ctx.CamY;
            float appW = ctx.App.Width;
            float appH = ctx.App.Height;

            int gx0 = Math.Max(0, (int)Math.Floor(camX / cell));
            int gy0 = Math.Max(0, (int)Math.Floor(camY / cell));
            int gx1 = Math.Min(map.Width - 1, (int)Math.Ceiling((camX + appW) / cell));
            int gy1 = Math.Min(map.Height - 1, (int)Math.Ceiling((camY + appH) / cell));

            for (int gy = gy0; gy <= gy1; gy++)
            {
                for (int gx = gx0; gx <= gx1; gx++)
                {
                    if (map.At(gx, gy) != '#') continue;
                    float px = gx * cell - camX;
                    float py = gy * cell - camY;
                    Painter.Fill(ctx.App, px, py, cell, cell,
                                 UiPalette.InkR, UiPalette.InkG, UiPalette.InkB);
                }
            }

            // 淡色网格线（16px/格，按逻辑分辨率缩放）
            float mapW = map.Width * cell;
            float mapH = map.Height * cell;
            for (int gx = 0; gx <= map.Width; gx++)
            {
                float px = gx * cell - camX;
                if (px < 0f || px > appW) continue;
                Painter.Line(ctx.App, px, Math.Max(0f, -camY), px,
                             Math.Min(appH, mapH - camY),
                             UiPalette.LineR, UiPalette.LineG, UiPalette.LineB, 150);
            }
            for (int gy = 0; gy <= map.Height; gy++)
            {
                float py = gy * cell - camY;
                if (py < 0f || py > appH) continue;
                Painter.Line(ctx.App, Math.Max(0f, -camX), py,
                             Math.Min(appW, mapW - camX), py,
                             UiPalette.LineR, UiPalette.LineG, UiPalette.LineB, 150);
            }
        }
    }
}
