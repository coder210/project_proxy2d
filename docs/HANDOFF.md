# project_proxy2d 交接任务书

> 更新时间：2026-11-30
> 读者：接手的 AI / 开发者
> 参考模板：`E:\c++\joy_topdown_template`（**只读对照，不要修改**）
> 当前目标：完成 `VictoryScene`、`PlayScene` 玩法系统与帧同步网络，然后收尾。
> 阶段 A（PlayScene 骨架）已于 2026-11-30 完成并通过冒烟。

---

## 0. 一句话现状

`PlayScene` 骨架（阶段 A）已完成：固定步长循环、静态地图/相机、HUD、暂停菜单，Phase A 冒烟通过；实体玩法、帧同步网络接入与 `VictoryScene` 仍未完成。网络底层（协议 / 传输 / 状态指纹）已完成并跑通 WebSocket 回环自检；msgpack 已切到 Joy C++ 原生接口，不再由 C# 手写字节。下一步从 **VictoryScene（阶段 B）** 开始。

---

## 1. 仓库、构建与验证

### 1.1 目录

| 路径 | 说明 |
| --- | --- |
| `e:\c++\project_proxy2d` | 主仓（C++ 宿主 + C# 游戏） |
| `csharp/` | 全部 C# 代码，工程 `csharp/ProjectProxy2D.csproj` |
| `third_party/slothlite` | slothlite 引擎子模块（**有未提交改动，见 §3.5**） |
| `levels/levelN.tmj` | Tiled 地图，目前只有 1、6、7、8 |
| `assets/data/*.json` | 角色/武器/资源数据 |
| `build/Debug/project_proxy2d.exe` | 本地构建产物 |

### 1.2 构建

本机带代理环境变量会让离线 NuGet/网络检查变慢或失败，以下命令沿用之前的写法（`env -u` 可省，但省了可能报网络错误）：

```bash
cd /e/c++/project_proxy2d

# 1) C#（0 错误；仅 SplashScene 两条 CS0414 警告）
env -u http_proxy -u HTTP_PROXY -u https_proxy -u HTTPS_PROXY \
  dotnet build csharp/ProjectProxy2D.csproj -c Debug

# 2) 原生宿主（会把 C# 发布产物部署到 assets）
env -u http_proxy -u HTTP_PROXY -u https_proxy -u HTTPS_PROXY \
  cmake --build build --config Debug --target project_proxy2d
```

### 1.3 运行与基线输出

```bash
cd build/Debug

./project_proxy2d.exe                  # 正常启动：splash → main
./project_proxy2d.exe --smoke 60       # 无头自检（到主菜单为止）
./project_proxy2d.exe --net-smoke 20   # 网络底层自检（真实 WebSocket 回环）
```

当前基线（必须保持通过）：

```
[cs] [api.cs] PASS ticks=464 cache=0 live=2->3->2 destroyed=1 real=True opaque=True vec2=4,6 dot=11 r3d=... 
[cs] smoke finished: frames=60 exit=0
```

```
[cs] [net-smoke] PASS msgpack=ok proto=loading=True command=True c2s=True
     sum=22f16b98ad50f7500ed405e024ba013d
     loopback=port=32123 connected=True join=True command=True
[cs] smoke finished: frames=20 exit=0
```

> `--smoke` 固定 60 帧、`--net-smoke` 固定帧数，由 `clr_host.cpp` 控制；两者都走 `SDL_VIDEODRIVER` 默认/无头。`--net-smoke` 会设置环境变量 `PROXY2D_NET_SMOKE=1`，`GameEntry.Initialize` 见到它只跑网络自检、不进入游戏。

### 1.4 宿主可用参数（`clr_host.cpp`）

`--smoke N`、`--net-smoke N`、`--assembly <dll>`、`--mode <single|host|client|server>`、`--server-ip <ip>`、`--server-port <port>`。

后三个会转成环境变量 `PROXY2D_MODE` / `PROXY2D_SERVER_IP` / `PROXY2D_SERVER_PORT`。**注意：C# 侧目前还没有读取这三个变量**（见 §3.4）。

---

## 2. 当前完成度

### 2.1 场景

| 模板 | C# 文件 | 状态 |
| --- | --- | --- |
| `splash_scene` | `csharp/scenes/SplashScene.cs` | 完成 |
| `main_scene` | `csharp/scenes/MainScene.cs` | 完成（含 MenuComponent） |
| `settings_scene` | `csharp/scenes/SettingsScene.cs` | 完成 |
| `character_select_scene` | `csharp/scenes/CharacterSelectScene.cs` | 完成，定义 `GameModeKind`（Single=0/Host=1/Client=2/Server=3） |
| `level_select_scene` | `csharp/scenes/LevelSelectScene.cs` | 完成（保留了模板 `selected >= 6` 的拦截） |
| `loading_scene` | `csharp/scenes/LoadingScene.cs` | 完成，目标已改为 `PlayScene`（占位类已删除） |
| `online_scene` | `csharp/scenes/OnlineScene.cs` | 完成（LAN 房间列表 + 直连弹窗） |
| `game_scene` | `csharp/scenes/PlayScene.cs` | 阶段 A 骨架 + 暂停/操作层 + 玩家定点移动（分轴墙体碰撞）；完整玩法与网络待做 |
| `victory_scene` | **无** | **待做** |

场景基类与调度：`csharp/scenes/Scene.cs`、`SceneManager.cs`（`Push`/`Change`/`RequestTransition`/`SetPending`/`PostUserEvent`/`ProcessPending`）。

UI 组件：`csharp/components/MenuComponent.cs`、`PauseComponent.cs`、`TouchControls.cs`，输入状态 `csharp/input/GameplayInputState.cs`。`PlayScene` 按模板顺序路由：事件 = 暂停（模态优先）→ 键盘玩法 → 触屏控件；渲染 = HUD → 触屏控件 → 暂停；销毁 = 暂停 → 触屏。`TouchControls` 用 `Painter`/`InputFrame` 自绘命中与布局，贴图复用模板 `assets/sprites/ui/joystick_circle_pad_c.png` / `joystick_circle_nub_b.png` / `button_circle(_highlight).png`（8 向摇杆 + 右下攻击键），与键盘共用 `GameplayInputState.Mask` / `AimStickYawQ`。两层只在 `cfg.LocalPlayer` 时创建。

### 2.2 可直接复用的运行时设施

- `GameApp`（`csharp/scenes/GameApp.cs`，`internal sealed`）：`Window`、`R2d`、`Width`、`Height`、`SmokeFrames`、`Content`、`Input`、`Settings`、`Scenes`、`SelectedCharId`、`SelectedLevel`、`SelectedNickname`、`Mode`、`SetMode()`、`Frame`、`Fps`。`Initialize()` 加载内容与首个场景；`Update()` 每帧先 `ApplyAdaptivePresentation`，逻辑宽度变化时 `Scenes.Relayout()`，再 `Input.BeginFrame → Scenes.HandleEvent → ProcessUserEvents → Scenes.Update → Scenes.ProcessPending → Render`；`Shutdown()` 拆场景并关音频。
- `InputFrame`：`WindowX/Y`、`MouseX/Y`、`MouseLeft`、`MouseLeftDown`、`AnyKeyDown`、`GetKey(scancode)`、`GetKeyDown(scancode)`、`SetSimulatedKey/ClearSimulatedKeys`（冒烟用）。
- `Painter`：`Fill`、`Stroke`、`Line`、`Text`、`TextCenter`、`TextWidth`、`Sprite`。
- `Content`：`Load(r2d)`、`PlayerImage`、`EnemyImage`、`FontSmall/FontBig/FontTitle`、`PlayerW/H`、`EnemyW/H`、`HasCjkFont`。
- `Fixed`：Q32.32 定点（`One`、`FromFloat`、`ToFloat`、`Mul/Div/Sqrt`）。
- `Lcg`、`Xorshift32`、`SettingsStore`（`ServerIp` 默认 `192.168.2.28`、`ServerPort` 默认 `30000`）。
- `LanDiscovery`（`csharp/runtime/LanDiscovery.cs`）：UDP 30001 广播，`StartBeacon/SetBeaconPlayers/StopBeacon/Update`，协议与模板 `lan_discovery.h` 一致。

图片绘制可用：`Joy.R2d.Image.Create` + `Joy.R2d.Image.DrawRect` / `JoyR2dImageDrawExScalar`（全标量版，绕开 `jrect_t*` 未开放的问题）。中文文本用 `Joy.R2d.Text.Printx` 时 **len 必须是 UTF-8 字节数**（`Encoding.UTF8.GetByteCount`），传 `string.Length` 会截断中文。

### 2.3 网络底层（已完成，已编译）

新增目录 `csharp/net/`，已在 `ProjectProxy2D.csproj` 中通过 `net\**\*.cs` 纳入编译：

| 文件 | 内容 |
| --- | --- |
| `MsgPack.cs` | msgpack 编解码层：`MsgPackWriter`/`MsgPack.Parse` 走 IDL 生成的 `Joy.Codec.Msgpack.*`（33 条 codec API 已开放），二进制输入用 `byteArrayIn` 标注，输出经标量 byte accessor 拷贝；`int` 字段用 `pack_int`，`long` 字段用 `pack_int64`；解析失败返回 null |
| `Protocol.cs` | `protocol.h` 逐条移植：常量、`Entity/PlayerJoin/PlayerLeave/PlayerInput`、`PackC2S/PackWorld/PackS2CLoading/PackS2CCommand`、`UnpackC2S/UnpackWorld/UnpackLoading/UnpackCommand`、`HasDir/InputToDir/AimYawQuantize` |
| `NetPeer.cs` | `NetServer/NetClient`（`Update/Poll/Send/Broadcast/Offline/Dispose`）、`NetFactory.CreateServer/CreateClient`、`NetEvent/NetEventType/NetServerType/NetClientType` |
| `StateChecksum.cs` | `ChecksumEntry`、`ChecksumRecord`、`Compute`、`EntriesString`、`ServerInputFingerprint`、`ClientInputFingerprint` |
| `NetMode.cs` | `NetTransport`、`NetConfig`、`NetModeConfig.ForMode(int)`（照抄模板 `kModeConfigs`，索引与 `GameModeKind` 一致） |

msgpack 已统一走 joy IDL 生成链：`third_party/slothlite/src/jcodec.h` 的 `joy_codec_msgpack_*` 由 `api/tools/gen_bindings.js` 生成 thunk / vtable / C# 包装；旧的 `msgpack_bridge.cpp` 已删除，`clr_host.cpp` 不再注册 `Joy.MsgPack::*` internal calls。`D:\github\joy_topdown_template` 未改动。

自检：`csharp/smoke/NetSmokeCheck.cs`，覆盖 msgpack 往返、C++ 原生向量与 C# 协议字节一致性、协议三类消息往返、指纹已知向量、真实 WebSocket 回环。

**销毁语义坑（重要）**：joy 的 `create` 系句柄由 `joy_obj_register(..., dtor)` 注册，GC 终结时会自动析构。`NetServer/NetClient.Dispose()` 与 `MsgPackWriter.Dispose()` / `MsgPack.Parse()` 里先调对应的 `Joy.Net.*` / `Joy.Codec.Msgpack.*` 的 `Destroy`，再 `GC.SuppressFinalize(handle)`，避免 double free。改这块时务必保留这个顺序，并用 `--net-smoke` 验证（自检里会强制 GC）。

### 2.4 玩法数据

- `csharp/world/LevelMap.cs`（`ProjectProxy2D.World`，关卡数据）：模板 `map_def.h + spawn_def.h` 的移植。提供 `Width/Height/Grid/PlayerCell/EnemyCells/EnemyCount`、`At(x,y)`、`Collidable(x,y)`、`EnemyTotal(level)`、`EnemyDefs()`（含 `PatrolRadius/DetectRadius/AttackRadius`）、`PlayerSpawn(out x,out y)`、按关卡缓存。
- `csharp/config/`：`CharacterCatalog`、`WeaponCatalog`、`GameConfig`（模板常量集合）、`LevelCatalog`。

---

## 3. 未完成项与已知问题

### 3.1 PlayScene 骨架、层与最小移动已完成，完整玩法与网络未接

`csharp/scenes/PlayScene.cs` 已实现阶段 A（固定步长、静态地图/相机、HUD）；暂停菜单已从场景内联代码抽到 `csharp/components/PauseComponent.cs`，并新增 `TouchControls`（自绘八向摇杆 + 攻击键）与 `GameplayInputState`。玩家已能按模板 `movement_system` 做定点移动：0.8×0.8 格碰撞盒、速度取角色 `MoveSpeed`、斜向乘 `1/√2`、先 Y 后 X 分轴碰撞并贴齐墙格边。`LoadingScene` 已指向 `PlayScene`，占位类已删除。战斗/AI/刷怪等实体玩法系统与帧同步网络仍未接入（阶段 C/D）。

### 3.2 GameOverScene（通用结算场景）

已新建 `csharp/scenes/GameOverScene.cs`：白底、居中标题/摘要/提示、纸白按钮（`再战一局` / `重试本关` → LevelSelect（沿用当前模式），`回主菜单` → MainScene）。模板 `victory_scene.cpp` 只是胜利支路，本项目用 `GameResultKind`（Victory/Defeat/Timeout/Aborted）+ `GameResult` 统一承载成功/失败/超时/中断。PlayScene 在逻辑帧从同一份运行时状态判定（HP<=0 失败，当前敌人槽位清零胜利并延时 1.2s），经 `GameApp.PostGameResult` → `GameResultEvent` → `GameOverScene`；Dedicated Server 不切场景。冒烟可用 `PROXY2D_START_PLAY=1` + `PROXY2D_FORCE_GAME_RESULT=1|2|3|4` 直达结算页。

### 3.3 C# 侧没有 ECS（旧的 systems/components 底稿已删除）

早期未完成移植的 5 个 `csharp/components/*` 与 12 个 `csharp/systems/*` 底稿已在提交 `151f6dd` 删除（共 1768 行）。当前战斗核心是 `csharp/game/` 的 OOP 聚合根 `MatchState`（取代模板的 registry + 多 System 调度），`Protocol.Entity` 只是联机快照的线格式，不是 ECS 实体。

保留下来的 3 个文件已按职责重排，并全部纳入 `csharp/ProjectProxy2D.csproj` 编译：

- `csharp/world/LevelMap.cs` → `ProjectProxy2D.World`：tilemap → 格网/出生点
- `csharp/render/PlayerAnimator.cs`、`HeldWeaponRenderer.cs` → `ProjectProxy2D.Render`：纯渲染辅助

目录名不再使用 `systems/` / `components/`；它们是模板对照坐标，不代表 C# 侧存在 ECS。

### 3.4 模式参数还没接通

宿主会解析 `--mode/--server-ip/--server-port` 并写入 `PROXY2D_MODE/PROXY2D_SERVER_IP/PROXY2D_SERVER_PORT`，但 C# 没有任何地方读取。模板 `main.cpp` 的行为：

- `--mode=server` 启动后直接 `push(new GameScene)`（不进菜单）；
- 其它模式从主菜单 → Loading → GameScene。

接 PlayScene 时应同时处理：读取上述环境变量、设置 `GameApp.Mode`，Server 模式跳过菜单。

### 3.5 工作区状态（历史快照，2026-11-30）

以下清单记录的是当时的未提交成果，**不要回滚**；当前主仓与 joy 子模块工作区均已干净，改动已提交并推送。

- 主仓（未跟踪）：`csharp/net/`、`csharp/smoke/NetSmokeCheck.cs`、`csharp/scenes/{CharacterSelect,LevelSelect,Loading,Online}Scene.cs`、`csharp/runtime/LanDiscovery.cs`、`csharp/config/WeaponCatalog.cs`、`assets/sprites/characters/`
- 主仓（已改）：`csharp/ProjectProxy2D.csproj`、`csharp/runtime/{GameApp,InputFrame,GameEntry,SettingsStore}.cs`、`csharp/config/CharacterCatalog.cs`、`csharp/scenes/SettingsScene.cs`、`csharp/world/LevelMap.cs`
- joy 子模块（已改）：`src/jr2d.{c,h}`、`api/idl/joy.idl`、`api/generated/*`、`modules/cs/bindings/api/api_generated.c`、`modules/cs/scripts/Api.generated.cs`、`api/generated/coverage.md`
- 未跟踪的 `--verbose/` 目录来源不明，不要提交，可忽略/询问后再删。

建议接手第一步先提交或至少 `git stash` 备份，再开始新阶段。

---

## 4. 下一步工作（按顺序执行）

### 阶段 A：PlayScene 骨架（已完成 2026-11-30）

目标：把占位换成真实场景，能进关、看到地图、能暂停返回。**本阶段不接实体玩法**。

完成情况：上述 1~8 项均已实现；临时调试入口验证 `[play scene] start level=1 mode=Single`、渲染与 ESC 暂停分支无异常后已撤除；`--smoke 60`、`--net-smoke 20` 通过。

1. 新建 `csharp/scenes/PlayScene.cs`（`internal sealed class PlayScene : Scene`，`Name = "game"`）。
2. 固定步长循环：`Fixed`/`GameConfig.FixedTimestep = 1/20`，`accumulator += dt`，按固定步消费；另存 `renderDt` 给渲染。
3. 模式配置：`_cfg = NetModeConfig.ForMode((int)App.Mode)`；本阶段只用于日志与后续分支占位。
4. 地图与相机：用 `LevelMap.Load(App.SelectedLevel)` 画网格（16px/格），相机跟随玩家出生点（`PlayerSpawn`），先画静态地图。
5. HUD：右上角「剩余敌人 / 总数」、左上角 FPS/Frame（用 `App.Fps`、`App.Frame`）。
6. 暂停层：移植模板 `layers/pause_menu_layer`（继续/设置/返回主菜单/退出）；ESC 打开/关闭。模板为纯 button 层，可先在 PlayScene 内用 `Painter` + 命中检测实现，后续再抽 `components/PauseComponent.cs`。
7. 改 `LoadingScene`：`new PlayScene(App)` 替换占位，删除 `PlayScenePlaceholder`。
8. `GameApp.ProcessUserEvents` 增加 `VICTORY_EVENT` 路由（可先留空/日志）。

验收：
- `Loading → PlayScene` 打印 `[play scene] start level=N mode=...`；
- 画面出现地图与 HUD；ESC/返回键能暂停并回主菜单；
- `--smoke 60`、`--net-smoke 20` 仍通过。

### 阶段 B：GameOverScene（通用结算场景，已完成 2026-12-01）

1. 新建 `csharp/scenes/GameOverScene.cs`，按模板按钮布局（`150*s/LW, 275*s/LH, 160*s/LW, 50*s/LH`），白底、标题、摘要、提示、两个按钮。
2. 路由：`再战一局/重试本关` → `LevelSelectScene(App, _result.Mode)`；`回主菜单`/ESC → `MainScene`。
3. PlayScene 逻辑帧判定：本地玩家 HP<=0 失败；当前敌人槽位清零后延时 1.2s 胜利；结果经 `GameResultEvent` 由宿主路由，Dedicated Server 不切场景。
4. 验收：冒烟夹具直达 Victory/Defeat，检查日志与场景名；常规 `--smoke 60`、`--net-smoke 20` 无回归。

### 阶段 C：玩法系统移植

按模板依赖顺序，**每完成一组就编译 + 冒烟**，不要一次性全接：

1. 出生与刷怪：`map_spawn_system`、`spawn_enemy_system`、`enemy_maintain_system`
   - 现有 `LevelMap.EnemyDefs()` / `EnemyTotal()` 已提供数据。
2. 移动与碰撞：`movement_system`、`collision_system`、`separation_system`
3. 战斗：`player_shoot_system`、`melee_attack_system`、`bullet_system`、`knockback_system`、`player_death_system`
4. AI 与寻路：`ai_system`、`pathfinding_system`
5. 输入消费：`input_consume_input_system`、`input_consume_join_system`、`input_consume_leave_system`
6. 快照与清理：`snapshot_system`、`cleanup_system`

需要的组件（模板 `components/`）：`id`、`logic_position/rect/velocity`、`player`、`player_event_input`、`player_state_input`、`enemy`、`ai`、`action_state`、`health`、`bullet`、`knockback`、`pathfinding`、`net`、`net_session`、`global_state`、`game_runtime`、`connection`、`spawn_point`。

旧 `csharp/systems/` 与 `csharp/components/` 底稿已删除；当前实现是 `csharp/game/` 的 OOP 聚合根，保留的关卡数据与渲染辅助分别在 `csharp/world/`（`ProjectProxy2D.World`）与 `csharp/render/`（`ProjectProxy2D.Render`）。

### 阶段 D：帧同步网络接入

目标：Single / Host / Client / Server 四模式按模板跑通。

1. 联机实现已落在 `csharp/game/MatchSession.cs`；旧的 `csharp/systems/NetworkManager.cs` 已删除，不再维护。
2. 接线点（照 `game_scene.cpp`）：
   - 每渲染帧：`NetworkUpdate()`（服务端 `Update+Poll`，客户端 `Update+Poll`）；
   - 每逻辑 tick：`tick()` → 分配帧号、采集本地输入、打包命令、`InputForwarding()`；
   - 模拟前：`ConsumeCommandFrame()`（解包 → 写 NetComponent → 校验）；
   - 客户端跳过 `frame_id <= server_frameid`；落后追赶用模板 `GetTargetFrameId`。
3. 模式表用 `NetModeConfig.ForMode((int)App.Mode)`；Host/Server 调 `LanDiscovery.StartBeacon`。
4. 读取 `PROXY2D_MODE/SERVER_IP/SERVER_PORT`（§3.4），Server 模式直达 PlayScene。
5. 退出时按 `cfg.LogTag` 落盘 `checksum_log*.txt`（模板行为）。

验收：
- 双进程手测：`--mode host` + `--mode client --server-ip 127.0.0.1`，两端实体位置/数量一致，无 `[CHECKSUM] MISMATCH`；
- 后加入的客户端能收到 loading 快照并继续演算；
- `--net-smoke 20` 保持 PASS。

### 阶段 E：收尾

1. 旧 `csharp/systems/`、`csharp/components/` 底稿已删除；保留文件已迁到 `csharp/world/`、`csharp/render/` 且全部进编译。
2. CI（`.github/workflows/desktop.yml`）增加 `--net-smoke 20` 断言（`[net-smoke] PASS`）。
3. 更新本文件的状态。

---

## 5. 模板文件对照（PlayScene 相关）

| 模板 | 行数 | 用途 |
| --- | --- | --- |
| `scenes/game_scene.cpp` | 540 | 场景主体：初始化、事件、固定步、胜负、渲染 pass |
| `scenes/game_scene_common.cpp` | 253 | 权威初始化、玩家注入、输入/控制、校验记录 |
| `scenes/game_scene.h` | 77 | 字段与模式步骤 |
| `scenes/game_scene_common.h` | 77 | `GameModeKind`、`Transport`、`ModeConfig` 表 |
| `layers/gameplay_controls_layer.*` | — | 触屏/键盘操作层 |
| `layers/pause_menu_layer.*` | — | 暂停菜单 |
| `layers/debug_layer.*` | — | F1 调试 HUD |
| `network/network_manager.{h,cpp}` | 476 | 帧同步：建链、收包、输入收集、转发、校验 |
| `systems/`（19 个系统头） | — | AI/子弹/碰撞/寻路/刷怪/输入消费等 |
| `components/`（24 个） | — | 实体组件 |
| `scenes/victory_scene.cpp` | 128 | 结算页 |

---

## 6. 约定与坑

1. **临时调试入口**：过去调试新场景时会临时在 `GameApp.Initialize()` 里按环境变量直接 `Scenes.Push(new XxxScene(this))`，验证完**必须撤除**。
2. **中文字宽**：`Joy.R2d.Text.Printx` 的 `len` 是 UTF-8 字节数；居中用 `Joy.R2d.R2d.TextMeasureW` 或 `Painter.TextWidth`，不要用字符数估算（模板有 `jtext_measurex`）。
3. **图片**：用 `ImageDrawRect` / `JoyR2dImageDrawExScalar`（全标量），不要用 `jrect_t*` 版本。
4. **场景切换**：场景内用 `App.Scenes.RequestTransition(...)`（延迟到本帧事件结束），不要在 `Render` 里直接 `Change`。
5. **两仓检查**：提交前分别执行 `git diff --check`（主仓与 `third_party/slothlite`）。joy 的改动要先在子模块提交，再更新主仓 gitlink。
6. **不要删 `.codebuddy`**（工程数据，不是缓存）。
7. **新增 C++ 文件**需要重新 configure（CMake GLOB）；新增 `.cs` 只要在 csproj 的 glob 范围内即可。
8. **定点数**：玩法逻辑统一用 `long`（Q32.32），不要引入 float 参与跨端逻辑；渲染才转 float。
9. **确定性**：随机数用 `Lcg`/`Xorshift32` 并跟随服务端下发的 `random_state`（协议第 5 个字段）。
10. **联机不暂停**：暂停只在 `cfg.LocalPlayer && Transport != Client` 时暂停本地模拟；联机暂停会让双端帧号发散。

---

## 7. 接手检查清单

- [ ] 读本文件 §2、§3，确认工作区改动不要回滚
- [ ] 跑 `--smoke 60` 与 `--net-smoke 20`，确认基线 PASS
- [ ] 读模板 `scenes/game_scene.cpp`、`game_scene_common.h`、`network/network_manager.cpp`
- [x] 阶段 A 完成（PlayScene 骨架）；每阶段结束编译 + 冒烟 + 更新本文件
- [ ] 最后一次提交前做两仓 `git diff --check`
