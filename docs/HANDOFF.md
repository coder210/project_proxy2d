# project_proxy2d 交接任务书

> 更新时间：2026-12-30
> 读者：接手的 AI / 开发者
> 引擎：子模块 `third_party/slothlite`（SlothLite，公开仓 `https://github.com/coder210/slothlite`），全部 API 命名空间为 `Sloth.*`
> 现状：**游戏主体已完成**——菜单/设置/选人/选关/联机大厅/战斗/结算全链路打通，含帧同步网络、双技能战斗、键鼠+手柄统一绑定、玩家头顶昵称。玩法层已重构为「纯数据 / 纯规则 / 系统编排」三层，渲染层按模板拆为 `passes/`，C# 文件访问统一走引擎 SDL IO。四项冒烟全绿。本文件以「现状 + 维护约定」为主，不再有未完成的大阶段。

---

## 0. 一句话现状

主仓是「C++ 瘦宿主 + C# 游戏」：`main.cpp`/`clr_host.cpp` 负责加载 CoreCLR，窗口、渲染、玩法、场景、网络全在 `csharp/`（`SlothGame.dll`）。引擎以 git submodule 形式位于 `third_party/slothlite`，通过「源码注入」编进宿主。当前 HEAD 主仓 `436950b`、子仓 `061e3555`（`0.5.0-34-g061e3555`），**两仓工作区均干净、已提交推送**。默认入口 `splash → main`；`PROXY2D_MODE=server` 或 `PROXY2D_START_PLAY=1` 直达 `GameScene`。

---

## 1. 仓库、构建与验证

### 1.1 目录

| 路径 | 说明 |
| --- | --- |
| `e:\c++\project_proxy2d` | 主仓（C++ 宿主 + C# 游戏） |
| `main.cpp`、`clr_host.cpp` | 瘦宿主：SDL 应用回调 + CoreCLR 加载/命令行参数/环境变量；Android 仍解包 BCL 与可写路径 |
| `csharp/` | 全部 C# 代码（102 个 `.cs`），工程 `csharp/ProjectProxy2D.csproj`（程序集 `SlothGame.dll`，`net8.0`） |
| `csharp/game/` | 玩法三层：`components/`（纯数据）、`rules/`（纯函数）、`systems/`（编排）、`snapshot/`、`session/`，外加 `BattleWorld.cs`（含系统调度清单） |
| `csharp/render/` | `Painter`/`UiPalette`/`Content`/`RenderView`/`UiControls` 等 + `passes/`（12 个 `*Pass` + `BattleRenderContext`） |
| `csharp/scenes/`、`csharp/layers/` | 场景与 UI 层（`MenuLayer`/`PauseLayer` 在 `layers/`，命名空间 `ProjectProxy2D.Layers`） |
| `third_party/slothlite` | SlothLite 引擎子模块（内含 SDL3 / msgpack / spine / CoreCLR runtimes），详见其 `README.md`、`HANDOFF.md` |
| `assets/levels/levelN.tmj` | Tiled 地图，实际有 1、6、7、8（6–8 为测试占位，复用关卡 1 数据） |
| `assets/data/*.json` | 角色 `characters.json`、武器 `weapons.json` 等配置 |
| `build/Debug/project_proxy2d.exe` | 本地构建产物 |

### 1.2 构建

本机代理环境变量会让离线 NuGet/网络检查变慢或失败，`env -u` 清掉大小写代理变量（含 `all_proxy`）：

```bash
cd e:/c++/project_proxy2d

# 一条命令完成 C# 编译+自包含发布 + 原生宿主（会把 DLL/运行时部署到 build/Debug）
env -u http_proxy -u HTTP_PROXY -u https_proxy -u HTTPS_PROXY -u all_proxy -u ALL_PROXY \
  cmake --build build --config Debug --target project_proxy2d
# 预期：Build succeeded. 0 Warning(s) 0 Error(s)
```

> 单独编译 C#：`dotnet build csharp/ProjectProxy2D.csproj -c Debug`。注意 `csharp/bin/` 下有旧工程名的历史构建产物（`Joy.dll` / `JoyGame.dll` 等），当前活动程序集是 `SlothGame.dll`，不要被旧文件误导。

### 1.3 运行与四项冒烟基线（必须保持 PASS）

```bash
cd e:/c++/project_proxy2d

# 1) 绑定 + 180 帧主流程（CTest: project_proxy2d_smoke；CI 跑 --smoke 60）
./build/Debug/project_proxy2d.exe --smoke 180

# 2) 网络底层（真实 WebSocket 回环 + UDP LAN 广播）
./build/Debug/project_proxy2d.exe --net-smoke 1

# 3) 设置/按键绑定/图标/音量滑条/角色配置自检（无专用 CLI，靠环境变量触发）
PROXY2D_SETTINGS_SMOKE=1 ./build/Debug/project_proxy2d.exe --smoke 1

# 4) 击退/分离/寻路/帧末兜底不得把敌人送进墙格（无专用 CLI，靠环境变量触发）
PROXY2D_WALL_SMOKE=1 ./build/Debug/project_proxy2d.exe --smoke 1
```

当前基线输出（数字如 `ticks`、`from=` 端口会浮动，关键断言字段固定）：

```
[cs] [api.cs] PASS ticks=1697 cache=0 live=6->7->6 destroyed=1 real=True opaque=True
     vec2=4,6 dot=11 utf8=1,65 3,233 ray=hit=True d=4 p=4,0 n=-1,0
     gamepad=count=0 connected=False floor=-2,2 map=True bind=True
[cs] [splash scene] start
[cs] [host] init 480x320 smoke=180
[cs] smoke finished: frames=180 exit=0
```

```
[cs] [net-smoke] PASS msgpack=ok proto=loading=True command=True c2s=True
     sum=22f16b98ad50f7500ed405e024ba013d
     loopback=port=32123 connected=True join=True command=True
     lan=port=32140 bytes=26 ip=127.0.0.1 from=<port>
[cs] smoke finished: frames=1 exit=0
```

```
[cs] [settings-smoke] PASS nav=ok ip-dots=ok ip-prefix=ok ip-save=ok port-range=ok
     focus=ok local-ips=8 icons=ok button-tex=ok audio-slider=ok pause-slider=ok bindings-kb+gp=ok
[cs] smoke finished: frames=1 exit=0
```

```
[cs] [wall-smoke] PASS knockback=ok separation=ok follow-path=ok fuzz=ok manifest+collision=ok
[cs] smoke finished: frames=1 exit=0
```

> 冒烟实现位于 `csharp/smoke/`：`BindingSmokeCheck.cs`（`--smoke N` 时 `smokeFrames>0` 触发，不短路，与 `_app.Initialize()` 并行）、`NetSmokeCheck.cs`（`PROXY2D_NET_SMOKE=1`）、`SettingsSmokeCheck.cs`（`PROXY2D_SETTINGS_SMOKE=1`）、`WallSmokeCheck.cs`（`PROXY2D_WALL_SMOKE=1`）。后三项在 `GameEntry.OnInit` 阶段短路 `return`，不构造 `GameApp`、不进入正常场景循环；`SettingsSmokeCheck` 在 `finally` 中恢复 `settings.cfg` / `bindings.cfg`。**退出码注意**：`NetSmoke`/`SettingsSmoke`/`WallSmoke` 失败会调 `Sloth.Host.set_exit_code(1)`；`BindingSmokeCheck` 失败仅打印 `[api.cs] FAIL` 不设退出码，且 CI 只检查 `smoke finished` 与 `command-line mode`，故绑定自检 FAIL 不会被 CI 拦截——改动绑定相关代码后务必本地核对 `[api.cs] PASS`。

### 1.4 宿主可用参数（`clr_host.cpp`）

`--smoke N`、`--net-smoke N`、`--assembly <dll>`（默认 `SlothGame.dll`）、`--mode <single|host|client|server>`、`--server-ip <ip>`、`--server-port <port>`。前三项用 `find_arg` 仅认空格形式；后三项用 `arg_value` 同时支持 `--mode=X` 与 `--mode X`，并写成环境变量 `PROXY2D_MODE` / `PROXY2D_SERVER_IP` / `PROXY2D_SERVER_PORT`，**C# 侧已接通**（`GameApp.ApplyLaunchOverrides()`）。`--net-smoke N>0` 会额外写 `PROXY2D_NET_SMOKE=1` 触发 `NetSmokeCheck`。

C# 直接读取的夹具变量：`PROXY2D_START_PLAY=1`（直达 `GameScene`）、`PROXY2D_FORCE_GAME_RESULT=1|2|3|4`（直达结算页 Victory/Defeat/Timeout/Aborted）、`PROXY2D_SETTINGS_SMOKE=1`、`PROXY2D_WALL_SMOKE=1`（后两者无专用 CLI，需配合 `--smoke 1` 提供帧预算）。

---

## 2. 当前完成度

### 2.1 场景（`csharp/scenes/`，命名空间 `ProjectProxy2D.Scenes`）

基类 `Scene.cs`（`Load/Relayout/HandleEvent/HandleUiEvent/Update/Render/Destroy`）；项目自有 `SceneManager.cs`（`Push/Change/RequestTransition/RequestPush/RequestPop/PostUserEvent/ProcessPending/Reset`）与 `GameApp.cs` 宿主。

| 文件 | 类 / 角色 |
| --- | --- |
| `SplashScene.cs` | 3.0s logo 淡入淡出 → `MainScene` |
| `MainScene.cs` | 星空粒子 + 标题 + `MenuLayer` 四按钮（单人游戏/联机游戏/设置/退出） |
| `CharacterSelectScene.cs` | 定义 `GameModeKind{Single=0,Host=1,Client=2,Server=3}`；角色卡+立绘/武器预览+昵称输入框；确认后 Client→`LoadingScene`，其余→`LevelSelectScene` |
| `LevelSelectScene.cs` | 8 关主从列表 + 小地图 + 难度点；`selected>=6` 拦截弹窗（模板行为） |
| `LoadingScene.cs` | 0.5s 设 `App.SetMode` 并建 `GameScene`，1.5s 切入 |
| `GameScene.cs` | 纯调度层（334 行）：30Hz 固定步、5 步帧同步、F1 调试 HUD、暂停层、触屏控件、强制结算冒烟夹具；结算判定拆到 `GameResultTracker.cs`、LAN 广播拆到 `LanBeaconHost.cs` |
| `GameResultTracker.cs` | 只读观察 `BattleWorld.Result` 与本地死亡，延时 1.2s/0.6s 后 `App.PostGameResult`；Dedicated Server 不切场景 |
| `LanBeaconHost.cs` | 仅 `Transport==Server` 启动，每 0.2s 刷新房间人数并驱动 `LanDiscovery` 广播 |
| `GameOverScene.cs` | 通用结算页（**取代模板 VictoryScene**）：`GameResultKind{None,Victory,Defeat,Timeout,Aborted}` + `GameResult`；「再战一局/重试本关」→`LevelSelectScene`，「回主菜单」/Esc→`MainScene` |
| `BattleRenderer.cs` | 纯绘制编排器（76 行）：按模板顺序调用 `render/passes/` 下各 `*Pass`，共享 `BattleRenderContext`（只读 `RenderView`） |
| `OnlineScene.cs` | `LanDiscovery` 房间列表 + 直连弹窗 |
| `SettingsScene.cs` / `SettingsSubScene.cs` | 设置枢纽（网络/声音/画面/按键绑定）与子页公共骨架 |
| `NetworkSettingsScene.cs` | IP `ComboboxInput`（本地 IP 下拉）+ 端口 `Inputbox`，IPv4/端口校验与自动保存 |
| `AudioSettingsScene.cs` / `DisplaySettingsScene.cs` | BGM/SFX 自绘 `UiVolumeSlider`（5% 吸附）；全屏开关（仅运行时，不持久化） |
| `BindingsScene.cs` | 键盘/手柄分页重绑 7 个动作（MoveUp..Pause），带冲突重分配与图标显示；**直接继承 `Scene`** 而非 `SettingsSubScene` |
| `SettingsNavigation.cs` | 设置页事件码常量（`Event=0x9`） |

场景切换优先用 `App.Scenes.RequestTransition(...)`（延迟到本帧事件末），不要在 `Render` 里直接 `Change`；但仍有立即切换：`GameApp.cs:188`（`SettingsNavigation.BackToMain` → `Scenes.Change`）、`GameApp.cs:152,154`（`Initialize` → `Scenes.Push`）、`OnlineScene.cs:234`（Esc → `Scenes.Change`）。结果路由：`GameResultTracker.Post` → `GameApp.PostGameResult` → `GameScene.GameResultEvent (0x8)` → `GameApp.ProcessUserEvents` → `RequestTransition(new GameOverScene(...))`。`GameScene` 仍保留 `VictoryEvent` 等兼容别名（未使用）。

### 2.2 运行时宿主与设施

- `GameApp`（`scenes/GameApp.cs`，`internal sealed`）：`Window`/`R2d`/`Width`（自适应 240..1200，高 320，`DesignWidth=480`）/`Height`/`Content`/`Input`/`Settings`/`Bindings`/`Audio`/`Scenes`/`SelectedCharId`/`SelectedLevel`/`SelectedNickname`（默认 `"玩家"`）/`Mode`/`LastResult`/`Frame`/`Fps`。`Update(dt)` 顺序：dt 钳制 `[0,0.05]` → `Frame++`/每 0.5s 刷新 `Fps` → 自适应呈现（宽度变则 `Scenes.Relayout()`）→ `Input.BeginFrame` → `Bindings.Advance` → `Scenes.HandleEvent` → `ProcessUserEvents` → `Scenes.Update` → `ProcessPending` → 中性灰白清屏 + `Scenes.Render` + `End`。
- `GameEntry.cs`（`ProjectProxy2D`）+ `SlothEntry.cs`（`SlothGame`，UCO/Mono 兼容垫片）：`clr_host.cpp` 查 `SlothGame.SlothEntry.OnInit/OnUpdate/OnShutdown`，转发到 `GameEntry`；`GameEnv` 封装 `Sloth.Core.Env` 读环境变量，不用 `System.Environment`。
- `InputFrame`（`input/InputFrame.cs`）：键鼠/IME 快照、`GetKey/GetKeyDown/GetKeyWasPressed`、`TakeTypedText`（UTF-8）、`IsComposing`。
- `Painter`（`render/Painter.cs`）：`Fill/Stroke/Line/Text/TextCenter/TextWidth/Sprite/DrawPanel/DrawImage/DrawImageSliced/ApplyPaperButton/ApplyTexturedButton/ApplyStyledField/FillPageBackground` + `UiPalette` + 九宫格路径常量。
- `UiControls`（`render/UiControls.cs`）：`UiLayout`/`UiButton`/`UiText` 及自绘 `UiVolumeSlider`（九宫格轨道 + 圆形 thumb，5% 档位吸附、跨档 Tap 音），`AudioSettingsScene` 与 `PauseLayer` 共用。
- `Content`（`render/Content.cs`）：`PlayerImage`/`EnemyImage`/`FontSmall/FontBig/FontTitle/FontNameplate`（10px 名牌）/CJK 字体候选/`Icon(path)`。
- 定点数：全局别名 `Fp = System.Int64`（Q32.32），运算走 `Sloth.Math.Fixed.*`；随机数用 `Sloth.Core.Lcg.*`（`numerics/Lcg.cs` 薄封装）。

### 2.3 玩法与战斗（组件化三层，非 ECS registry）

「纯数据 Component / 纯规则 Rules / 系统编排 Systems」三层，实体仍以 `BattleWorld` 的 `List<*>` 存放（非真正 ECS registry）。目录与命名空间一一对应：`game/` 为 `ProjectProxy2D.Game`（`BattleWorld` + `Phase`/`SystemEntry` 及系统调度清单），`game/components/` 为 `.Game.Components`，`game/rules/` 为 `.Game.Rules`，`game/systems/` 为 `.Game.Systems`，`game/snapshot/` 为 `.Game.Snapshot`，`game/session/` 为 `.Game.Session`。

- **约定**：Components 只有字段与只读派生属性，按配置段（构造期定、不进快照）/ Sim 段（进快照与校验和）/ 表现段（不进快照）分界；Rules 是无状态纯函数，只读写传入的组件与地图，不扫描实体列表、不调用 System；Systems 遍历实体列表调用 Rules，**系统之间互不调用**，只通过组件字段传递信息（如 `PlayerSystem` 写 `PendingAttack` → `CombatSystem` 同帧消费）。
- `BattleWorld.cs`：聚合根，`List<PlayerComponent/EnemyComponent/BulletComponent>`、`List<HealBurstEvent>`、`LevelMap Map`、`Lcg Rng`、`FrameId`/`EnemyQuotaRemaining`/`Kills`/`Result` 等，并内置系统调度：`Phase`（`OnStart/PreUpdate/OnUpdate/PostUpdate`）、`SystemEntry`（`Name/Phase/Action<BattleWorld>`）、`Systems` 清单与 `Add`/`RunPhase`，`RegisterSystems` 按注册顺序装配 12 条系统：`spawn_initial → begin_tick → player_system → combat_system → enemy_system → bullet_system → knockback_system → separation_system → collision_system → cleanup_system → enemy_maintain → evaluate_result`（前两条分别一次性/PreUpdate，中间 8 条 OnUpdate，末两条 PostUpdate 仅 `Started` 时执行）。`Step()`：`FrameId++ → PreUpdate → OnUpdate → (Started) PostUpdate`。`EvaluateResult` 仅判 Victory，Defeat 由场景侧 `GameResultTracker` 判。
- `components/`：`ActorComponent`（抽象基类，Q32.32 左上角坐标）、`PlayerComponent`（含 `PlayerCommand`、双技能档案、`PendingAttack`）、`EnemyComponent`（三态 AI + A* 路径状态）、`BulletComponent`（箭/魔法弹、`HitIds` 穿透去重）、`HealBurstEvent`（特效事件）。碰撞盒：Player 0.8×0.8、Enemy 0.65625×0.46875、箭 0.15625×0.6875、魔法弹 0.3125²。
- `rules/`：`AimTable`（255 项定点三角表，MaxYaw=254）、`CombatRules`（伤害/击退）、`GeometryRules`（AABB/攻击盒/Liang-Barsky 扫掠）、`MovementRules`（先 Y 后 X 贴墙、击退位移）、`PathFinder`（4 向 A* 二叉堆）、`PlayerRules`（命令/朝向）。
- `systems/`：`BeginTickSystem`（存 `PrevX/PrevY`）、`PlayerSystem`（移动/死亡复活/攻击意图，不直接结算伤害）、`CombatSystem`（6 种 `CombatMode`：Melee/Ranged/Heal/Execute/Bash/Aoe）、`EnemySystem`（巡逻/追击/攻击 + 寻路）、`BulletSystem`（10 步二分贴墙 + 扫掠命中）、`KnockbackSystem`、`SeparationSystem`（敌人两两推开）、`CollisionSystem`（帧末最多 8 pass 推出墙格）、`CleanupSystem`（移除死敌 `Kills++` 与被子弹）、`EnemySpawnSystem`（维持 `MaintainEnemyCount=10`）。
- 逻辑 30Hz（`GameConfig.FixedTimestep=1/30`），双技能数据来自 `data/characters.json`。表现层与逻辑解耦：`RenderView.cs` 只保留纯数据视图与 `RenderEffectQueue`，`InterpolatePass.Build`（`render/passes/InterpolatePass.cs`）做 Fp→float 与 30Hz→渲染帧插值；其余 11 个 `*Pass` 对应模板 `passes/*_pass.h`，共享 `BattleRenderContext`（纯渲染状态，不触碰逻辑世界）；`PlayerAnimator`（12FPS）、`HeldWeaponRenderer`、`HpBarRenderer`（胶囊血条 + 10px 头顶名牌）为 pass 内部辅助类。

### 2.4 帧同步网络（`FrameSyncSession.cs` + `csharp/net/`）

WebSocket（`Sloth.Net.*`）+ msgpack（`Sloth.Codec.Msgpack.*`），4 模式由 `NetModeConfig.ForMode((int)App.Mode)` 决定（Single/Host/Client/Server 的权威、本地玩家、传输、校验和、日志标签）。

每逻辑 tick 严格 5 步（`GameScene.LogicTick`）：`FrameSyncSession.Tick`（权威打包广播命令帧并算步前 MD5 校验和；客户端发变化输入）→ `ConsumeCommandFrame`（客户端丢弃 `frameId <= ServerFrameId`，校验校验和）→ `ApplyFrame`（join→leave→input）→ `BattleWorld.Step` → `FrameSyncSession.AfterStep`（权威存 `WorldSnapshot` 含 RNG 状态/配额/刷怪下标/击杀）。`FrameSyncSession` 按 `Transport==Client` 委派 `ClientSession` 或 `ServerSession`，共享 `ChecksumRecorder`。客户端连接 → `CmdLoading` → `S2CCmdLoading` 重建 `BattleWorld` 与 `Lcg` 状态后 `CmdPlayerJoin`；支持 1s 自动重连与 5s 连接超时（断线重连必然重新 loading 重建世界）。退出按 `cfg.LogTag` 落盘 `checksum_log*.txt`。LAN 房间走 `LanDiscovery.cs`（UDP 30001 广播，1s beacon，3500ms 过期）。

`csharp/net/`（命名空间 `ProjectProxy2D.Net`，底层传输/协议）：`MsgPack.cs`、`Protocol.cs`、`NetPeer.cs`、`NetMode.cs`、`StateChecksum.cs`、`LanDiscovery.cs`；帧同步编排在 `csharp/game/session/`：`FrameSyncSession.cs`、`ServerSession.cs`、`ClientSession.cs`、`SessionPeer.cs`、`ChecksumRecorder.cs`。校验和仅覆盖实体 `Id + X + Y`（`ChecksumRecorder.CollectEntries`），客户端不一致只打 `[CHECKSUM] MISMATCH` 日志、不回滚；loading 快照含子弹但客户端 `HandleLoading` 忽略子弹（双方由相同输入确定性生成）。**销毁语义坑**：`NetServer/NetClient.Dispose` 与 `MsgPackWriter.Dispose` 须先调对应 `Sloth.Net.*`/`Sloth.Codec.Msgpack.*` 的 `Destroy` 再 `GC.SuppressFinalize(handle)` 避免 double free（`NetSmokeCheck` 会强制 GC 验证）；`MsgPack.Parse` 是纯托管字节解析，不持有 native 句柄，无需 `Destroy`。

### 2.5 玩家昵称（表现层）

`CharacterSelectScene` 用 `Sloth.R2d.Inputbox`（UTF-8 `TakeTypedText` + ASCII 扫描码兜底）输入，存 `GameApp.SelectedNickname`（默认 `"玩家"`）。开局 `InjectLocalJoin` / 客户端 `CmdPlayerJoin` 携带昵称，S2C `PackJoin` 5 项第 5 项（index 4），`Protocol.Entity` 数组 26 项末尾第 26 项（index 25）传播，落地 `PlayerComponent.Nickname`；`HpBarRenderer.DrawNameplate` 在血条上方绘制 10px 名牌（截断 10 字、带深色描边），并用于 LAN 房间名与 `[net]` 日志。**明确不参与确定性逻辑**（`PlayerComponent.cs`、`Protocol.cs` 注释），校验和不纳入昵称。

### 2.6 输入、绑定与设置

- `input/InputBindings.cs` + `BindingInput.cs` + `GamepadInput.cs` + `Scancodes.cs` + `GameplayInputState.cs` + `AimQuantize.cs`：9 个 `InputAction`（界面可重绑前 7 个），`bindings.cfg` v2（`[keyboard]`/`[gamepad]` 段，兼容 v1 迁移）；键盘 WASD/方向键、Space=攻击、J=技能、Esc/AcBack=暂停；手柄十字键+左摇杆、South/RT=攻击、West=技能、Start=暂停。每帧 `GameApp.Update` 调 `Bindings.Advance(GamepadInput.Read(0))`。`AimQuantize` 把本地方向掩码量化为 8 向角（0..254），`GameScene.LogicTick` 传给 `_net.Tick(mask, yaw)`。
- `input/GameplayInputState.cs` 汇总键盘/摇杆/触屏/手柄四个独立掩码；`components/TouchControls.cs` 用 `Sloth.R2d.Joystick` 绘制虚拟摇杆+攻击/技能/暂停键。
- `config/SettingsStore.cs`（`settings.cfg`：`server_ip` 默认 `192.168.2.28`、`server_port` 30000、音量、碰撞显示；`Fullscreen` 仅运行时不落盘）、`IpPortInput.cs`（IPv4/端口校验、本机 IP 枚举）。

### 2.7 数据、SDL IO 与背景色

- **统一 SDL IO**：`config/AssetPaths.cs` 是 C# 文件访问统一入口（`Exists/ReadText/ReadLines/WriteText` → `Sloth.Core.Utils.*`，底层 SDL IO）。只读资源（`data/*.json`、`levels/*.tmj`、`tilesheet.png`、图标/贴图）直接传相对路径，桌面读 CWD、Android 直读 APK assets，`TileBase` 恒空；可写用户数据（`settings.cfg`/`bindings.cfg`/`checksum_log*.txt`）经 `Resolve` 落 `JOY_DATA_DIR`（`SDL_GetPrefPath` 内部存储）。`SettingsStore`/`CharacterCatalog`/`WeaponCatalog`/`InputBindings`/`AudioManager`/`LevelMap`/`ChecksumRecorder` 均已移除 `System.IO`。子仓 `061e3555` 新增 `sloth_core_utils_write_file` 支撑覆盖写。
- `world/LevelMap.cs` 用 `Sloth.Scene.Tilemap.LoadFileJson` 加载 `"levels/levelN.tmj"`，光栅化碰撞层与出生点，缓存 8 关；`config/` 含 `AssetPaths`、`GameConfig`、`CharacterCatalog`、`WeaponCatalog`、`SettingsStore`、`IpPortInput`。
- **全站背景色**：`UiPalette.Paper (246,246,246)` 中性灰白（R=G=B，去暖偏），所有场景 `Render()` 首行与 `MapPass.Draw` 调 `Painter.FillPageBackground`，`GameApp.Update` 清屏色同为 `Paper`，避免切场景闪白；顶部 `Slate (40,40,48)` 标题带配 `OnDark (245,245,245)` 文字，弹窗遮罩为 `Slate α=120`。无残留米黄/纯白整屏填充（`PageBeige` 名称仍在但值已是灰 `238³`，仅用于组合框色槽 10）。

---

## 3. 已知问题与未完成项（均为局部，非大阶段）

1. **关卡占位**：`assets/levels/` 只有 `level1/6/7/8.tmj`，6–8 复用关卡 1 数据，`MetaDescs` 标记 6–8 为「测试占位关」，`LevelEnemyTotal`/`EnemyTotal` 硬编码 100。
2. **选人页返回分支**：`CharacterSelectScene.GoBack` 非 Single 模式仅打印 `"-> Online (no transition stub)"`，未真正切回 `OnlineScene`。
3. **CI 覆盖**：`.github/workflows/desktop.yml` 跑 `gen_bindings.js --check` 与 `--smoke 60`（断言 `smoke finished`、`command-line mode`）；`CMakeLists.txt` 注册 CTest `project_proxy2d_smoke --smoke 180`。`--net-smoke`、`PROXY2D_SETTINGS_SMOKE`、`PROXY2D_WALL_SMOKE` **尚未接入 CI**，需本地手动跑；`android-build.yml` 只校验 APK 内容不跑冒烟。
4. **遗留死代码/旧产物**：`GameApp.SmokeFrames`、`InputFrame.SetSimulatedKey/ClearSimulatedKeys`、`GameScene.VictoryEvent` 等兼容别名、`OnlineScene.OnlineServer` 未使用；`csharp/bin/`、`csharp/obj/` 下有旧工程名 `Joy.dll`/`JoyGame.dll` 构建产物；`clr_host.cpp:171-174` 关于「C# 走 System.IO 需解包只读资源」的注释已与 `AssetPaths.cs` 矛盾（只读资源解包冗余，仅 `JOY_DATA_DIR` 仍需保留）；`SettingsSmokeCheck.cs:56-59,402-413` 仍用 `System.IO.File` 做配置快照还原（仅冒烟用）。
5. **手柄菜单导航**：玩法支持手柄，菜单 UI 仍为鼠标/触摸；不做全手柄菜单导航（既定取舍）。

---

## 4. 两仓协作与工程约定

- **构建模型**：`slothlite` 通过 `sloth::all`（INTERFACE target）做**源码注入**而非静态库——`include/sloth/defs.h` 的 `PIXELS_PER_METER` 等 `#ifndef` inline 契约要求引擎与宿主所有 TU 看到同一组编译宏，故故意不建库。主仓 `CMakeLists.txt` 必须按序 `add_subdirectory(msgpack/spine/SDL)` → 探测 CLR 并设置全局属性 → `sloth_add_sources` → 在定义 target 的目录调 `sloth_ide_source_groups()`。不要擅自改成静态库。
- **显式清单**：引擎源码与 IDE 头清单在 `third_party/slothlite/cmake/SlothSources.cmake`，**新增/删除 `.h` 必须在此登记**（`SLOTH_HEADERS_SRC`），否则 VS 解决方案资源管理器看不到；C++ 文件变更需重新 CMake configure。
- **生成物门禁**：引擎 `sloth.idl` 驱动的 thunk/vtable/C# 绑定生成物入库，`desktop.yml` 用 `gen_bindings.js --check` 校验；改 IDL 或生成器须在子仓重新 `--emit`。域纯度/布局审计用 `audit_domain_purity.js`、`audit_domain_layout.js`。
- **子仓更新流程**：改引擎先在 `third_party/slothlite` 内提交并推送，再回主仓 `git add third_party/slothlite` 提交更新 gitlink 并推送。子仓默认可能是 detached HEAD，提交前先 `git checkout main`。
- **两仓检查**：提交前分别 `git diff --check`；不要删 `.codebuddy`（工程数据，非缓存）。

## 5. 编码坑速查

1. **中文字宽/字节**：`Sloth.R2d.Text.Printx` 的 `len` 是 UTF-8 **字节数**（用 `Encoding.UTF8.GetByteCount`），传 `string.Length` 会截断中文；居中用 `TextMeasureW`/`Painter.TextWidth`。
2. **图片**：用 `Image.DrawRect` / `JoyR2dImageDrawExScalar`（全标量），绕开未开放的 `jrect_t*` 版本。
3. **定点数**：逻辑统一 `Fp`（Q32.32 `long`），不要引入 float 参与跨端逻辑；渲染才转 float。
4. **确定性**：随机数用 `Lcg` 并跟随服务端下发的 `random_state`；接帧同步时保持 5 步顺序与校验和（`Id+X+Y`）一致；新增玩法逻辑须放进 `systems/` 并在 `BattleWorld.RegisterSystems` 登记顺序，纯计算放进 `rules/`，不要在 System 间互调。
5. **联机暂停**：暂停只在 `Transport == NetTransport.None`（单机）时停表（`GameScene.CreateLocalUi` 注入 `PauseLayer(pauseSimOnOpen: ...)`），Host/Client 暂停仍跑逻辑避免双端帧号发散。
6. **临时调试入口**：调试用 `PROXY2D_START_PLAY` / `PROXY2D_FORCE_GAME_RESULT` 环境变量，不要往 `GameApp.Initialize` 里写死临时 `Scenes.Push`。
7. **文件访问**：C# 侧一律走 `AssetPaths`（SDL IO），不要直接用 `System.IO`；写文件只对 `AssetPaths.Resolve(...)` 的可写路径调用 `AssetPaths.WriteText`。

---

## 6. 接手检查清单

- [ ] 阅读本文件 §2、§4，确认两仓工作区干净、gitlink 指向已推送的子仓提交（`436950b` / `061e3555`）
- [ ] 构建 `cmake --build build --config Debug --target project_proxy2d`（0 Warning / 0 Error）
- [ ] 跑四项冒烟：`--smoke 180`、`--net-smoke 1`、`PROXY2D_SETTINGS_SMOKE=1 --smoke 1`、`PROXY2D_WALL_SMOKE=1 --smoke 1`，确认 `[api.cs] PASS` / `[net-smoke] PASS` / `[settings-smoke] PASS` / `[wall-smoke] PASS`
- [ ] 子仓门禁：`node api/tools/gen_bindings.js --check`
- [ ] 若改动引擎：先在子仓提交推送，再更新主仓 gitlink；提交前两仓 `git diff --check`
