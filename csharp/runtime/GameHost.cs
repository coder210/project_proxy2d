using System;
using Joy.Api;
using JoyGame.Scenes;

namespace JoyGame.Runtime
{
    /// <summary>
    /// 最小宿主：只持有窗口/渲染句柄、资源、输入与 SceneManager。
    /// 场景生命周期与切换完全由模板式 SceneManager 管理。
    /// </summary>
    internal sealed class GameHost
    {
        public Jwindow Window { get; }
        public Jr2d R2d { get; }
        /// <summary>逻辑分辨率宽高（模板 presentation_set_adaptive：高度固定 320，宽度随窗口比例）。</summary>
        public int Width { get; private set; }
        public int Height { get; private set; }
        public int SmokeFrames { get; }

        public AssetLibrary Assets { get; } = new AssetLibrary();
        public InputSnapshot Input { get; } = new InputSnapshot();
        public SettingsStore Settings { get; } = new SettingsStore();
        public JoyGame.Scenes.SceneManager Scenes { get; } = new JoyGame.Scenes.SceneManager();

        /// <summary>模板 Context::selected_char_id / selected_nickname。</summary>
        public int SelectedCharId { get; set; }
        public int SelectedLevel { get; set; } = 1;
        public string SelectedNickname { get; set; } = "玩家";
        /// <summary>模板 Context::mode（Loading 在 0.5s 时设置）。</summary>
        public GameModeKind Mode { get; private set; } = GameModeKind.Single;
        /// <summary>PlayScene 产出的本局结算数据，由 GameResultEvent 消费后清空。</summary>
        public GameResult LastResult { get; set; }

        public int Frame { get; private set; }
        public float Fps { get; private set; }

        private float _fpsTime;
        private int _fpsFrames;

        public GameHost(int width, int height, int smokeFrames)
        {
            Width = width;
            Height = height;
            SmokeFrames = smokeFrames;

            Settings.Load();
            Window = Bindings.CreateWindow("project_proxy2d", width, height);
            R2d = Bindings.R2dCreate(Window);
            // 模板 main.cpp:143：全局开启 BLEND，否则半透明阴影/HUD 会被画成不透明黑块
            Bindings.R2dSetBlendMode(R2d, 1);   // JR2D_BLEND_BLEND
            // 全屏不再持久化，启动时始终按窗口化模式创建
            ApplyAdaptivePresentation();
        }

        /// <summary>
        /// 模板 logical_presentation.h::presentation_set_adaptive：
        /// 高度固定 320，宽度 = 320 * 输出宽/输出高（240~1200 钳制），LETTERBOX。
        /// 逻辑宽高比等于窗口比例 → 没有黑边（拉伸窗口时每帧重算）。
        /// </summary>
        private void ApplyAdaptivePresentation()
        {
            int ow = Bindings.JoyR2dGetSizeW(R2d);
            int oh = Bindings.JoyR2dGetSizeH(R2d);
            if (ow <= 0 || oh <= 0) { ow = 480; oh = 320; }

            const int designH = 320;
            int lw = (int)((float)designH * ow / oh + 0.5f);
            if (lw < 240) lw = 240;
            if (lw > 1200) lw = 1200;

            if (lw != Width || designH != Height)
            {
                Bindings.R2dSetLogicalPresentationMode(R2d, lw, designH, 2);
                Width = lw;
                Height = designH;
            }
        }

        /// <summary>模板 reset_context_for_mode 中的 ctx->mode = mode（本最小宿主暂无网络/ECS 可清）。</summary>
        public void SetMode(GameModeKind mode)
        {
            Mode = mode;
        }

        /// <summary>
        /// 场景只登记结算数据 + 事件；宿主统一路由到 GameOverScene（对应模板 push_user_event）。
        /// </summary>
        public void PostGameResult(GameResult result)
        {
            if (result == null) return;
            LastResult = result;
            Scenes.PostUserEvent(PlayScene.GameResultEvent, (int)result.Kind);
        }

        public void Start()
        {
            Assets.Load(R2d);
            // 冒烟夹具：直接进 PlayScene，配合 PROXY2D_FORCE_GAME_RESULT 验证结算链路。
            if (Environment.GetEnvironmentVariable("PROXY2D_START_PLAY") == "1")
                Scenes.Push(new PlayScene(this));
            else
                Scenes.Push(new SplashScene(this));
        }

        /// <summary>
        /// 模板 main.cpp 的用户事件路由（MENU_EVENT / TRANSITION_EVENT / VICTORY_EVENT）。
        /// VICTORY_EVENT 已泛化为 GameResultEvent，统一路由到 GameOverScene。
        /// </summary>
        private void ProcessUserEvents()
        {
            while (Scenes.TryDequeueEvent(out int type, out int code))
            {
                if (type == Layers.MenuLayer.MenuEvent)
                {
                    switch (code)
                    {
                        case Layers.MenuLayer.MenuStart:
                            Scenes.RequestTransition(new CharacterSelectScene(this, GameModeKind.Single));
                            break;
                        case Layers.MenuLayer.MenuOnline:
                            Scenes.RequestTransition(new OnlineScene(this));
                            break;
                        case Layers.MenuLayer.MenuSettings:
                            Scenes.RequestTransition(new SettingsScene(this));
                            break;
                        case Layers.MenuLayer.MenuExit:
                            Joy.Host.quit();
                            break;
                    }
                }
                else if (type == SettingsScene.SettingsEvent &&
                         code == SettingsScene.SettingsBack)
                {
                    Scenes.Change(new MainScene(this));
                }
                else if (type == OnlineScene.OnlineEvent)
                {
                    // 模板 main.cpp 的 ONLINE_EVENT 路由
                    switch (code)
                    {
                        case OnlineScene.OnlineHost:
                            Scenes.RequestTransition(new CharacterSelectScene(this, GameModeKind.Host));
                            break;
                        case OnlineScene.OnlineClient:
                            Scenes.RequestTransition(new CharacterSelectScene(this, GameModeKind.Client));
                            break;
                        case OnlineScene.OnlineBack:
                            Scenes.RequestTransition(new MainScene(this));
                            break;
                    }
                }
                else if (type == PlayScene.GameResultEvent)
                {
                    GameResult result = LastResult;
                    if (result == null)
                    {
                        result = new GameResult
                        {
                            Kind = GameResultKind.Aborted,
                            LevelId = SelectedLevel,
                            Mode = Mode,
                            Reason = "结算数据缺失",
                        };
                    }
                    LastResult = null;
                    Joy.Host.log("[game over] result event code=" + code +
                                 " kind=" + result.Kind + " level=" + result.LevelId);
                    Scenes.RequestTransition(new GameOverScene(this, result));
                }
            }
        }

        public void Tick(float dt)
        {
            if (dt < 0f) dt = 0f;
            if (dt > 0.05f) dt = 0.05f;

            Frame++;
            _fpsTime += dt;
            _fpsFrames++;
            if (_fpsTime >= 0.5f)
            {
                Fps = _fpsFrames / _fpsTime;
                _fpsTime = 0f;
                _fpsFrames = 0;
            }

            ApplyAdaptivePresentation();
            Input.BeginFrame(R2d);
            Scenes.HandleEvent(Input);
            ProcessUserEvents();
            Scenes.Update(dt);
            Scenes.ProcessPending();

            Bindings.R2dSetColorf(R2d, 0.06f, 0.07f, 0.10f, 1f);
            Bindings.R2dBegin(R2d);
            Scenes.Render();
            Bindings.R2dEnd(R2d);
        }
    }
}
