using ProjectProxy2D.Scenes;
using ProjectProxy2D.Audio;
using ProjectProxy2D.Config;
using ProjectProxy2D.Input;
using ProjectProxy2D.Render;
using Window = Sloth.Core.Window;
using R2d = Sloth.R2d.R2dRenderer;
using SceneManager = Sloth.Scene.SceneManager;

namespace ProjectProxy2D.Scenes
{
    /// <summary>
    /// 最小宿主：只持有窗口/渲染句柄、资源、输入与 SceneManager。
    /// 场景生命周期与切换完全由模板式 SceneManager 管理。
    /// </summary>
    internal sealed class GameApp
    {
        public Window Window { get; }
        public R2d R2d { get; }
        /// <summary>
        /// 逻辑分辨率：高度固定 320，宽度按窗口宽高比自适应（模板 presentation_set_adaptive）。
        /// 逻辑宽高比始终等于窗口宽高比，所以 LETTERBOX 不会留黑边，宽屏只是多看两侧地图。
        /// </summary>
        public int Width { get; private set; }
        public int Height { get; private set; }
        /// <summary>设计稿宽度：所有场景坐标都按 480 写死。</summary>
        public const float DesignWidth = 480f;
        /// <summary>逻辑宽度下限/上限：对应模板 480~2400（设计高 640）的 0.75~3.75 倍比例。</summary>
        private const int MinLogicalWidth = 240;
        private const int MaxLogicalWidth = 1200;
        /// <summary>宽屏（手机全屏）下 480 设计稿居中后的左偏移；桌面窗口正好 3:2 时为 0。</summary>
        public float UiOffsetX => (Width - DesignWidth) * 0.5f;
        public int SmokeFrames { get; }

        public Content Content { get; } = new Content();
        public InputFrame Input { get; } = new InputFrame();
        public SettingsStore Settings { get; } = new SettingsStore();
        /// <summary>统一输入绑定：键盘/手柄都先解析成动作，再交给场景消费。</summary>
        public BindingInput Bindings { get; } = new BindingInput(new BindingStore());
        /// <summary>音频：游戏内音效/BGM、UI 音效与设置页试听统一入口。</summary>
        public AudioManager Audio { get; } = new AudioManager();
        public ProjectProxy2D.Scenes.SceneManager Scenes { get; } = new ProjectProxy2D.Scenes.SceneManager();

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

        public GameApp(int width, int height, int smokeFrames)
        {
            Width = width;
            Height = height;
            SmokeFrames = smokeFrames;

            Settings.Load();
            ApplyLaunchOverrides();
            // 模板 SDL_AppInit：设置读完后预热 UI 音效（提前开设备、解码，避免首声延迟）
            Audio.Initialize(Settings);
            Window = Sloth.Core.Window.Create("project_proxy2d", width, height);
            R2d = Sloth.R2d.R2dRenderer.Create(Window);
            // 模板 main.cpp:143：全局开启 BLEND，否则半透明阴影/HUD 会被画成不透明黑块
            Sloth.R2d.R2dRenderer.SetBlendMode(R2d, 1);   // JR2D_BLEND_BLEND
            // 全屏不再持久化，启动时始终按窗口化模式创建
            ApplyAdaptivePresentation();
        }

        /// <summary>
        /// 模板 main.cpp：宿主把 --mode/--server-ip/--server-port 写进环境变量，
        /// 这里在设置加载后覆盖到运行上下文（命令行优先于持久化设置）。
        /// </summary>
        private void ApplyLaunchOverrides()
        {
            string mode = GameEnv.Get("PROXY2D_MODE");
            if (!string.IsNullOrEmpty(mode))
            {
                switch (mode.ToLowerInvariant())
                {
                    case "single": SetMode(GameModeKind.Single); break;
                    case "host": SetMode(GameModeKind.Host); break;
                    case "client": SetMode(GameModeKind.Client); break;
                    case "server": SetMode(GameModeKind.Server); break;
                }
            }

            string ip = GameEnv.Get("PROXY2D_SERVER_IP");
            if (!string.IsNullOrEmpty(ip)) Settings.ServerIp = ip;

            string port = GameEnv.Get("PROXY2D_SERVER_PORT");
            if (int.TryParse(port, out int parsedPort) && parsedPort > 0)
                Settings.ServerPort = parsedPort;
        }

        /// <summary>
        /// 模板 logical_presentation.h 的 presentation_set_adaptive：
        /// 读实际渲染输出尺寸，按“设计高度 × 窗口宽高比”计算逻辑宽度再设 LETTERBOX。
        /// 因为逻辑宽高比 == 窗口宽高比，LETTERBOX 没有可补的边，天然无黑边；
        /// 窗口拉伸时逻辑宽度跟着变（宽屏多看地图，而不是把画面拉变形）。
        /// </summary>
        private void ApplyAdaptivePresentation()
        {
            int outW = Sloth.R2d.R2dRenderer.GetSizeW(R2d);
            int outH = Sloth.R2d.R2dRenderer.GetSizeH(R2d);
            if (outW <= 0 || outH <= 0) return;   // 窗口最小化/尚未就绪

            // 取偶数宽度，避免 0.5 像素造成的采样抖动
            int logicalW = (int)((float)Height * outW / outH + 0.5f) & ~1;
            if (logicalW < MinLogicalWidth) logicalW = MinLogicalWidth;
            else if (logicalW > MaxLogicalWidth) logicalW = MaxLogicalWidth;
            if (logicalW == Width) return;

            Width = logicalW;
            Sloth.R2d.R2dRenderer.SetLogicalPresentationMode(R2d, Width, Height, 2);   // 2 = LETTERBOX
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

        public void Initialize()
        {
            Content.Load(R2d);
            // 首个场景 Load 前先按真实渲染尺寸确定逻辑宽度，避免控件在 Load 里
            // 用初始 480 宽度算坐标、首帧再被 ApplyAdaptivePresentation 改掉。
            ApplyAdaptivePresentation();
            // 模板 main.cpp：专用服不进菜单；冒烟夹具也可直达 PlayScene。
            // 直接把当前 Mode 带进去，配合 --mode host/client 做双进程联调。
            if (Mode == GameModeKind.Server ||
                GameEnv.Get("PROXY2D_START_PLAY") == "1")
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
                if (type == Components.MenuComponent.MenuEvent)
                {
                    switch (code)
                    {
                        case Components.MenuComponent.MenuStart:
                            Scenes.RequestTransition(new CharacterSelectScene(this, GameModeKind.Single));
                            break;
                        case Components.MenuComponent.MenuOnline:
                            Scenes.RequestTransition(new OnlineScene(this));
                            break;
                        case Components.MenuComponent.MenuSettings:
                            Scenes.RequestTransition(new SettingsScene(this));
                            break;
                        case Components.MenuComponent.MenuExit:
                            Sloth.Host.quit();
                            break;
                    }
                }
                else if (type == SettingsNavigation.Event)
                {
                    switch (code)
                    {
                        case SettingsNavigation.BackToMain:
                            Scenes.Change(new MainScene(this));
                            break;
                        case SettingsNavigation.OpenNetwork:
                            Scenes.RequestPush(new NetworkSettingsScene(this));
                            break;
                        case SettingsNavigation.OpenAudio:
                            Scenes.RequestPush(new AudioSettingsScene(this));
                            break;
                        case SettingsNavigation.OpenDisplay:
                            Scenes.RequestPush(new DisplaySettingsScene(this));
                            break;
                        case SettingsNavigation.OpenBindings:
                            Scenes.RequestPush(new BindingsScene(this));
                            break;
                        case SettingsNavigation.BackToSettings:
                            Scenes.RequestPop();
                            break;
                    }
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
                    Sloth.Host.log("[game over] result event code=" + code +
                                 " kind=" + result.Kind + " level=" + result.LevelId);
                    Scenes.RequestTransition(new GameOverScene(this, result));
                }
            }
        }

        public void Update(float dt)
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

            int oldWidth = Width;
            ApplyAdaptivePresentation();
            // 窗口缩放会改变自适应逻辑宽度；此时只重排保留控件，不重建场景。
            if (Width != oldWidth) Scenes.Relayout();
            Input.BeginFrame(R2d);
            // 手柄每帧只 Poll 一次；绑定解析器用上一帧快照算按下沿。
            Bindings.Advance(GamepadInput.Read(0));
            Scenes.HandleEvent(Input);
            ProcessUserEvents();
            Scenes.Update(dt);
            Scenes.ProcessPending();

            // 清屏色与全站米色纸底一致，避免场景切换瞬间露出纯白。
            Sloth.R2d.R2dRenderer.SetColorf(R2d,
                UiPalette.PageBeigeR / 255f, UiPalette.PageBeigeG / 255f, UiPalette.PageBeigeB / 255f, 1f);
            Sloth.R2d.R2dRenderer.Begin(R2d);
            Scenes.Render();
            Sloth.R2d.R2dRenderer.End(R2d);
        }

        /// <summary>
        /// 脚本侧生命周期收尾：拆场景、关音频。进程级的 Gamepad/Socket 清理
        /// 仍由宿主入口负责，避免 SettingsSmokeCheck 这类临时 GameApp 重复释放。
        /// </summary>
        public void Shutdown()
        {
            Scenes.Reset();
            Audio.Shutdown();
        }
    }
}
