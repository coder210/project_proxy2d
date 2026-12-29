using ProjectProxy2D.Config;
using ProjectProxy2D.Render;
using ProjectProxy2D.Scenes;
using System.Collections.Generic;
using Font = Sloth.R2d.Font;
using Image = Sloth.R2d.Image;
using TilemapRender = Sloth.Scene.TilemapRender;

namespace ProjectProxy2D.Render.Passes
{
    /// <summary>
    /// 所有渲染 pass 共享的纯渲染状态（对应模板 passes/*.h 里反复传入的 Context* ctx）。
    /// 只读 RenderView，不持有也不修改任何逻辑世界状态；只供 BattleRenderer 与各 *Pass 使用。
    /// </summary>
    internal sealed class BattleRenderContext
    {
        public readonly GameApp App;
        public readonly HpBarRenderer HpBars;
        public readonly Dictionary<int, PlayerVisual> Visuals = new Dictionary<int, PlayerVisual>();
        public readonly List<int> StaleIds = new List<int>();

        // joy tilemap 瓦片层渲染器（懒建）与箭贴图（懒加载）
        public TilemapRender TileRender;
        public bool TileRenderFailed;
        public Image ArrowImage;
        public bool ArrowImageTried;

        public int FaceDir = 1;
        public bool PrevAttack;
        public float ElapsedSeconds;   // 传给渲染器，用于动画瓦片取帧
        public float CamX;
        public float CamY;

        /// <summary>模板 ctx->show_debug_hud：默认关闭，F1 切换。</summary>
        public bool ShowDebugHud;

        public BattleRenderContext(GameApp app)
        {
            App = app;
            HpBars = new HpBarRenderer(app);
        }

        public float Scale => App.Height / 320.0f;
        public float Cell => GameConfig.PixelsPerCell * Scale;

        /// <summary>每次进关卡重置纯渲染状态；不动逻辑世界。</summary>
        public void Reset()
        {
            DisposeVisuals();
            TileRender = null;
            TileRenderFailed = false;
            ArrowImage = null;
            ArrowImageTried = false;
            FaceDir = 1;
            PrevAttack = false;
            ElapsedSeconds = 0f;
            CamX = 0f;
            CamY = 0f;
        }

        /// <summary>释放每个玩家 visual 持有的武器贴图句柄，避免重开对局累积 Image 句柄。</summary>
        public void DisposeVisuals()
        {
            foreach (KeyValuePair<int, PlayerVisual> kv in Visuals)
            {
                kv.Value.Weapon?.Destroy();
            }
            Visuals.Clear();
        }

        /// <summary>调试 HUD 的定点小数格式，固定用 '.' 小数点（模板 printf 的 %.1f）。</summary>
        public static string Fmt1(float v)
        {
            return v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>模板 jtext_printf_scaled 的 1px 白色描边（暗/亮背景都可读）。</summary>
        public void DrawTextShadowed(string text, float x, float y)
        {
            Font font = App.Content.FontSmall;
            if (font == null || string.IsNullOrEmpty(text)) return;
            Sloth.R2d.Text.Printx(App.R2d, font, text, 255u, 255u, 255u, 170u, x + 1f, y + 1f);
            Sloth.R2d.Text.Printx(App.R2d, font, text, 60u, 60u, 70u, 235u, x, y);
        }

        public int TextWidth(Font font, string text)
        {
            if (font == null || string.IsNullOrEmpty(text)) return 0;
            return Sloth.R2d.R2dRenderer.TextMeasureW(App.R2d, font, text);
        }
    }
}
