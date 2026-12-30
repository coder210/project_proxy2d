using System;
using ProjectProxy2D.Audio;
using ProjectProxy2D.Config;
using ProjectProxy2D.Input;
using ProjectProxy2D.Render;

namespace ProjectProxy2D.Scenes
{
    /// <summary>
    /// 「声音设置」子场景：音乐 / 音效音量滑条，改动即写 settings.cfg 并同步音频。
    /// 滑条复用 UiVolumeSlider（与暂停设置页一致）：uipack 九宫格 depth 轨道 + 圆形 thumb +
    /// 线稿墨色填充，5% 一档吸附 + 跨档轻反馈音，形成开源音量条常见的刻度阻尼手感。
    /// </summary>
    internal sealed class AudioSettingsScene : SettingsSubScene
    {
        /// <summary>设计稿像素：轨道左右边界。收拢右侧死白并借用标签右侧空白，
        /// 让轨道尽量长；右端 380 与右对齐的 "100%"（宽约 48、贴 440）留 12px 间隙，
        /// 左端 120 与「音乐/音效」标签（宽约 48、起 40）留 32px 间距。</summary>
        private const float TrackLeft = 120.0f;
        private const float TrackRight = 380.0f;
        /// <summary>设计稿像素：两行整体下移，与标题（底边约 y=40）拉开呼吸空间。</summary>
        private const float RowOffsetY = 24.0f;

        private UiVolumeSlider _bgm;
        private UiVolumeSlider _sfx;
        private bool _prevMouseLeft;

        public AudioSettingsScene(GameApp app) : base(app, "AudioSettings") { }

        protected override string Title => "声音设置";

        /// <summary>
        /// 轨道矩形：按设计稿左右边界铺开，垂直居中于行单元格；
        /// 与百分比文字同用 col1 的垂直口径，冒烟测试也用本方法定位点击点。
        /// </summary>
        internal static void SliderRect(GameApp app, int row,
                                        out float x, out float y, out float w, out float h)
        {
            UiLayout.Cell(app, row, 1, out float _, out float cy, out float _, out float ch);
            float s = app.Height / UiLayout.DesignHeight;
            h = UiVolumeSlider.TrackH * s;
            x = app.UiOffsetX + TrackLeft * s;
            y = cy + RowOffsetY * s + (ch - h) * 0.5f;
            w = (TrackRight - TrackLeft) * s;
        }

        /// <summary>本页单元格：在公共两列栅格基础上整体下移 RowOffsetY，标签/滑块/百分比统一口径。</summary>
        private static void RowCell(GameApp app, int row, int col,
                                    out float x, out float y, out float w, out float h)
        {
            UiLayout.Cell(app, row, col, out x, out y, out w, out h);
            y += RowOffsetY * (app.Height / UiLayout.DesignHeight);
        }

        protected override void OnLoad()
        {
            _bgm = new UiVolumeSlider(App, App.Settings.BgmVolume);
            _sfx = new UiVolumeSlider(App, App.Settings.SfxVolume);
        }

        protected override bool OnUpdate(InputFrame input, bool click)
        {
            bool held = input.MouseLeft;
            bool released = !held && _prevMouseLeft;
            float mx = input.MouseX;
            float my = input.MouseY;
            float s = Scale;

            SliderRect(App, 0, out float bx, out float by, out float bw, out float bh);
            SliderRect(App, 1, out float sx, out float sy, out float sw, out float sh);

            _bgm.UpdateHover(bx, by, bw, bh, mx, my, s);
            _sfx.UpdateHover(sx, sy, sw, sh, mx, my, s);

            if (click)
            {
                if (_bgm.IsHovered) { _bgm.OnPress(bx, bw, mx, s); _sfx.SetPressed(false); }
                else if (_sfx.IsHovered) { _sfx.OnPress(sx, sw, mx, s); _bgm.SetPressed(false); }
            }
            else if (held)
            {
                if (_bgm.IsDragging) _bgm.OnDrag(bx, bw, mx, s);
                if (_sfx.IsDragging) _sfx.OnDrag(sx, sw, mx, s);
            }
            if (released)
            {
                _bgm.SetPressed(false);
                _sfx.SetPressed(false);
            }

            _prevMouseLeft = held;
            SyncSettings();
            return false;
        }

        protected override void OnRelease()
        {
            _bgm?.SetPressed(false);
            _sfx?.SetPressed(false);
        }

        private void SyncSettings()
        {
            SettingsStore s = App.Settings;
            bool changed = false;
            float bgm = _bgm.Value;
            if (Math.Abs(bgm - s.BgmVolume) > 0.0001f)
            {
                s.BgmVolume = bgm;
                App.Audio.SetBgmVolume(bgm);
                changed = true;
            }
            float sfx = _sfx.Value;
            if (Math.Abs(sfx - s.SfxVolume) > 0.0001f)
            {
                s.SfxVolume = sfx;
                App.Audio.SetSfxVolume(sfx);
                changed = true;
            }
            if (changed) s.Save();
        }

        protected override void OnResetDefaults()
        {
            _bgm.SetValue(0.5f);
            _sfx.SetValue(1.0f);
            App.Settings.BgmVolume = 0.5f;
            App.Settings.SfxVolume = 1.0f;
            App.Audio.SetBgmVolume(0.5f);
            App.Audio.SetSfxVolume(1.0f);
            App.Settings.Save();
        }

        protected override void OnRender()
        {
            RowCell(App, 0, 0, out float lx, out float ly, out float lw, out float lh);
            DrawLabel("音乐", lx, ly, lh);
            RowCell(App, 1, 0, out lx, out ly, out lw, out lh);
            DrawLabel("音效", lx, ly, lh);

            SliderRect(App, 0, out float bx, out float by, out float bw, out float bh);
            _bgm.Draw(bx, by, bw, bh);
            SliderRect(App, 1, out float sx, out float sy, out float sw, out float sh);
            _sfx.Draw(sx, sy, sw, sh);
            // 百分比画在滑块条外的右侧预留区，右对齐到 col1 右边缘；垂直中心与同行标签、滑块对齐。
            RowCell(App, 0, 1, out float cx, out float cy, out float w, out float h);
            UiText.DrawPercent(App, App.Content.FontBig, _bgm.Value,
                               cx + w, cy + h * 0.5f);
            RowCell(App, 1, 1, out cx, out cy, out w, out h);
            UiText.DrawPercent(App, App.Content.FontBig, _sfx.Value,
                               cx + w, cy + h * 0.5f);
        }

        private void DrawLabel(string label, float x, float y, float h)
        {
            float th = UiText.TextHeight(App, App.Content.FontBig, label);
            UiText.Draw(App, App.Content.FontBig, label, x, y + (h - th) * 0.5f, 50, 50, 60);
        }
    }
}
