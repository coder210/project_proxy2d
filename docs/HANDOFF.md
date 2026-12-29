# project_proxy2d 交接任务书

> 更新时间：2026-12-27
> 读者：接手的 AI / 开发者
> 引擎：子模块 `third_party/slothlite`（SlothLite，公开仓 `https://github.com/coder210/slothlite`），全部 API 命名空间为 `Sloth.*`
> 现状：**游戏主体已完成**——菜单/设置/选人/选关/联机大厅/战斗/结算全链路打通，含帧同步网络、双技能战斗、键鼠+手柄统一绑定、玩家头顶昵称。三项冒烟全绿。本文件以「现状 + 维护约定」为主，不再有未完成的大阶段。

---

## 0. 一句话现状

主仓是「C++ 瘦宿主 + C# 游戏」：`main.cpp`/`clr_host.cpp` 负责加载 CoreCLR，窗口、渲染、玩法、场景、网络全在 `csharp/`（`SlothGame.dll`）。引擎以 git submodule 形式位于 `third_party/slothlite`，通过「源码注入」编进宿主。当前 HEAD 主仓 `d9516ac`、子仓 `2b91f598`（`0.5.0-32-g2b91f598`），**两仓工作区均干净、已提交推送**。默认入口 `splash → main`；`PROXY2D_MODE=server` 或 `PROXY2D_START_PLAY=1` 直达 `GameScene`。

---

## 1. 仓库、构建与验证

### 1.1 目录

| 路径 | 说明 |
| --- | --- |
| `e:\c++\project_proxy2d` | 主仓（C++ 宿主 + C# 游戏） |
| `main.cpp`、`clr_host.cpp` | 瘦宿主：SDL 应用回调 + CoreCLR 加载/资源解包/命令行参数 |
| `csharp/` | 全部 C# 代码，工程 `csharp/ProjectProxy2D.csproj`（程序集 `SlothGame.dll`，`net8.0`） |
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

### 1.3 运行与三项冒烟基线（必须保持 PASS）

```bash
cd e:/c++/project_proxy2d

# 1) 绑定 + 180 帧主流程（CI 也跑这个；CTest: project_proxy2d_smoke）
./build/Debug/project_proxy2d.exe --smoke 180

# 2) 网络底层（真实 WebSocket 回环 + UDP LAN 广播）
./build/Debug/project_proxy2d.exe --net-smoke 1

# 3) 设置/按键绑定/图标/角色配置自检（无专用 CLI，靠环境变量触发）
PROXY2D_SETTINGS_SMOKE=1 ./build/Debug/project_proxy2d.exe --smoke 1
```

当前基线输出（数字如 `ticks`、`from=` 端口会浮动，关键断言字段固定）：

```
[cs] [api.cs] PASS ticks=1746 cache=0 live=6->7->6 destroyed=1 real=True opaque=True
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
     focus=ok local-ips=8 icons=ok button-tex=ok bindings-kb+gp=ok
[cs] smoke finished: frames=1 exit=0
```

> 冒烟实现位于 `csharp/smoke/`：`BindingSmokeCheck.cs`（`--smoke N` 时 `smokeFrames>0` 触发，打印 `[api.cs] PASS`）、`NetSmokeCheck.cs`（`PROXY2D_NET_SMOKE=1`）、`SettingsSmokeCheck.cs`（`PROXY2D_SETTINGS_SMOKE=1`）。三者都在 `GameEntry.OnInit` 阶段短路，不进入正常场景循环；`SettingsSmokeCheck` 在 `finally` 中恢复 `settings.cfg` / `bindings.cfg`。

### 1.4 宿主可用参数（`clr_host.cpp`）

`--smoke N`、`--net-smoke N`、`--assembly <dll>`（默认 `SlothGame.dll`）、`--mode <single|host|client|server>`、`--server-ip <ip>`、`--server-port <port>`。

后三个会写成环境变量 `PROXY2D_MODE` / `PROXY2D_SERVER_IP` / `PROXY2D_SERVER_PORT`，**C# 侧已接通**（`GameApp.ApplyLaunchOverrides()`）。另有一些 C# 直接读取的夹具变量：`PROXY2D_START_PLAY=1`（直达 `GameScene`）、`PROXY2D_FORCE_GAME_RESULT=1|2|3|4`（直达结算页 Victory/Defeat/Timeout/Aborted）。

---

## 2. 当前完成度

### 2.1 场景（`csharp/scenes/`，命名空间 `ProjectProxy2D.Scenes`）

基类 `Scene.cs`（`Load/Relayout/HandleEvent/HandleUiEvent/Update/Render/Destroy`）；项目自有 `SceneManager.cs`（`Push/Change/RequestTransition/RequestPush/RequestPop/PostUserEvent/ProcessPending/Reset`）与 `GameApp.cs` 宿主。

| 文件 | 类 / 角色 |
| --- | --- |
| `SplashScene.cs` | 3.0s logo 淡入淡出 → `MainScene` |
| `MainScene.cs` | 星空粒子 + 标题 + `MenuLayer` 四按钮（开始/联机/设置/退出） |
| `CharacterSelectScene.cs` | 定义 `GameModeKind{Single=0,Host=1,Client=2,Server=3}`；角色卡+立绘/武器预览+昵称输入框；确认后 Client→`LoadingScene`，其余→`LevelSelectScene` |
| `LevelSelectScene.cs` | 8 关主从列表 + 小地图 + 难度点；`selected>=6` 拦截弹窗（模板行为） |
| `LoadingScene.cs` | 0.5s 设 `App.SetMode` 并建 `GameScene`，1.5s 切入 |
| `GameScene.cs` | 战斗主驱动：30Hz 固定步、5 步帧同步、HUD、暂停层、触屏控件、F1 调试 HUD、结算判定、强制结算冒烟夹具 |
| `GameOverScene.cs` | 通用结算页（**取代模板 VictoryScene**）：`GameResultKind{None,Victory,Defeat,Timeout,Aborted}` + `GameResult`；「再战一局/重试本关」→`LevelSelectScene`，「回主菜单」/Esc→`MainScene` |
| `GameResultTracker.cs` | 观测 `BattleWorld.Result` 与本地死亡，延时后 `App.PostGameResult`；Dedicated Server 不切场景 |
| `BattleRenderer.cs` | 纯绘制编排器：按模板 `passes/` 顺序调用 `render/passes/` 下各 `*Pass`，共享 `BattleRenderContext`（纯渲染状态），只读 `RenderView` |
| `OnlineScene.cs` | `LanDiscovery` 房间列表 + 直连弹窗 |
| `SettingsScene.cs` / `SettingsSubScene.cs` | 设置枢纽（网络/声音/画面/按键绑定）与子页公共骨架 |
| `NetworkSettingsScene.cs` | IP `ComboboxInput`（本地 IP 下拉）+ 端口 `Inputbox`，IPv4/端口校验与自动保存 |
| `AudioSettingsScene.cs` / `DisplaySettingsScene.cs` | BGM/SFX `Slider`；全屏开关（仅运行时，不持久化） |
| `BindingsScene.cs` | 键盘/手柄分页重绑 7 个动作（MoveUp..Pause），带冲突重分配与图标显示 |
| `SettingsNavigation.cs` | 设置页事件码常量 |

场景切换统一用 `App.Scenes.RequestTransition(...)`（延迟到本帧事件末），不要在 `Render` 里直接 `Change`。结果路由：`GameResultTracker.Post` → `GameApp.PostGameResult` → `GameScene.GameResultEvent (0x8)` → `GameApp.ProcessUserEvents` → `RequestTransition(new GameOverScene(...))`。`GameScene` 仍保留 `VictoryEvent` 等兼容别名（未使用）。

### 2.2 运行时宿主与设施

- `GameApp`（`scenes/GameApp.cs`，`internal sealed`）：`Window`/`R2d`/`Width`（自适应 240..1200，高 320，`DesignWidth=480`）/`Height`/`Content`/`Input`/`Settings`/`Bindings`/`Audio`/`Scenes`/`SelectedCharId`/`SelectedLevel`/`SelectedNickname`（默认 `"玩家"`）/`Mode`/`LastResult`/`Frame`/`Fps`。`Update(dt)` 顺序：自适应呈现 → `Input.BeginFrame` → `Bindings.Advance` → `Scenes.HandleEvent` → `ProcessUserEvents` → `Scenes.Update` → `ProcessPending` → 白底清屏 + `Scenes.Render` + `End`。
- `GameEntry.cs`（`ProjectProxy2D`）+ `SlothEntry.cs`（`SlothGame`，UCO/Mono 兼容垫片）：`clr_host.cpp` 查 `SlothGame.SlothEntry.OnInit/OnUpdate/OnShutdown`，转发到 `GameEntry`。
- `InputFrame`（`input/InputFrame.cs`）：键鼠/IME 快照、`GetKey/GetKeyDown/GetKeyWasPressed`、`TakeTypedText`（UTF-8）、`IsComposing`。
- `Painter`（`render/Painter.cs`）：`Fill/Stroke/Line/Text/TextCenter/TextWidth/Sprite/DrawPanel/DrawImage/DrawImageSliced/ApplyTexturedButton` + `UiPalette`。
- `Content`（`render/Content.cs`）：`PlayerImage`/`EnemyImage`/`FontSmall/FontBig/FontTitle/FontNameplate`（10px 名牌）/CJK 字体候选/`Icon(path)`。
- 定点数：全局别名 `Fp = System.Int64`（Q32.32），运算走 `Sloth.Math.Fixed.*`；随机数用 `Sloth.Core.Lcg.*`。

### 2.3 玩法与战斗（OOP，无 ECS）

旧的 `csharp/systems/` 与 ECS 风格组件底稿已删除；当前是 `csharp/game/` 的 OOP 聚合根，**没有 ECS**，`Protocol.Entity` 只是联机快照线格式。目录与命名空间一一对应：`game/` 为 `ProjectProxy2D.Game`（`BattleWorld`/`AimTable`/`PathFinder`/`EnemySpawner`），`game/components/` 为 `.Game.Components`（纯数据 `*Component`），`game/systems/` 为 `.Game.Systems`（静态 `*System` + `SnapshotMapper`），`game/session/` 为 `.Game.Session`（帧同步会话）。

- `BattleWorld.cs`：聚合根，`List<Player>`/`List<Enemy>`/`List<Bullet>`/`LevelMap Map`/`Lcg Rng`/`FrameId`/`EnemyQuotaRemaining`/`Kills`/`Result`。`Step()`：BeginTick → Player/Enemy/Bullet Tick → 击退 → 敌人分离 → 清理死敌（`Kills++`）→ `EnemySpawner.Maintain` + 胜负判定（配额清零且场上无敌人 → Victory）。
- `Actor.cs` / `Player.cs` / `Enemy.cs` / `Bullet.cs`：Q32.32 坐标、0.8×0.8 格碰撞盒、先 Y 后 X 分轴贴墙；敌人 0=巡逻/1=追击/2=攻击 + A* 寻路；箭矢/法弹扫掠碰撞（10 步二分 + Liang-Barsky），穿透弹用 `HitIds` 去重。
- 战斗：30Hz 固定逻辑（`GameConfig.FixedTimestep = 1/30`）；每角色双技能 `Primary`（普攻）/`Secondary`（技能），`CombatMode` 含 `Melee/Ranged/Heal/Execute/Bash/Aoe`，数据来自 `data/characters.json`。
- `AimTable.cs`（255 项定点三角表）、`PathFinder.cs`（4 向 A*，二叉堆）、`EnemySpawner.cs`（维持 `MaintainEnemyCount=10`）。
- 表现层与逻辑解耦：`RenderView.cs` 单向导出 float 视图，`InterpolatePass`（`render/passes/InterpolatePass.cs`）做 30Hz→渲染帧插值；`render/passes/` 下各 `*Pass` 对应模板 `passes/*_pass.h`（`CameraFollowPass`/`MapPass`/`PlayerPass`/`EnemyPass`/`BulletPass`/`BurstPass`/`CollisionDebugPass`/`EnemyCounterHudPass`/`FpsPass`/`PlayerStatusHudPass`/`FrameDisplayPass`），共享 `BattleRenderContext`；`PlayerAnimator.cs`（12FPS 序列帧）、`HeldWeaponRenderer.cs`（武器图集裁剪/挥砍/拉弓）、`HpBarRenderer.cs`（胶囊血条 + 10px 头顶名牌）为 pass 内部调用的辅助类。

### 2.4 帧同步网络（`FrameSyncSession.cs` + `csharp/net/`）

WebSocket（`Sloth.Net.*`）+ msgpack（`Sloth.Codec.Msgpack.*`），4 模式由 `NetModeConfig.ForMode((int)App.Mode)` 决定（Single/Host/Client/Server 的权威、本地玩家、传输、校验和、日志标签）。

每逻辑 tick 严格 5 步（`GameScene.LogicTick`）：`FrameSyncSession.Tick`（权威打包广播命令帧并算步前 MD5 校验和；客户端发变化输入）→ `ConsumeCommandFrame`（客户端丢弃 `frameId <= ServerFrameId`，校验校验和）→ `ApplyFrame`（join→leave→input）→ `BattleWorld.Step` → `FrameSyncSession.AfterStep`（权威存 `WorldSnapshot` 含 RNG 状态/配额/击杀）。客户端连接 → `CmdLoading` → `S2CCmdLoading` 重建 `BattleWorld` 与 `Lcg` 状态后 `CmdPlayerJoin`；支持 1s 自动重连与 5s 连接超时。退出按 `cfg.LogTag` 落盘 `checksum_log*.txt`。LAN 房间走 `LanDiscovery.cs`（UDP 30001 广播，1s beacon，3500ms 过期）。

`csharp/net/`（命名空间 `ProjectProxy2D.Net`，底层传输/协议）文件：`MsgPack.cs`、`Protocol.cs`、`NetPeer.cs`、`NetMode.cs`、`StateChecksum.cs`、`LanDiscovery.cs`；帧同步会话编排在 `csharp/game/session/`（命名空间 `ProjectProxy2D.Game.Session`）：`FrameSyncSession.cs`、`ServerSession.cs`、`ClientSession.cs`、`SessionPeer.cs`、`ChecksumRecorder.cs`。**销毁语义坑**：`NetServer/NetClient.Dispose` 与 `MsgPackWriter.Dispose`/`MsgPack.Parse` 必须先调对应 `Sloth.Net.*`/`Sloth.Codec.Msgpack.*` 的 `Destroy` 再 `GC.SuppressFinalize(handle)`，避免 double free（`NetSmokeCheck` 会强制 GC 验证）。

### 2.5 玩家昵称（表现层）

`CharacterSelectScene` 用 `Sloth.R2d.Inputbox`（UTF-8 `TakeTypedText` + ASCII 扫描码兜底）输入，存 `GameApp.SelectedNickname`（默认 `"玩家"`）。经 `Protocol.PlayerJoin` 第 4 字段与 `Protocol.Entity` 数组第 23 项（index 22）传播，落地 `Player.Nickname`；`HpBarRenderer.DrawNameplate` 在血条上方绘制 10px 名牌（截断 10 字、带深色描边），并用于 LAN 房间名与 `[net]` 日志。**明确不参与确定性逻辑**（`Player.cs`、`Protocol.cs` 注释）。

### 2.6 输入、绑定与设置

- `input/InputBindings.cs` + `BindingInput.cs` + `GamepadInput.cs` + `Scancodes.cs` + `GameplayInputState.cs`：9 个 `InputAction`（界面可重绑前 7 个），`bindings.cfg` v2（`[keyboard]`/`[gamepad]` 段，兼容 v1 迁移）；键盘 WASD/方向键、Space=攻击、J=技能、Esc=暂停；手柄十字键+左摇杆、South/RT=攻击、West=技能、Start=暂停。每帧 `GameApp.Update` 调 `Bindings.Advance(GamepadInput.Read(0))`。
- `input/GameplayInputState.cs` 汇总键盘/摇杆/触屏/手柄掩码；`components/TouchControls.cs` 用 `Sloth.R2d.Joystick` 绘制虚拟摇杆+攻击/技能/暂停键。
- `config/SettingsStore.cs`（`settings.cfg`：`server_ip` 默认 `192.168.2.28`、`server_port` 30000、音量、碰撞显示）、`IpPortInput.cs`（IPv4/端口校验、本机 IP 枚举）。

### 2.7 数据

`world/LevelMap.cs` 用 `Sloth.Scene.Tilemap.LoadFileJson` 加载 `assets/levels/levelN.tmj`，光栅化碰撞层与出生点，缓存 8 关；`config/` 含 `GameConfig`、`CharacterCatalog`、`WeaponCatalog`、`SettingsStore`、`IpPortInput`。

---

## 3. 已知问题与未完成项（均为局部，非大阶段）

1. **关卡占位**：`assets/levels/` 只有 `level1/6/7/8.tmj`，6–8 复用关卡 1 数据，`MetaDescs` 标记 6–8 为「测试占位关」，`LevelEnemyTotal`/`EnemyTotal` 硬编码 100。
2. **选人页返回分支**：`CharacterSelectScene.GoBack` 非 Single 模式仅打印 `"-> Online (no transition stub)"`，未真正切回 `OnlineScene`。
3. **CI 覆盖**：`.github/workflows/desktop.yml` 跑 `gen_bindings.js --check` 与 `--smoke 60`（断言 `smoke finished`、`command-line mode`）；`CMakeLists.txt` 注册 CTest `project_proxy2d_smoke --smoke 180`。`--net-smoke` 与 `PROXY2D_SETTINGS_SMOKE` **尚未接入 CI**，需本地手动跑。
4. **遗留死代码/旧产物**：`GameApp.SmokeFrames`、`InputFrame.SetSimulatedKey/ClearSimulatedKeys`、`GameScene.VictoryEvent` 等兼容别名、`OnlineScene.OnlineServer` 未使用；`csharp/bin/`、`csharp/obj/` 下有旧工程名 `Joy.dll`/`JoyGame.dll` 构建产物；源码注释/字符串中仍有模板遗留的 `joy` 字样（不影响编译，实际 API 全是 `Sloth.*`）。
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
4. **确定性**：随机数用 `Lcg` 并跟随服务端下发的 `random_state`；接帧同步时保持 5 步顺序与校验和一致。
5. **联机不暂停**：暂停只在 `cfg.LocalPlayer && Transport != Client` 时暂停本地模拟，避免双端帧号发散。
6. **临时调试入口**：调试用 `PROXY2D_START_PLAY` / `PROXY2D_FORCE_GAME_RESULT` 环境变量，不要往 `GameApp.Initialize` 里写死临时 `Scenes.Push`。

---

## 6. 接手检查清单

- [ ] 阅读本文件 §2、§4，确认两仓工作区干净、gitlink 指向已推送的子仓提交
- [ ] 构建 `cmake --build build --config Debug --target project_proxy2d`（0 Warning / 0 Error）
- [ ] 跑三项冒烟：`--smoke 180`、`--net-smoke 1`、`PROXY2D_SETTINGS_SMOKE=1 --smoke 1`，确认 `[api.cs] PASS` / `[net-smoke] PASS` / `[settings-smoke] PASS`
- [ ] 子仓门禁：`node api/tools/gen_bindings.js --check`
- [ ] 若改动引擎：先在子仓提交推送，再更新主仓 gitlink；提交前两仓 `git diff --check`
