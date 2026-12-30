using System;
using System.IO;
using ProjectProxy2D.Config;
using ProjectProxy2D.Input;
using ProjectProxy2D.Layers;
using ProjectProxy2D.Render;
using ProjectProxy2D.Scenes;
using ComboboxInput = Sloth.R2d.ComboboxInput;
using Inputbox = Sloth.R2d.Inputbox;

namespace ProjectProxy2D.Smoke
{
    /// <summary>
    /// 设置页输入回归（只在 PROXY2D_SETTINGS_SMOKE=1 下运行）：
    ///   1) 用真实鼠标点击进入 IP 编辑态，并验证 IP/端口之间会互相转移焦点；
    ///   2) 用模拟按键验证 IP 可输入多个点、非法 IPv4 前缀被拒、不完整 IP 不写设置；
    ///   3) 验证端口拒绝 &gt;65535、边界值 65535 可保存；
    ///   4) 验证 joy 本机 IP 枚举至少有结果（无网卡时走 127.0.0.1 回退）。
    /// 检查前后会还原 settings.cfg，避免污染日常运行环境。
    /// </summary>
    internal static class SettingsSmokeCheck
    {
        internal static bool Passed { get; private set; }
        internal static string Detail { get; private set; } = "not-run";

        private const float Dt = 1.0f / 60.0f;
        // 设计稿 480×320：UiLayout.Cell(0,1) → x=184..440,y=40..64；Cell(1,1) → y=80..104。
        private const float IpX = 200f;
        private const float IpY = 52f;
        private const float IpArrowX = 430f;   // 右侧下拉箭头区域
        private const float PortX = 200f;
        private const float PortY = 92f;

        internal static void Run()
        {
            string stage = "init";
            GameApp app = null;
            IGamepadSource originalGamepadSource = GamepadInput.Source;
            string settingsPath = AssetPaths.Resolve(SettingsStore.FileName);
            bool hadFile = false;
            byte[] fileBefore = null;
            string bindingsPath = AssetPaths.Resolve(BindingStore.FileName);
            bool hadBindingsFile = false;
            byte[] bindingsBefore = null;
            bool hasSettingsSnapshot = false;
            string ipBefore = null;
            int portBefore = 0;
            float bgmBefore = 0f;
            float sfxBefore = 0f;
            bool fullscreenBefore = false;
            bool collisionBefore = false;

            try
            {
                stage = "settings-snapshot";
                hadFile = File.Exists(settingsPath);
                if (hadFile) fileBefore = File.ReadAllBytes(settingsPath);
                hadBindingsFile = File.Exists(bindingsPath);
                if (hadBindingsFile) bindingsBefore = File.ReadAllBytes(bindingsPath);

                app = new GameApp(480, 320, 0);
                ipBefore = app.Settings.ServerIp;
                portBefore = app.Settings.ServerPort;
                bgmBefore = app.Settings.BgmVolume;
                sfxBefore = app.Settings.SfxVolume;
                fullscreenBefore = app.Settings.Fullscreen;
                collisionBefore = app.Settings.ShowCollision;
                hasSettingsSnapshot = true;

                // 固定初值，让所有断言与机器上已有的 settings.cfg 无关。
                app.Settings.ServerIp = "1.2.3.4";
                app.Settings.ServerPort = 30000;
                app.Settings.BgmVolume = 0.5f;
                app.Settings.SfxVolume = 1.0f;
                app.Settings.Fullscreen = false;
                app.Settings.ShowCollision = false;

                stage = "scene";
                app.Content.Load(app.R2d);

                // 先验证两级导航：设置主页 → 点「网络设置」→ 子场景 → 返回恢复同一主页实例。
                var hub = new SettingsScene(app);
                app.Scenes.Push(hub);
                Sloth.Core.InputState.Reset();
                SettingsScene.EntryCell(app, 0, out float ex, out float ey, out float ew, out float eh);
                Click(app, ex + ew * 0.5f, ey + eh * 0.5f);
                Check(app.Scenes.Current is NetworkSettingsScene,
                      "settings hub did not push NetworkSettingsScene");
                UiLayout.BottomButton(app, true, out float bx, out float by, out float bw, out float bh);
                Click(app, bx + bw * 0.5f, by + bh * 0.5f);
                Check(ReferenceEquals(app.Scenes.Current, hub),
                      "back from sub-scene did not restore the settings hub instance");

                // 直接进入网络子场景做输入回归；离开时主页实例仍保留在栈中。
                app.Scenes.Push(new NetworkSettingsScene(app));
                NetworkSettingsScene scene = (NetworkSettingsScene)app.Scenes.Current;
                ComboboxInput ipCombo = scene.IpCombo;
                Inputbox portInput = scene.PortInput;

                ComboboxInput.SetText(ipCombo, "1.2.3.4");
                Inputbox.SetText(portInput, "30000");
                ComboboxInput.Blur(ipCombo);
                Inputbox.Blur(portInput);
                Sloth.Core.InputState.Reset();

                stage = "ip-focus";
                // 主流组合框：点文字区直接进入编辑且不弹候选；点右侧箭头才展开候选。
                Click(app, IpX, IpY);
                Check(ComboboxInput.IsFocused(ipCombo), "IP control did not take focus");
                Check(!Inputbox.IsFocused(portInput), "port control must stay defocused");
                Check(!ComboboxInput.IsOpen(ipCombo), "IP dropdown must not open on text click");
                Click(app, IpArrowX, IpY);
                Check(ComboboxInput.IsOpen(ipCombo), "IP dropdown must open on arrow click");
                Click(app, IpX, IpY);
                Check(ComboboxInput.IsFocused(ipCombo), "IP control did not regain edit focus");
                Check(!ComboboxInput.IsOpen(ipCombo), "IP dropdown must close after picking text area");

                stage = "ip-multi-dot";
                ComboboxInput.SetText(ipCombo, string.Empty);
                TypeText(app, "1.2.3.4");
                Check(Text(ipCombo) == "1.2.3.4", "multiple dots rejected: " + Text(ipCombo));
                TypeKey(app, Scancodes.Backspace);
                Check(Text(ipCombo) == "1.2.3.", "IP backspace failed: " + Text(ipCombo));
                TypeKey(app, Scancodes.DigitKey(4));
                Check(Text(ipCombo) == "1.2.3.4", "IP re-entry failed: " + Text(ipCombo));
                Check(app.Settings.ServerIp == "1.2.3.4", "complete IP was not kept");

                stage = "ip-prefix";
                ComboboxInput.SetText(ipCombo, string.Empty);
                TypeText(app, "256.");
                // 256 越界时第三位已被拒，末点落在 "25." 上仍是合法前缀。
                Check(Text(ipCombo) == "25.", "invalid IPv4 prefix accepted: " + Text(ipCombo));
                Check(app.Settings.ServerIp == "1.2.3.4", "incomplete IP was saved: " + app.Settings.ServerIp);

                stage = "port-focus";
                Click(app, PortX, PortY);
                Check(!ComboboxInput.IsFocused(ipCombo), "IP control was not blurred on port click");
                Check(Inputbox.IsFocused(portInput), "port control did not take focus");

                stage = "port-range";
                Inputbox.SetText(portInput, "6553");
                app.Settings.ServerPort = 6553;
                TypeKey(app, Scancodes.DigitKey(6));
                Check(Text(portInput) == "6553", "port >65535 accepted: " + Text(portInput));
                TypeKey(app, Scancodes.DigitKey(5));
                Check(Text(portInput) == "65535", "port boundary 65535 rejected: " + Text(portInput));
                Check(app.Settings.ServerPort == 65535, "port boundary was not saved");
                TypeKey(app, Scancodes.DigitKey(1));
                Check(Text(portInput) == "65535", "sixth port digit accepted: " + Text(portInput));

                stage = "ip-refocus";
                Click(app, IpX, IpY);
                Check(ComboboxInput.IsFocused(ipCombo), "IP control did not regain focus");
                Check(!Inputbox.IsFocused(portInput), "port control was not blurred on IP click");

                stage = "local-ips";
                string[] ips = new string[8];
                int count = IpPortInput.LocalIps(ips, ips.Length);
                Check(count > 0 && !string.IsNullOrEmpty(ips[0]), "local IP enumeration returned nothing");
                bool fallback = count == 1 && ips[0] == "127.0.0.1";

                stage = "icons";
                // 默认表里每个绑定（含手柄摇杆方向轴）都必须有已存在的黑色图标且可加载。
                foreach (InputDevice dev in new[] { InputDevice.Keyboard, InputDevice.Gamepad })
                {
                    foreach (InputAction action in Enum.GetValues(typeof(InputAction)))
                    {
                        if (action == InputAction.Count) continue;
                        foreach (InputBinding b in app.Bindings.Store.Get(action, dev))
                        {
                            string icon = UiIcons.PathFor(b);
                            Check(!string.IsNullOrEmpty(icon),
                                  "missing icon mapping for " + b.DisplayName);
                            Check(AssetPaths.Exists(icon),
                                  "missing icon file for " + b.DisplayName + ": " + icon);
                            Check(app.Content.Icon(icon) != null, "failed to load icon: " + icon);
                        }
                    }
                }

                stage = "button-texture";
                // 九宫格按钮底图与设置主页列表项资源必须存在且可加载（缺失时静默退回纯色）。
                foreach (string path in new[] {
                    Painter.ButtonTexturePath,
                    Painter.ButtonHoverTexturePath,
                    Painter.FieldTexturePath,
                    Painter.DropdownTexturePath,
                    Painter.CardSelectedTexturePath,
                    "sprites/ui/uipack/grey/arrow_basic_e_dark.png",
                    UiVolumeSlider.GrooveTexturePath,
                    UiVolumeSlider.ThumbTexturePath,
                    UiVolumeSlider.ThumbHoverTexturePath })
                {
                    Check(AssetPaths.Exists(path), "missing UI texture: " + path);
                    Check(app.Content.Icon(path) != null, "failed to load UI texture: " + path);
                }

                stage = "audio-slider";
                // 音量滑条按 5% 一档吸附（20 档），点击 63% 处应落到 65%，而非线性 63%。
                app.Scenes.Push(new AudioSettingsScene(app));
                Sloth.Core.InputState.Reset();
                AudioSettingsScene.SliderRect(app, 0, out float slx, out float sly,
                                              out float slw, out float slh);
                // 轨道与右侧 "100%" 之间必须留白、不重叠。
                UiLayout.Cell(app, 0, 1, out float pctCellX, out float _,
                              out float pctCellW, out float _);
                float pct100W = Sloth.R2d.R2dRenderer.TextMeasureW(
                    app.R2d, app.Content.FontBig, "100%");
                Check(slx + slw <= pctCellX + pctCellW - pct100W,
                      "audio slider overlaps percent text");
                // 首行 thumb 顶边与标题底边（约 y=40）之间留出呼吸间距。
                Check(sly - UiVolumeSlider.ThumbD * 0.5f >= 48.0f,
                      "audio slider too close to title");
                float centerMin = slx + UiVolumeSlider.ThumbD * 0.5f;
                float centerMax = slx + slw - UiVolumeSlider.ThumbD * 0.5f;
                Click(app, centerMin + 0.63f * (centerMax - centerMin), sly + slh * 0.5f);
                Check(Math.Abs(app.Settings.BgmVolume - 0.65f) < 0.0001f,
                      "bgm slider did not snap to 5% step: " + app.Settings.BgmVolume);
                Frame(app);
                Check(Math.Abs(app.Settings.BgmVolume - 0.65f) < 0.0001f,
                      "bgm slider drifted after release");

                stage = "pause-slider";
                // 游戏内暂停设置页复用 UiVolumeSlider：同样 5% 吸附、逻辑坐标命中。
                var pause = new PauseLayer(app, new GameplayInputState(), false, null);
                pause.Open();
                Sloth.Core.InputState.Reset();
                PauseLayer.SettingsButton(app, out float psetX, out float psetY,
                                          out float psetW, out float psetH);
                PauseClick(app, pause, psetX + psetW * 0.5f, psetY + psetH * 0.5f);
                PauseLayer.SliderRect(app, 1, out float pfx, out float pfy,
                                      out float pfw, out float pfh);
                float pCenterMin = pfx + UiVolumeSlider.ThumbD * 0.5f;
                float pCenterMax = pfx + pfw - UiVolumeSlider.ThumbD * 0.5f;
                PauseClick(app, pause, pCenterMin + 0.63f * (pCenterMax - pCenterMin),
                           pfy + pfh * 0.5f);
                Check(Math.Abs(app.Settings.SfxVolume - 0.65f) < 0.0001f,
                      "pause sfx slider did not snap to 5% step: " + app.Settings.SfxVolume);
                pause.Destroy();

                stage = "character-combat";
                // 法师：普攻=周身 3m 范围伤害，技能=治疗自己与队友（冷却 75 tick）。
                CharacterDef mage = null;
                foreach (CharacterDef cd in CharacterCatalog.All)
                    if (cd.Key == "mage") { mage = cd; break; }
                Check(mage != null, "missing mage in characters.json");
                if (mage != null)
                {
                    Check(mage.Primary.Mode == CombatMode.Aoe, "mage primary should be Aoe");
                    Check(System.Math.Abs(mage.Primary.AoeRadius - 3.0f) < 0.001f,
                          "mage primary aoe_radius should be 3.0");
                    Check(mage.Primary.Damage > 0, "mage primary should deal damage");
                    Check(mage.Secondary.Mode == CombatMode.Heal, "mage secondary should be Heal");
                    Check(mage.Secondary.HealAmount > 0, "mage secondary should heal");
                    Check(mage.Secondary.Cooldown == 75, "mage secondary heal cooldown should be 75");
                }

                stage = "bindings-capture";
                var gamepadSource = new FakeGamepadSource();
                GamepadInput.Source = gamepadSource;
                app.Scenes.Push(new BindingsScene(app));
                Sloth.Core.InputState.Reset();

                // 键盘区：改 MoveUp 为 K，旧 W 消失，手柄区不受影响。
                BindingsScene.ActionCell(app, 0, out float actionX, out float actionY,
                                         out float actionW, out float actionH);
                Click(app, actionX + actionW * 0.5f, actionY + actionH * 0.5f);
                TypeKey(app, Scancodes.K);
                Check(app.Bindings.Store.Primary(InputAction.MoveUp, InputDevice.Keyboard)
                          .Equals(InputBinding.Key(Scancodes.K)),
                      "keyboard capture did not update MoveUp binding");
                Check(!app.Bindings.Store.Get(InputAction.MoveUp, InputDevice.Keyboard)
                          .Contains(InputBinding.Key(Scancodes.W)),
                      "old W binding was not replaced");
                Check(app.Bindings.Store.Get(InputAction.MoveUp, InputDevice.Gamepad)
                          .Contains(InputBinding.Button(GamepadButtons.DpadUp)),
                      "keyboard capture must not touch gamepad bindings");

                // 切到手柄标签，改 Attack 为手柄 A，键盘空格不受影响。
                BindingsScene.TabCell(app, true, out float tabX, out float tabY,
                                      out float tabW, out float tabH);
                Click(app, tabX + tabW * 0.5f, tabY + tabH * 0.5f);
                gamepadSource.South = false;
                Frame(app);
                BindingsScene.ActionCell(app, (int)InputAction.Attack, out float atkX, out float atkY,
                                         out float atkW, out float atkH);
                Click(app, atkX + atkW * 0.5f, atkY + atkH * 0.5f);
                gamepadSource.South = true;
                Frame(app);
                Check(app.Bindings.Store.Primary(InputAction.Attack, InputDevice.Gamepad)
                          .Equals(InputBinding.Button(GamepadButtons.South)),
                      "gamepad capture did not update Attack binding");
                Check(app.Bindings.Store.Primary(InputAction.Attack, InputDevice.Keyboard)
                          .Equals(InputBinding.Key(Scancodes.Space)),
                      "gamepad capture must not touch keyboard bindings");
                GamepadInput.Source = originalGamepadSource;

                Passed = true;
                Detail = "nav=ok ip-dots=ok ip-prefix=ok ip-save=ok port-range=ok focus=ok" +
                         " local-ips=" + count + (fallback ? " fallback=127.0.0.1" : string.Empty) +
                         " icons=ok button-tex=ok audio-slider=ok pause-slider=ok bindings-kb+gp=ok";
                Sloth.Host.log("[settings-smoke] PASS " + Detail);
                Sloth.Host.set_exit_code(0);
            }
            catch (Exception ex)
            {
                Fail(stage, ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                if (app != null)
                {
                    app.Shutdown();
                    if (hasSettingsSnapshot)
                    {
                        app.Settings.ServerIp = ipBefore;
                        app.Settings.ServerPort = portBefore;
                        app.Settings.BgmVolume = bgmBefore;
                        app.Settings.SfxVolume = sfxBefore;
                        app.Settings.Fullscreen = fullscreenBefore;
                        app.Settings.ShowCollision = collisionBefore;
                    }
                }
                GamepadInput.Source = originalGamepadSource;
                Sloth.Core.InputState.Reset();
                RestoreSettingsFile(settingsPath, hadFile, fileBefore);
                RestoreSettingsFile(bindingsPath, hadBindingsFile, bindingsBefore);
            }
        }

        private static void Fail(string stage, string detail)
        {
            Passed = false;
            Detail = stage + ": " + detail;
            Sloth.Host.log("[settings-smoke] FAIL " + Detail);
            Sloth.Host.set_exit_code(1);
        }

        private static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        private static void Frame(GameApp app)
        {
            app.Update(Dt);
            // 正常由 clr_host_iterate 每帧调用；此处同步驱动时必须手动清边沿。
            Sloth.Core.InputState.EndFrame();
        }

        private static void TypeKey(GameApp app, int scancode)
        {
            Sloth.Core.InputState.FeedKey(scancode, true);
            Frame(app);
            Sloth.Core.InputState.FeedKey(scancode, false);
            Frame(app);
        }

        private static void TypeText(GameApp app, string text)
        {
            foreach (char ch in text)
            {
                int scancode;
                if (ch == '.') scancode = Scancodes.Period;
                else if (ch >= '0' && ch <= '9') scancode = Scancodes.DigitKey(ch - '0');
                else throw new InvalidOperationException("unsupported smoke key: " + ch);
                TypeKey(app, scancode);
            }
        }

        private static void Click(GameApp app, float x, float y)
        {
            Sloth.Core.InputState.FeedMouseMove(x, y);
            Sloth.Core.InputState.FeedMouseButton(1, true);
            Frame(app);
            Sloth.Core.InputState.FeedMouseButton(1, false);
            Frame(app);
        }

        /// <summary>暂停层不由 SceneManager 驱动，喂完输入后需手动转发 HandleUiEvent。</summary>
        private static void PauseClick(GameApp app, PauseLayer pause, float x, float y)
        {
            Sloth.Core.InputState.FeedMouseMove(x, y);
            Sloth.Core.InputState.FeedMouseButton(1, true);
            Frame(app);
            pause.HandleUiEvent(app.Input);
            Sloth.Core.InputState.FeedMouseButton(1, false);
            Frame(app);
            pause.HandleUiEvent(app.Input);
        }

        private static string Text(ComboboxInput ci)
        {
            return ComboboxInput.GetText(ci) ?? string.Empty;
        }

        private static string Text(Inputbox ti)
        {
            return Inputbox.GetText(ti) ?? string.Empty;
        }

        private static void RestoreSettingsFile(string path, bool hadFile, byte[] before)
        {
            try
            {
                if (hadFile) File.WriteAllBytes(path, before);
                else if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception ex)
            {
                Sloth.Host.log("[settings-smoke] restore settings.cfg failed: " + ex.Message);
            }
        }

        /// <summary>冒烟用假手柄：用 South 字段模拟 A 键按下沿，不依赖真实硬件。</summary>
        private sealed class FakeGamepadSource : IGamepadSource
        {
            public bool South;

            public GamepadSnapshot Read(int index)
            {
                return new GamepadSnapshot
                {
                    Connected = true,
                    Buttons = new bool[15] { South, false, false, false, false, false, false, false,
                                             false, false, false, false, false, false, false },
                    Axes = new float[6]
                };
            }
        }
    }
}
