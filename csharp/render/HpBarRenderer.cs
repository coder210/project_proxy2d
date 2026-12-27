using System;
using System.Collections.Generic;
using ProjectProxy2D.Config;
using ProjectProxy2D.Game;
using ProjectProxy2D.Scenes;
using Font = Sloth.R2d.Font;
using Image = Sloth.R2d.Image;

namespace ProjectProxy2D.Render
{
    /// <summary>
    /// 模板 passes/hpbar.h 的移植：玩家/敌人共用的胶囊血条。
    /// 必须用纹理而不是 shape_draw_circle：圆/多边形走 SDL_RenderGeometry，
    /// 在逻辑呈现(LETTERBOX)下坐标不缩放，实际画不出来；image_draw_ex 走
    /// SDL_RenderTextureRotated，和角色/武器/敌人同一条可靠路径。
    ///
    /// 模板每帧用 image_update 重绘填充纹理；C# 绑定没有可写入像素的 raw 缓冲，
    /// 因此把胶囊预生成为 PNG 资产（assets/sprites/ui/hpbar_*.png），
    /// 填充长度靠水平缩放实现。纯渲染，不读写逻辑状态。
    /// </summary>
    internal sealed class HpBarRenderer
    {
        // 与模板 draw_player_pass / draw_enemy_pass 相同的米制尺寸。
        private const float PlayerLenM = 0.72f;
        private const float PlayerThickM = 0.24f;
        private const float EnemyLenM = 0.56f;
        private const float EnemyThickM = 0.16f;

        // 纹理胶囊按"1 格 = 16 像素"的基准生成，绘制时整体映射到血条实际尺寸。
        private const int PlayerTexW = 12;
        private const int PlayerTexH = 4;
        private const int EnemyTexW = 9;
        private const int EnemyTexH = 3;

        private readonly GameApp _app;
        private readonly Image _track;
        private readonly Image _trackEnemy;
        private readonly Dictionary<string, Image> _fills = new Dictionary<string, Image>();

        public HpBarRenderer(GameApp app)
        {
            _app = app;
            _track = TryLoad("sprites/ui/hpbar_track.png");
            _trackEnemy = TryLoad("sprites/ui/hpbar_track_enemy.png");
        }

        private Image TryLoad(string path)
        {
            try { return Sloth.R2d.Image.Create(_app.R2d, path); }
            catch (InvalidOperationException)
            {
                Sloth.Host.log("[hpbar] missing texture: " + path);
                return null;
            }
        }

        /// <summary>
        /// 玩家血条：与敌人一致，水平悬浮在精灵正上方，避免贴住武器/身体；
        /// 填充色取角色主色（characters.json 的 color），不随血量变色。
        /// </summary>
        public void DrawPlayer(ViewPlayer player, float sx, float sy, float cell, float spriteHeightPx)
        {
            if (player == null || player.Dead) return;
            float ratio = player.MaxHp > 0 ? (float)player.Hp / player.MaxHp : 0f;

            float len = cell * PlayerLenM;
            float thick = cell * PlayerThickM;
            float pad = cell * 0.02f;
            float cy = sy - spriteHeightPx * 0.5f - cell * 0.06f - (thick * 0.5f + pad);

            uint c = CharacterCatalog.Get(player.CharId).Color;
            byte r = (byte)((c >> 16) & 0xFF);
            byte g = (byte)((c >> 8) & 0xFF);
            byte b = (byte)(c & 0xFF);

            DrawBar(_track, GetFill(r, g, b, false), PlayerTexW, PlayerTexH,
                    sx, cy, 1f, 0f, 0f, ratio, len, thick);

            // 血条正上方显示玩家昵称，便于联机时分辨各自/他人角色。
            DrawNameplate(player.Nickname, sx, cy - thick * 0.5f - pad, _app.Height / 320f);
        }

        /// <summary>名牌：血条上方居中显示昵称，10px 小字 + 深色描边，保证在亮/暗地图都可读且不喧宾夺主。</summary>
        private void DrawNameplate(string nickname, float cx, float barTopY, float s)
        {
            if (string.IsNullOrWhiteSpace(nickname)) return;
            Font font = _app.Content.FontNameplate ?? _app.Content.FontSmall;
            if (font == null) return;

            string text = nickname.Length > 10 ? nickname.Substring(0, 10) : nickname;
            float th = (font == _app.Content.FontNameplate ? 10f : 14f) * s;
            float y = barTopY - th - 1f * s;
            float tw = Sloth.R2d.R2dRenderer.TextMeasureW(_app.R2d, font, text);
            float x = cx - tw * 0.5f;

            Sloth.R2d.Text.Printx(_app.R2d, font, text, 45u, 45u, 55u, 200u, x + 1f, y + 1f);
            Sloth.R2d.Text.Printx(_app.R2d, font, text, 255u, 255u, 255u, 255u, x, y);
        }

        /// <summary>敌人血条：水平悬浮在精灵正上方，固定朱砂红。</summary>
        public void DrawEnemy(ViewEnemy enemy, float sx, float sy, float cell, float spriteHeightPx)
        {
            if (enemy == null) return;
            float ratio = enemy.MaxHp > 0 ? (float)enemy.Hp / enemy.MaxHp : 0f;

            float len = cell * EnemyLenM;
            float thick = cell * EnemyThickM;
            float pad = cell * 0.02f;
            float cy = sy - spriteHeightPx * 0.5f - cell * 0.06f - (thick * 0.5f + pad);

            DrawBar(_trackEnemy, GetFill(200, 60, 50, true), EnemyTexW, EnemyTexH,
                    sx, cy, 1f, 0f, 0f, ratio, len, thick);
        }

        /// <summary>按角色主色取填充纹理；资产命名用 RGB 十六进制，缺纹理时只画轨道。</summary>
        private Image GetFill(byte r, byte g, byte b, bool enemy)
        {
            string name = enemy
                ? "sprites/ui/hpbar_fill_enemy.png"
                : "sprites/ui/hpbar_fill_" + r.ToString("x2") + g.ToString("x2") + b.ToString("x2") + ".png";
            if (_fills.TryGetValue(name, out Image cached)) return cached;
            Image img = TryLoad(name);
            _fills[name] = img;
            return img;
        }

        /// <summary>
        /// 轨道与填充同为 len×thick，填充从 -长轴端按 ratio 延伸（等价模板"自左侧填充"）。
        /// 填充用整张胶囊纹理水平缩放，因此两端保持圆头；纹理尺寸很小，缩放不会有明显失真。
        /// 轨道不再按原纹素尺寸放大，避免深色轨道在填充满血时外露成一圈黑边。
        /// </summary>
        private void DrawBar(Image track, Image fill,
                             int texW, int texH, float cx, float cy,
                             float dx, float dy, float rot, float ratio,
                             float len, float thick)
        {
            if (track == null) return;
            if (ratio < 0f) ratio = 0f;
            else if (ratio > 1f) ratio = 1f;

            Sloth.R2d.Image.DrawEx(track, 0f, 0f, texW + 2, texH + 2, cx, cy, rot,
                                 len / (texW + 2), thick / (texH + 2),
                                 (texW + 2) * 0.5f, (texH + 2) * 0.5f);
            if (ratio <= 0f || fill == null) return;

            float fillLen = len * ratio;
            float startX = cx - dx * len * 0.5f;
            float startY = cy - dy * len * 0.5f;
            float px = startX + dx * fillLen * 0.5f;
            float py = startY + dy * fillLen * 0.5f;
            Sloth.R2d.Image.DrawEx(fill, 0f, 0f, texW, texH, px, py, rot,
                                 fillLen / texW, thick / texH, texW * 0.5f, texH * 0.5f);
        }
    }
}
