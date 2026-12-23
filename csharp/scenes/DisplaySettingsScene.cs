using System;
using ProjectProxy2D.Audio;
using ProjectProxy2D.Config;
using ProjectProxy2D.Input;
using ProjectProxy2D.Render;
using Checkbox = Sloth.R2d.Checkbox;
using R2d = Sloth.R2d.R2dRenderer;

namespace ProjectProxy2D.Scenes
{
    /// <summary>「画面设置」子场景：全屏 / 显示碰撞框。全屏只作用当前进程，碰撞框写 settings.cfg。</summary>
    internal sealed class DisplaySettingsScene : SettingsSubScene
    {
        private Checkbox _fullscreenCb;
        private Checkbox _collisionCb;

        public DisplaySettingsScene(GameApp app) : base(app, "DisplaySettings") { }

        protected override string Title => "画面设置";

        protected override void OnLoad()
        {
            UiLayout.Cell(App, 0, 1, out float fx, out float fy, out _, out _);
            _fullscreenCb = CreateCheckbox(fx, fy, "全屏", App.Settings.Fullscreen);

            UiLayout.Cell(App, 1, 1, out fx, out fy, out _, out _);
            _collisionCb = CreateCheckbox(fx, fy, "显示碰撞框", App.Settings.ShowCollision);
        }

        private Checkbox CreateCheckbox(float x, float y, string label, bool state)
        {
            Checkbox cb = Checkbox.Create(x / App.Width, y / App.Height,
                (20.0f * Scale) / App.Width, label);
            Checkbox.SetR2d(cb, App.R2d);
            Checkbox.SetColors(cb,
                UiPalette.LineR, UiPalette.LineG, UiPalette.LineB, 255,
                UiPalette.InkR, UiPalette.InkG, UiPalette.InkB, 255,
                UiPalette.CardR, UiPalette.CardG, UiPalette.CardB, 255);
            R2d.CheckboxSetStateInt(cb, state ? 1 : 0);
            return cb;
        }

        protected override void OnRelayout()
        {
            // Checkbox 没有 SetSize：按新宽度重建并恢复当前勾选态。
            bool fs = R2d.CheckboxGetStateInt(_fullscreenCb) == 1;
            bool col = R2d.CheckboxGetStateInt(_collisionCb) == 1;
            DestroyControls();
            OnLoad();
            R2d.CheckboxSetStateInt(_fullscreenCb, fs ? 1 : 0);
            R2d.CheckboxSetStateInt(_collisionCb, col ? 1 : 0);
        }

        protected override bool OnUpdate(InputFrame input, bool click)
        {
            if (click)
            {
                Checkbox.IsPressed(_fullscreenCb, input.WindowX, input.WindowY);
                Checkbox.IsPressed(_collisionCb, input.WindowX, input.WindowY);
            }
            SyncSettings();
            return false;
        }

        private void SyncSettings()
        {
            SettingsStore s = App.Settings;
            bool fs = R2d.CheckboxGetStateInt(_fullscreenCb) == 1;
            if (fs != s.Fullscreen)
            {
                s.Fullscreen = fs;
                Sloth.Core.Window.SetFullscreen(App.Window, fs);
                App.Audio.PlayUi(UiSoundKind.Switch);
                // 全屏只影响当前进程，不触发 settings.cfg 写盘
            }
            bool showCol = R2d.CheckboxGetStateInt(_collisionCb) == 1;
            if (showCol != s.ShowCollision)
            {
                s.ShowCollision = showCol;
                App.Audio.PlayUi(UiSoundKind.Switch);
                s.Save();
            }
        }

        protected override void OnResetDefaults()
        {
            R2d.CheckboxSetStateInt(_fullscreenCb, 0);
            R2d.CheckboxSetStateInt(_collisionCb, 0);
            App.Settings.Fullscreen = false;
            App.Settings.ShowCollision = false;
            Sloth.Core.Window.SetFullscreen(App.Window, false);
            App.Settings.Save();
        }

        protected override void OnRender()
        {
            R2d.CheckboxDrawFont(_fullscreenCb, App.R2d, App.Content.FontBig);
            R2d.CheckboxDrawFont(_collisionCb, App.R2d, App.Content.FontBig);
        }

        protected override void OnDestroy() => DestroyControls();

        private void DestroyControls()
        {
            Free(_fullscreenCb, Checkbox.Destroy);
            Free(_collisionCb, Checkbox.Destroy);
            _fullscreenCb = null;
            _collisionCb = null;
        }

        private static void Free<T>(T obj, Action<T> destroy)
        {
            if (obj == null) return;
            GC.SuppressFinalize(obj);
            destroy(obj);
        }
    }
}
