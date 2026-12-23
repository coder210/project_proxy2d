using System;
using ProjectProxy2D.Audio;
using ProjectProxy2D.Config;
using ProjectProxy2D.Input;
using ProjectProxy2D.Render;
using Slider = Sloth.R2d.Slider;

namespace ProjectProxy2D.Scenes
{
    /// <summary>「声音设置」子场景：音乐 / 音效音量滑块，改动即写 settings.cfg 并同步音频。</summary>
    internal sealed class AudioSettingsScene : SettingsSubScene
    {
        // 设计稿像素：滑块右侧给百分比预留的宽度（含间隙），保证 100% 时 thumb 也不压文字。
        private const float PercentReserve = 76.0f;

        private Slider _bgmSlider;
        private Slider _sfxSlider;

        public AudioSettingsScene(GameApp app) : base(app, "AudioSettings") { }

        protected override string Title => "声音设置";

        /// <summary>滑块矩形：占 col1 减去右侧百分比预留区，百分比画在条外。</summary>
        private void SliderRect(int row, out float x, out float y, out float w, out float h)
        {
            UiLayout.Cell(App, row, 1, out x, out y, out float cellW, out h);
            w = cellW - PercentReserve * Scale;
        }

        protected override void OnLoad()
        {
            SliderRect(0, out float bx, out float by, out float bw, out float bh);
            _bgmSlider = Slider.Create(App.R2d,
                bx / App.Width, by / App.Height, bw / App.Width, bh / App.Height,
                0.0f, 1.0f, App.Settings.BgmVolume);
            SetSliderColors(_bgmSlider);

            SliderRect(1, out bx, out by, out bw, out bh);
            _sfxSlider = Slider.Create(App.R2d,
                bx / App.Width, by / App.Height, bw / App.Width, bh / App.Height,
                0.0f, 1.0f, App.Settings.SfxVolume);
            SetSliderColors(_sfxSlider);
        }

        protected override void OnRelayout()
        {
            // Slider.SetRect 收逻辑像素，直接重设矩形即可，无需重建、不丢当前音量。
            SliderRect(0, out float bx, out float by, out float bw, out float bh);
            Slider.SetRect(_bgmSlider, bx, by, bw, bh);
            SliderRect(1, out bx, out by, out bw, out bh);
            Slider.SetRect(_sfxSlider, bx, by, bw, bh);
        }

        protected override bool OnUpdate(InputFrame input, bool click)
        {
            bool held = input.MouseLeft;
            bool released = !held && _prevMouseLeft;
            HandleSlider(_bgmSlider, input, click, held, released);
            HandleSlider(_sfxSlider, input, click, held, released);
            _prevMouseLeft = held;
            SyncSettings();
            return false;
        }

        protected override void OnRelease()
        {
            Slider.SetPressed(_bgmSlider, false);
            Slider.SetPressed(_sfxSlider, false);
        }

        private void HandleSlider(Slider slider, InputFrame input, bool click, bool held, bool released)
        {
            Slider.IsHovered(slider, input.WindowX, input.WindowY);
            if (click) Slider.IsPressed(slider, input.WindowX, input.WindowY);
            if (held) Slider.DragMove(slider, input.WindowX, input.WindowY);
            if (released) Slider.SetPressed(slider, false);
        }

        private void SyncSettings()
        {
            SettingsStore s = App.Settings;
            bool changed = false;
            float bgm = Slider.GetValue(_bgmSlider);
            if (Math.Abs(bgm - s.BgmVolume) > 0.0001f)
            {
                s.BgmVolume = bgm;
                App.Audio.SetBgmVolume(bgm);
                changed = true;
            }
            float sfx = Slider.GetValue(_sfxSlider);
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
            Slider.SetValue(_bgmSlider, 0.5f);
            Slider.SetValue(_sfxSlider, 1.0f);
            App.Settings.BgmVolume = 0.5f;
            App.Settings.SfxVolume = 1.0f;
            App.Audio.SetBgmVolume(0.5f);
            App.Audio.SetSfxVolume(1.0f);
            App.Settings.Save();
        }

        protected override void OnRender()
        {
            UiLayout.Cell(App, 0, 0, out float lx, out float ly, out float lw, out float lh);
            DrawLabel("音乐", lx, ly, lh);
            UiLayout.Cell(App, 1, 0, out lx, out ly, out lw, out lh);
            DrawLabel("音效", lx, ly, lh);

            Slider.Draw(_bgmSlider);
            Slider.Draw(_sfxSlider);
            // 百分比画在滑块条外的右侧预留区，右对齐到 col1 右边缘；垂直中心与同行标签、滑块对齐。
            UiLayout.Cell(App, 0, 1, out float cx, out float cy, out float w, out float h);
            UiText.DrawPercent(App, App.Content.FontBig, App.Settings.BgmVolume,
                               cx + w, cy + h * 0.5f);
            UiLayout.Cell(App, 1, 1, out cx, out cy, out w, out h);
            UiText.DrawPercent(App, App.Content.FontBig, App.Settings.SfxVolume,
                               cx + w, cy + h * 0.5f);
        }

        private void DrawLabel(string label, float x, float y, float h)
        {
            float th = UiText.TextHeight(App, App.Content.FontBig, label);
            UiText.Draw(App, App.Content.FontBig, label, x, y + (h - th) * 0.5f, 50, 50, 60);
        }

        // C 侧按 (rgba >> 24) / >> 16 / >> 8 / & 0xFF 取 R/G/B/A，即 0xRRGGBBAA。
        private static uint SliderColor(int r, int g, int b) =>
            ((uint)r << 24) | ((uint)g << 16) | ((uint)b << 8) | 0xFFu;

        private static void SetSliderColors(Slider slider)
        {
            Slider.SetColorU32(slider, 0, SliderColor(UiPalette.LineR, UiPalette.LineG, UiPalette.LineB));
            Slider.SetColorU32(slider, 1, SliderColor(UiPalette.InkR, UiPalette.InkG, UiPalette.InkB));
            Slider.SetColorU32(slider, 2, SliderColor(UiPalette.CardR, UiPalette.CardG, UiPalette.CardB));
            Slider.SetColorU32(slider, 3, SliderColor(UiPalette.AccentR, UiPalette.AccentG, UiPalette.AccentB));
        }

        protected override void OnDestroy() => DestroyControls();

        private void DestroyControls()
        {
            Free(_bgmSlider, Slider.Destroy);
            Free(_sfxSlider, Slider.Destroy);
            _bgmSlider = null;
            _sfxSlider = null;
        }

        private static void Free<T>(T obj, Action<T> destroy)
        {
            if (obj == null) return;
            GC.SuppressFinalize(obj);
            destroy(obj);
        }

        private bool _prevMouseLeft;
    }
}
