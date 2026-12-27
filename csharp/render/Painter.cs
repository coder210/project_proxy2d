using System;
using System.Text;
using ProjectProxy2D.Scenes;
using Button = Sloth.R2d.Button;
using Font = Sloth.R2d.Font;
using Image = Sloth.R2d.Image;
using R2d = Sloth.R2d.R2dRenderer;

namespace ProjectProxy2D.Render
{
    /// <summary>
    /// C# 侧的绘制门面，全部走生成链路（Sloth.<域>.<类>.<方法>）。
    ///
    /// 生成链路里 R2dSetColorf 是「设当前色」，ShapeDrawRectangle / ShapeDrawLine
    /// 都用这个当前色，所以每个绘制函数先设色再画。
    /// *_f 系列（ShapeDrawLineF 等）参数是归一化比例，会乘窗口宽高；这里所有
    /// 坐标都是像素，故一律用非 _f 版本。
    /// 文字宽度统一走 joy_r2d_text_measurex，不再按字符数估算。
    /// </summary>
    internal static class Painter
    {
        public static void Fill(GameApp app, float x, float y, float w, float h,
                                int r, int g, int b, int a = 255)
        {
            Sloth.R2d.R2dRenderer.SetColorf(app.R2d, r / 255f, g / 255f, b / 255f, a / 255f);
            Sloth.R2d.Shape.DrawRectangle(app.R2d, "fill", x, y, w, h);
        }

        /// <summary>全站统一的米色纸底：所有场景背景与清屏共用，避免米黄/纯白/纸色混用。</summary>
        public static void FillPageBackground(GameApp app)
        {
            Fill(app, 0f, 0f, app.Width, app.Height,
                 UiPalette.PageBeigeR, UiPalette.PageBeigeG, UiPalette.PageBeigeB);
        }

        public static void Stroke(GameApp app, float x, float y, float w, float h,
                                  int r, int g, int b, int a = 255)
        {
            Sloth.R2d.R2dRenderer.SetColorf(app.R2d, r / 255f, g / 255f, b / 255f, a / 255f);
            Sloth.R2d.Shape.DrawRectangle(app.R2d, "line", x, y, w, h);
        }

        public static void Line(GameApp app, float x1, float y1, float x2, float y2,
                                int r, int g, int b, int a = 255)
        {
            Sloth.R2d.R2dRenderer.SetColorf(app.R2d, r / 255f, g / 255f, b / 255f, a / 255f);
            Sloth.R2d.Shape.DrawLine(app.R2d, x1, y1, x2, y2);
        }

        /// <summary>所有菜单按钮共用的纸白配色，避免引擎默认蓝色系。</summary>
        public static void ApplyPaperButton(Button btn)
        {
            if (btn == null) return;
            // 模板 UIStyle::applyPaperButton：常态纯白，悬停/按下为浅灰蓝。
            Sloth.R2d.Button.SetNormalColor(btn, 255, 255, 255, 255);
            Sloth.R2d.Button.SetHoverColor(btn, UiPalette.ButtonHoverR, UiPalette.ButtonHoverG, UiPalette.ButtonHoverB, 255);
            Sloth.R2d.Button.SetPressedColor(btn, UiPalette.ButtonPressedR, UiPalette.ButtonPressedG, UiPalette.ButtonPressedB, 255);
        }

        /// <summary>按钮常态底图：平薄描边圆角矩形，与设置主页入口行一致（无底部阴影）。</summary>
        public const string ButtonTexturePath = "sprites/ui/uipack/extra/button_rectangle_line.png";
        /// <summary>按钮悬停底图：浅灰紫填充 + 底部厚度，与设置主页入口行悬停态一致。</summary>
        public const string ButtonHoverTexturePath = "sprites/ui/uipack/grey/button_rectangle_depth_flat.png";
        /// <summary>按钮按下底图：悬停同色系再多一圈描边，按下反馈比仅靠着色更明确。</summary>
        public const string ButtonPressedTexturePath = "sprites/ui/uipack/grey/button_rectangle_depth_border.png";
        /// <summary>输入框/下拉框本体：专用细线输入框底图，与按钮的底部厚度区分。</summary>
        public const string FieldTexturePath = "sprites/ui/uipack/extra/input_rectangle.png";
        /// <summary>下拉列表弹层：与输入框本体同底图（暖纸白 + 灰线九宫格），保证下拉项与控件配色一致。</summary>
        public const string DropdownTexturePath = FieldTexturePath;
        /// <summary>列表项选中态底图：与悬停同属灰紫系，但多一圈内外描边，选中更明确。</summary>
        public const string CardSelectedTexturePath = "sprites/ui/uipack/grey/button_rectangle_depth_border.png";
        private const float ButtonTextureSlice = 6f;

        /// <summary>列表项卡片三态底图：常态平薄、悬停浅灰紫带厚度、选中再多一圈描边。</summary>
        public static string CardTexturePath(bool selected, bool hovered) =>
            selected ? CardSelectedTexturePath
                     : (hovered ? ButtonHoverTexturePath : ButtonTexturePath);

        /// <summary>
        /// 九宫格底图 + 纯色回退：贴图存在时按给定底图绘制，缺失时退回纯色填充 + 描边。
        /// 供手绘列表卡片 / 面板 / 内嵌底框统一复用，贴图来自 Content 共享缓存不释放。
        /// </summary>
        public static void DrawPanel(GameApp app, string path, float x, float y, float w, float h,
                                     int fillR, int fillG, int fillB, int lineR, int lineG, int lineB)
        {
            Image img = app.Content.Icon(path);
            float slice = ButtonTextureSlice * app.Height / UiLayout.DesignHeight;
            if (img != null)
            {
                DrawImageSliced(app, img, x, y, w, h, slice, slice, slice, slice);
            }
            else
            {
                Fill(app, x, y, w, h, fillR, fillG, fillB);
                Stroke(app, x, y, w, h, lineR, lineG, lineB);
            }
        }

        /// <summary>
        /// 给已配好三态颜色的按钮绑定九宫格底图 + 状态着色（不传图时引擎仍画纯色矩形）。
        /// 常态平薄、悬停换带底部厚度底图，与设置主页入口行保持同一效果。
        /// </summary>
        public static void ApplyButtonTexture(GameApp app, Button btn)
        {
            if (app == null || btn == null) return;
            Image img = app.Content.Icon(ButtonTexturePath);
            if (img == null) return;
            float slice = ButtonTextureSlice * app.Height / UiLayout.DesignHeight;
            Sloth.R2d.Button.SetImage(btn, img);
            Sloth.R2d.Button.SetImageSlice(btn, slice, slice, slice, slice);
            Sloth.R2d.Button.SetImageTint(btn, true);
            Image hover = app.Content.Icon(ButtonHoverTexturePath);
            if (hover != null) {
                Sloth.R2d.Button.SetHoverImage(btn, hover);
                // 悬停图本身已是浅灰紫填充，不再乘三态色，避免二次压暗。
                Sloth.R2d.Button.SetHoverColor(btn, 255, 255, 255, 255);
            }
            Image pressed = app.Content.Icon(ButtonPressedTexturePath);
            if (pressed != null) {
                Sloth.R2d.Button.SetPressedImage(btn, pressed);
                // 按下图自带描边厚度，仍乘 pressed_color 形成比悬停更深一档的按下反馈。
            }
            // 贴图来自 Content 共享缓存，按钮销毁时不能释放它。
            Sloth.R2d.Button.SetOwnsImages(btn, false);
        }

        /// <summary>纸白按钮 + 九宫格纹理底图；贴图缺失时自动退回纯色纸白按钮。</summary>
        public static void ApplyTexturedButton(GameApp app, Button btn)
        {
            ApplyPaperButton(btn);
            ApplyButtonTexture(app, btn);
        }

        /// <summary>九宫格绘制贴图（四角不缩放、四边与中心拉伸），边框尺寸按逻辑像素传入。</summary>
        public static void DrawImageSliced(GameApp app, Image image, float x, float y, float w, float h,
                                           float left, float top, float right, float bottom)
        {
            if (image == null) return;
            Sloth.R2d.Image.DrawSliced(image, 0f, 0f, 0f, 0f, x, y, w, h, left, top, right, bottom);
        }

        public static void Text(GameApp app, string text, float x, float y,
                                int r = 232, int g = 236, int b = 245)
        {
            if (app.Content.FontSmall == null) return;
            Sloth.R2d.Text.Printx(app.R2d, app.Content.FontSmall, text,
                                 (uint)r, (uint)g, (uint)b, 255u, x, y);
        }

        public static void TextCenter(GameApp app, string text, float cx, float cy, bool big = false,
                                      int r = 232, int g = 236, int b = 245, int a = 255)
        {
            Font font = big ? app.Content.FontBig : app.Content.FontSmall;
            if (font == null) return;

            int size = big ? 24 : 14;
            float w = string.IsNullOrEmpty(text) ? 0f
                                                  : Sloth.R2d.R2dRenderer.TextMeasureW(app.R2d, font, text);
            Sloth.R2d.Text.Printx(app.R2d, font, text,
                                 (uint)r, (uint)g, (uint)b, (uint)a,
                                 cx - w * 0.5f, cy - size * 0.5f);
        }

        public static int TextWidth(GameApp app, string text)
        {
            Font font = app.Content.FontSmall;
            if (font == null || string.IsNullOrEmpty(text)) return 0;
            return Sloth.R2d.R2dRenderer.TextMeasureW(app.R2d, font, text);
        }

        /// <summary>按左上角 + 尺寸绘制贴图（按键提示图标等），ImageDrawRect 走全标量参数。</summary>
        public static void DrawImage(GameApp app, Image image, float x, float y, float w, float h)
        {
            if (image == null) return;
            Sloth.R2d.Image.DrawRect(app.R2d, image, x, y, w, h);
        }

        /// <summary>
        /// 以 (cx, cy) 为中心画精灵。ImageDrawRect 是全标量版图片绘制
        /// （srcrect 固定 NULL 表示整张图），绕开了 joy_rect_t* 无法进
        /// joy_value 的 L3 限制。图片缺失时退回同尺寸色块。
        /// </summary>
        public static void Sprite(GameApp app, Image image, float cx, float cy, float size,
                                  int fallbackR, int fallbackG, int fallbackB)
        {
            if (image != null)
            {
                Sloth.R2d.Image.DrawRect(app.R2d, image,
                                    cx - size * 0.5f, cy - size * 0.5f, size, size);
                return;
            }
            Fill(app, cx - size * 0.5f, cy - size * 0.5f, size, size,
                 fallbackR, fallbackG, fallbackB);
        }

        private static uint Rgba(int r, int g, int b, int a = 255) =>
            ((uint)r << 24) | ((uint)g << 16) | ((uint)b << 8) | (uint)a;

        /// <summary>
        /// 纸白九宫格输入框/下拉框的统一美化：与按钮共用 button_rectangle_line.png 圆角灰线底图，
        /// 文字改墨色、选中改深墨底白字、聚焦改浅灰蓝底、下拉列表走暖纸白 + 灰线配色。
        /// 下拉项：选中项浅灰底深色字、悬停项更浅一档，与整站纸白/浅灰/墨色配色一致。
        /// 贴图来自 Content 共享缓存，控件销毁不会释放它。
        /// </summary>
        public static void ApplyStyledField(GameApp app, Sloth.R2d.Inputbox input)
        {
            if (input == null) return;
            Image img = app.Content.Icon(FieldTexturePath);
            float slice = ButtonTextureSlice * app.Height / UiLayout.DesignHeight;
            if (img != null) {
                Sloth.R2d.Inputbox.SetImage(input, img);
                Sloth.R2d.Inputbox.SetImageSlice(input, slice, slice, slice, slice);
                Sloth.R2d.Inputbox.SetImageTint(input, true);
            }
            Sloth.R2d.Inputbox.SetColorU32(input, 0, Rgba(UiPalette.CardR, UiPalette.CardG, UiPalette.CardB));
            Sloth.R2d.Inputbox.SetColorU32(input, 1, Rgba(UiPalette.LineR, UiPalette.LineG, UiPalette.LineB));
            Sloth.R2d.Inputbox.SetColorU32(input, 2, Rgba(UiPalette.DeepInkR, UiPalette.DeepInkG, UiPalette.DeepInkB));
            Sloth.R2d.Inputbox.SetColorU32(input, 3, Rgba(UiPalette.DeepInkR, UiPalette.DeepInkG, UiPalette.DeepInkB));
            Sloth.R2d.Inputbox.SetColorU32(input, 4, Rgba(UiPalette.SlateR, UiPalette.SlateG, UiPalette.SlateB));
            Sloth.R2d.Inputbox.SetColorU32(input, 5, Rgba(UiPalette.ButtonHoverR, UiPalette.ButtonHoverG, UiPalette.ButtonHoverB));
        }

        public static void ApplyStyledField(GameApp app, Sloth.R2d.ComboboxInput combo)
        {
            if (combo == null) return;
            Image img = app.Content.Icon(FieldTexturePath);
            float slice = ButtonTextureSlice * app.Height / UiLayout.DesignHeight;
            if (img != null) {
                Sloth.R2d.ComboboxInput.SetImage(combo, img);
                Sloth.R2d.ComboboxInput.SetImageSlice(combo, slice, slice, slice, slice);
                Sloth.R2d.ComboboxInput.SetImageTint(combo, true);
            }
            Image drop = app.Content.Icon(DropdownTexturePath);
            if (drop != null) {
                Sloth.R2d.ComboboxInput.SetDropdownImage(combo, drop);
                Sloth.R2d.ComboboxInput.SetDropdownImageSlice(combo, slice, slice, slice, slice);
                Sloth.R2d.ComboboxInput.SetDropdownImageTint(combo, true);
            }
            Sloth.R2d.ComboboxInput.SetColorU32(combo, 0, Rgba(UiPalette.CardR, UiPalette.CardG, UiPalette.CardB));
            Sloth.R2d.ComboboxInput.SetColorU32(combo, 1, Rgba(UiPalette.LineR, UiPalette.LineG, UiPalette.LineB));
            Sloth.R2d.ComboboxInput.SetColorU32(combo, 2, Rgba(UiPalette.DeepInkR, UiPalette.DeepInkG, UiPalette.DeepInkB));
            Sloth.R2d.ComboboxInput.SetColorU32(combo, 3, Rgba(UiPalette.DeepInkR, UiPalette.DeepInkG, UiPalette.DeepInkB));
            Sloth.R2d.ComboboxInput.SetColorU32(combo, 4, Rgba(UiPalette.SlateR, UiPalette.SlateG, UiPalette.SlateB));
            Sloth.R2d.ComboboxInput.SetColorU32(combo, 5, Rgba(UiPalette.ButtonHoverR, UiPalette.ButtonHoverG, UiPalette.ButtonHoverB));
            Sloth.R2d.ComboboxInput.SetColorU32(combo, 6, Rgba(UiPalette.CardR, UiPalette.CardG, UiPalette.CardB));
            Sloth.R2d.ComboboxInput.SetColorU32(combo, 7, Rgba(UiPalette.LineR, UiPalette.LineG, UiPalette.LineB));
            Sloth.R2d.ComboboxInput.SetColorU32(combo, 8, Rgba(UiPalette.CardDimR, UiPalette.CardDimG, UiPalette.CardDimB));
            Sloth.R2d.ComboboxInput.SetColorU32(combo, 9, Rgba(UiPalette.LineR, UiPalette.LineG, UiPalette.LineB));
            Sloth.R2d.ComboboxInput.SetColorU32(combo, 10, Rgba(UiPalette.PageBeigeR, UiPalette.PageBeigeG, UiPalette.PageBeigeB));
        }
    }

    /// <summary>
    /// 与 PlayScene 地图/HUD 共用的调色板：暖白纸底、墨绿墙体、低饱和灰线、暗红点缀。
    /// 菜单类场景统一取这里的值，避免各自漂移成纯白/亮绿/默认蓝。
    /// </summary>
    internal static class UiPalette
    {
        public const int PaperR = 248, PaperG = 246, PaperB = 240;
        public const int CardR = 252, CardG = 250, CardB = 244;
        public const int InkR = 38, InkG = 48, InkB = 42;
        public const int SlateR = 40, SlateG = 40, SlateB = 48;
        public const int LineR = 208, LineG = 206, LineB = 198;
        public const int AccentR = 150, AccentG = 60, AccentB = 60;
        public const int TextR = 60, TextG = 60, TextB = 70;
        public const int MutedTextR = 110, MutedTextG = 110, MutedTextB = 118;
        public const int ButtonHoverR = 232, ButtonHoverG = 234, ButtonHoverB = 240;
        public const int ButtonPressedR = 214, ButtonPressedG = 217, ButtonPressedB = 227;
        public const int OnDarkR = 245, OnDarkG = 243, OnDarkB = 237;
        public const int HudTextR = 240, HudTextG = 240, HudTextB = 244;
        public const int PlayerR = 60, PlayerG = 100, PlayerB = 150;

        // 以下色值逐项取自 joy_topdown_template（选关/选角/联机大厅/结算共用）。
        public const int PageBeigeR = 238, PageBeigeG = 234, PageBeigeB = 226;
        public const int PanelFillR = 250, PanelFillG = 248, PanelFillB = 242;
        public const int PanelLineR = 150, PanelLineG = 146, PanelLineB = 138;
        public const int CardDimR = 214, CardDimG = 212, CardDimB = 206;
        public const int RowLineR = 176, RowLineG = 172, RowLineB = 164;
        public const int RowHoverR = 120, RowHoverG = 120, RowHoverB = 128;
        public const int SelFrameR = 38, SelFrameG = 38, SelFrameB = 46;
        public const int SubInkR = 90, SubInkG = 90, SubInkB = 98;
        public const int HintInkR = 150, HintInkG = 146, HintInkB = 138;
        public const int TipInkR = 165, TipInkG = 161, TipInkB = 152;
        public const int MetaInkR = 120, MetaInkG = 120, MetaInkB = 128;
        public const int DeepInkR = 28, DeepInkG = 28, DeepInkB = 32;
        public const int DeepInk2R = 40, DeepInk2G = 40, DeepInk2B = 45;
        public const int CinnabarR = 200, CinnabarG = 60, CinnabarB = 50;
        public const int VictoryTitleR = 20, VictoryTitleG = 120, VictoryTitleB = 60;
    }
}
