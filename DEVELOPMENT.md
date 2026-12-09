# KingdomThreeIslands 开发文档

> 本项目为《王国：两位君主》（*Kingdom Two Crowns*）的 **BepInEx 6 (IL2CPP) + Harmony** Mod（`KingdomThreeIslands`），目标平台以 **Windows** 为主（开发期可在 Linux + Steam Proton 下调试验证）。

---

## 一、小步单点开发原则（强制执行）

为避免长上下文扫描、超时与额度异常消耗，后续所有功能迭代与 Bug 修复**严格采用“小步单点”模式**：

1. **单步单目标**：每次只推进一个独立子目标（例如仅修复一个字段绑定、或仅接入一个能力槽位），单次变更原则上控制在 **1~3 个文件**内。
2. **先精准定位，再派发实现**：
   - 修改前先由主会话从本地 Interop 签名摘要中精确检索所需类/方法签名（只提取目标类几十行），**禁止**让模型全量扫描整个 `BepInEx/interop/` 目录或上万行完整摘要。
3. **轻量模型分级协作（`carbon-codex`）**：
   - **主会话（Hydrogen）**：负责日常沟通、日志排查、精准提取少量签名、编译验收与 Git 提交。
   - **架构设计（Carbon）**：仅在新增跨模块机制时介入，输出精简接口与 Patch 落点。
   - **代码实施（Codex / `gpt-6.2-sol`）**：单点改动优先使用 `--effort low` 或 `medium`，禁止重型长循环扫描。
4. **每步必闭环**：每完成一个单点任务，立即执行：
   1. `dotnet build KingdomThreeIslands.csproj -c Release --no-restore`（0 Error）
   2. 静态规范检查（英文日志、中文注释、MVP 分层、无本机硬编码路径）
   3. 部署 DLL 到游戏 `BepInEx/plugins/` 做实机验证（按需）并提交 Git。

---

## 二、架构规范与代码目录

### 1. MVP 分层约束
- `src/Views/`：**纯 UI 布局与渲染**（IMGUI 绘制、颜色、排版），严禁包含任何游戏业务逻辑或直接引用游戏核心业务模型。
- `src/Models/`：**业务逻辑与状态计算**（三岛规则、血月周期、血量倍率、技能冷却、遥测数据聚合）。
- `src/Presenters/`：**交互与桥接层**（连接 `Models` 与 `Views`，处理快捷键开关、状态刷新）。
- `src/Patches/`：**Harmony 补丁薄层**（仅负责 Hook 游戏方法并转发给 `Models`，不堆砌复杂计算）。
- `src/Core/`：运行时宿主、IL2CPP 成员反射/探测工具（`InteropAccessor`）与服务容器。
- `src/Config/`：`BepInEx` 配置项定义（`ModConfig`）。

### 2. 编码与可移植性规则
- **日志**：统一使用**英文日志**（禁止中文日志）。
- **注释**：代码注释统一使用**中文**。
- **跨平台**：严禁出现 `/home/...`、Linux 路径分隔符硬编码或 Linux 原生库依赖，确保编译出的 `KingdomThreeIslands.dll` 可直接用于 Windows。
- **格式**：修改已有文件时保持原有代码格式，不做无关格式化。

### 3. 当前代码清单（Step 2.6 已完成编码）
- 工程与配置：`KingdomThreeIslands.csproj`、`Directory.Build.props`、`src/PluginInfo.cs`、`src/Plugin.cs`、`src/Config/ModConfig.cs`
- 核心底座：`src/Core/InteropAccessor.cs`、`src/Core/ModRuntimeHost.cs`、`src/Core/RuntimeServices.cs`
- 业务模型：`src/Models/CampaignIslandModel.cs`、`src/Models/BloodMoonModel.cs`、`src/Models/EnemyWavePoolModel.cs`、`src/Models/EnemyScalingModel.cs`、`src/Models/BerserkerModel.cs`、`src/Models/SteedPoolModel.cs`、`src/Models/RulerRosterModel.cs`、`src/Models/ArtifactRosterModel.cs`、`src/Models/AbilitySlotManager.cs`、`src/Models/HudTelemetryModel.cs`、`src/Models/HudStateDtos.cs`
- UI 与交互：`src/Presenters/HudPresenter.cs`、`src/Views/HudOverlayView.cs`
- Harmony 补丁：`src/Patches/CampaignPatches.cs`、`src/Patches/BloodMoonPatches.cs`、`src/Patches/EnemyWavePoolPatches.cs`、`src/Patches/EnemyHealthPatches.cs`、`src/Patches/BerserkerPatches.cs`、`src/Patches/SteedPoolPatches.cs`、`src/Patches/RulerPatches.cs`、`src/Patches/ArtifactPatches.cs`、`src/Patches/AbilityPatches.cs`

---

## 三、Milestone 2 小步单点迭代计划

> 原则：按顺序逐项实施，每完成一步即编译、验证、提交。

| 步骤 | 单点任务 | 核心范围 | 验收标准 |
| :--- | :--- | :--- | :--- |
| **Step 2.1** | 实机运行时校准 | 日历、经济、人口、坐骑、POI 与原生技能槽遥测适用于全地图。敌怪血量倍率和血月回写仅用于经典战役 | 核对 HUD 数值、经典战役的血月与敌怪血量，以及 DLC 的原版调度 |
| **Step 2.2** | 主城 0~7 级与解锁校验 | 主城升级上限、工坊与高级兵种屋门槛仅用于经典战役。HUD 在全地图读取科技进度 | 核对经典战役 4/5 级解锁、6→7 级升级及 DLC 原版门槛 |
| **Step 2.3** | 2 岛多坐骑集中投放 | 经典 1 岛限制为基础战马，经典 2 岛复用原版点位并补齐至 4 种特色坐骑。经典 3 岛及 DLC 沿用原版生成 | 核对经典 1/2/3 岛与 DLC 的坐骑点位及实际生成结果 |
| **Step 2.4** | 3 位君主能力与切换（Q 槽位） | 经典战役由 Miriam 开局，第 2、3 岛分别使用原版雕像解救 Gebel、Zangetsu，并通过原版商店支付金币切换。地块以 0.8× 收窄，Q 槽读取原生冷却 | 核对解救、金币扣除、读档、技能绑定，以及 DLC 原版君主与商店 |
| **Step 2.5** | 坐骑与神器能力接入（W / E 槽位） | 接入坐骑专属能力（W 槽位）与 3 种神器能力（E 槽位） | 代码已完成，待 Windows 实机验证 |
| **Step 2.6** | 狂战士强化与全怪物池梯度 | 完善北欧狂战士逻辑与 1/2/3 岛全怪物池刷怪梯度、拆门反扑血月联动 | 代码已完成，待 Windows 实机验证 |

---

## 四、编译、部署与调试速查

### 1. 编译（Release）
在仓库根目录执行：
```bash
dotnet build KingdomThreeIslands.csproj -c Release --no-restore
```
输出产物：`bin/Release/net6.0/KingdomThreeIslands.dll`（注意检查输出目录未混入游戏 DLL）。

### 2. 部署到游戏目录
将编译产物复制到游戏根目录下的 `BepInEx/plugins/`：
- **本机 Linux Steam 路径**：`~/.steam/steam/steamapps/common/Kingdom Two Crowns/BepInEx/plugins/KingdomThreeIslands.dll`
- **Windows Steam 通用路径**：`<SteamLibrary>\steamapps\common\Kingdom Two Crowns\BepInEx\plugins\KingdomThreeIslands.dll`

### 3. Linux 虚拟机调试启动选项（参考）
在 VMware 等无硬件加速环境下，Steam 启动选项可使用：
```text
WINEDLLOVERRIDES="winhttp=n,b" LIBGL_ALWAYS_SOFTWARE=1 PROTON_USE_WINED3D=1 %command% -force-d3d11
```
（注：纯 CPU 软渲染仅用于功能与日志验证，真实帧率请以物理机显卡或 Windows 实机为准。）

若软渲染卡顿，推荐使用 1280×720 窗口以降低像素填充负载。

```text
WINEDLLOVERRIDES="winhttp=n,b" LIBGL_ALWAYS_SOFTWARE=1 PROTON_USE_WINED3D=1 %command% -force-d3d11 -screen-fullscreen 0 -screen-width 1280 -screen-height 720
```

### 4. 日志排查
启动后优先检查 `BepInEx/LogOutput.log`，重点关注：
- `KingdomThreeIslands` 加载与 Harmony Patch 挂载是否成功；
- `InteropAccessor` 是否输出候选成员未命中的警告；
- 是否存在未捕获异常导致游戏逻辑中断。

---

## 五、开发日志：环境搭建与首次实机运行问题记录

> 实测日期：2026-12-08

### 1. 缺少 .NET SDK 与 BepInEx 6 (IL2CPP) 运行环境
- **现象**：初始环境找不到 `dotnet` 命令，游戏目录（`Kingdom Two Crowns/`）仅含原版文件，缺少 `BepInEx/core/`、`BepInEx/interop/`、`BepInEx/plugins/` 与 `BepInEx/LogOutput.log`。
- **根因**：开发环境尚未安装 .NET SDK，游戏目录尚未部署 BepInEx。
- **解决**：通过 `dotnet-install.sh` 将 .NET SDK `6.0.428` 和 `9.0.321` 安装到 `~/.dotnet`，并在 `~/.bashrc` 中将 `~/.dotnet` 加入 `PATH`。前者用于编译目标为 `net6.0` 的 Mod，后者用于编译 Cpp2IL 补丁源码。将 `BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793+dbc82f0` 安装至游戏根目录。

### 2. Unity 6000.3.8f1（IL2CPP Metadata v39）下 BepInEx 内置 Cpp2IL 空指针崩溃
- **现象**：首次启动游戏时生成 `interop` 失败（`Interop DLL count: 0`），IL2CPP Chainloader 无法加载插件。`BepInEx/LogOutput.log` 中的报错如下。

```text
Failed to process type AndroidManager+<_InitiateSignIn>d__21_Server (module Haglet-Assembly-CSharp-02.dll, declaring type ) ... NullReferenceException at LibCpp2IL.Metadata.Il2CppPropertyDefinition.get_RawPropertyType()
```

- **根因**：游戏升级至 Unity `6000.3.8f1`（Metadata v39）后，部分编译器生成的状态机类型包含缺少有效 getter 返回类型或 setter 参数的属性定义。`SamboyCoding/Cpp2IL` 的 `558ddd9` 提交缺少相应的空值防护（Issue #471）。
- **解决**：拉取 Cpp2IL 的 `558ddd9` 提交并应用社区空值检查补丁，为 `Il2CppPropertyDefinition.RawPropertyType` 增加空值检查，并在 `AsmResolverAssemblyPopulator` 中跳过空属性定义以及针对空 `AsmResolverProperty` 的自定义属性复制。使用 .NET 9.0 SDK 编译目标为 `net6.0` 的 `Cpp2IL.Core.dll` 与 `LibCpp2IL.dll`，备份 `BepInEx/core/` 中的原文件后替换。重新启动后成功生成 **139 个** `BepInEx/interop/*.dll`，包含 `Assembly-CSharp.dll` 等。

### 3. Linux + Proton 环境下 Steam 启动阻塞与直接调用 Proton 的问题
- **现象与原因**：
  - 脱离 Steam 包装器在后台直接调用 `proton waitforexitandrun` 时，出现 `SteamAPI [API loaded no]`，游戏无法正常完成运行。
  - 通过 Steam 启动时，`console_log.txt` 显示着色器缓存校验可能在 `CheckShaderDepotManifest` 阶段耗时 3 分多钟。此时 Steam 尚未启动 `iscriptevaluator.exe` 和游戏进程，界面看起来像是无响应。
  - 从命令行触发启动时，在旧游戏进程刚退出的情况下，实测 `steam steam://rungameid/701160` 比 `steam -applaunch 701160` 更可靠。
- **建议**：Linux 虚拟机或软件渲染环境继续使用本节下方的 Steam 启动参数。点击启动后若迟迟未弹窗，先检查 `~/.steam/steam/logs/console_log.txt` 是否停留在 `CheckShaderDepotManifest`，必要时可在 Steam 设置中关闭着色器预缓存以缩短等待。

```text
WINEDLLOVERRIDES="winhttp=n,b" LIBGL_ALWAYS_SOFTWARE=1 PROTON_USE_WINED3D=1 %command% -force-d3d11
```

### 4. 首次编译与实机加载验证（Milestone 1 基线闭环）
- **编译结果**：执行 `dotnet build KingdomThreeIslands.csproj -c Release` 编译通过（0 Error），产物为 `bin/Release/net6.0/KingdomThreeIslands.dll`。
- **实机加载结果**：将产物部署至 `BepInEx/plugins/KingdomThreeIslands.dll` 后，通过 Steam 启动游戏，`BepInEx/LogOutput.log` 正常输出以下日志。

```text
Loading [KingdomThreeIslands 0.1.0]
Registered mono type KingdomThreeIslands.Core.ModRuntimeHost in il2cpp domain
KingdomThreeIslands runtime initialized.
Chainloader startup complete
```

- The initial run verified game startup and mod loading. Section 6 records the follow-up member binding calibration.

### 5. D3D11 error `80004005` after removing `LIBGL_ALWAYS_SOFTWARE=1`

- With VMware SVGA 3D at Feature Level 11.1, Proton and WineD3D running with `-force-d3d11` logged `d3d11: failed to create device and context (80004005)` and `InitializeEngineGraphics failed` in `Player.log` after `LIBGL_ALWAYS_SOFTWARE=1` was removed.
- This VMware Linux VM requires `LIBGL_ALWAYS_SOFTWARE=1`. Use the 1280×720 windowed launch options in Section 4 to reduce pixel fill load and mitigate stutter during software rendering.

### 6. Step 2.1 runtime member binding calibration (Neon diagnosis and Codex fixes)

Neon traced eight HarmonyX warnings in the initial `BepInEx/LogOutput.log` to member lookup assumptions. IL2CPP Interop exposes native fields as CLR properties, and the mount's rider is exposed as `Steed.Rider`.

- `InteropAccessor` resolves properties first and caches missing members silently. `SameNativeObject` compares native identities, and `GetNativeTypeName` reads the IL2CPP class name.
- `EnemyHealthPatches` scales the initial and current hit points through the generated `Damageable` properties.
- `BloodMoonPatches` reads the day and season from `Director`, writes back to `EnemyManager`, and hooks `Portal.HandleOnDeath` and `EnemyManager.PortalDestroyed`.
- `CampaignPatches` synchronizes `CampaignSaveData.current` and `CurrentLand` after save application and clears the enemy scaling cache on island changes.
- `AbilityPatches` binds `RulerAbility` and `SteedAbility` through IL2CPP casts and typed properties.
- `HudTelemetryModel` synchronizes save data on entry, reads typed economy and stamina properties, and collects population and non-portal points of interest in one `MonoBehaviour` pass.
- `AbilitySlotManager` and `CampaignIslandModel` compare native object identities when clearing a slot or synchronizing a save.

The Release build passed with `0 Error(s)`. Deployment and final in-game verification with a loaded campaign save are pending.

### 7. Step 2.1 additional fix: HudOverlayView.Draw Method unstripping failed

- After loading an existing save, all HarmonyX field warnings were gone, but every `OnGUI` frame threw `System.NotSupportedException: Method unstripping failed` in `HudOverlayView.Draw`.
- Unity 6000.3.8f1 IL2CPP stripped `GUIStyle.set_richText` and `GUI.DrawTexture`. Both methods lack a native `NativeMethodInfoPtr`.
- The fix removes `richText = false` and `_whiteTexture`. It draws the panel background and cooldown bars with `GUI.Box(Rect, string)`, which has a `NATIVE_PTR`, and `GUI.backgroundColor`. Redeployment and in-game verification are pending.

### 8. Step 2.2: Castle 0~7 progression and Stone/Wood tech gating

- `CampaignSaveData.FurthestUnlockedTech` 提供跨岛共享的科技时代。主城等级在切岛或换档时重置，并从当前主城重新读取。
- `Castle.noWorkshop` 控制原生投石车工坊，补丁在初始化后、追平等级前后及建筑重新入队前同步。第一岛及木器时代封顶 4 级，其他岛的 5 级主城在解锁石器科技后开放石器商店，6→7 级要求铁器科技。
- `PayableUpgrade.IsLocked` 与 `CanPay` 对主城自身的升级执行上限，并通过原生科技需求标记提供锁定提示。`ShopPlanner` 同时校验高级商店入队、落地和最低科技要求。`Castle.optionalShopType` 是不分左右的店铺类型，通过 `PayableSidedShop.GetSidedShopType` 匹配原生左右槽位。
- 长矛手遥测识别原生 `Pikeman` 类名。HUD 在 420×152 面板内展示主城等级和科技时代。
- `dotnet build KingdomThreeIslands.csproj -c Release --no-restore` 通过，结果为 `0 Error(s)`，有 1 条基线 `MSB3246` 警告。实机验证 pending，覆盖 4 级银行家与工坊门禁、5 级高级兵种屋、6→7 级升级、旧存档建筑队列及 HUD 排版。

### 9. Step 2.3: Island 2 multi-steed concentration pool

- Interop 的全局 `SteedType` 枚举将麋鹿、狮鹫、火蜥蜴、独角兽和战熊分别映射为 `Stag` (5)、`P1Griffin` (1)、`Lizard` (2)、`Unicorn` (6) 和 `Bear` (0)。双人镜像共用一个特色坐骑名额，例如 `P2Stag` 归入 `Stag`，`P2Griffin` 归入 `P1Griffin`。
- `LevelLayout.Generate(LevelConfig)` 完成后优先通过生态配置识别岛屿，必要时从活动存档同步。1 岛在原坐标替换特色坐骑地块并清除共享池标记，`SteedSpawn.SpawnSteed(Steed)` 以已加载的基础战马预制体兜底。3 岛沿用原版生成。
- 2 岛保留原有特色坐骑，优先使用普通马的原坐标补齐。额外地块调用 `LevelLayout.AddBlock`，以 `Il2CppSystem.Nullable<LevelBlockSide>` 指定侧向并复用原版点位和间距约束。左右交替尝试，当前侧没有新增地块时改试另一侧。生态候选或可用空间不足时，日志记录最终特色坐骑清单。
- `dotnet build KingdomThreeIslands.csproj -c Release --no-restore` 通过，结果为 `0 Error(s)`，有 1 条基线 `MSB3246` 警告。1/2/3 岛实机跑图验收均为 pending。

### 10. Framerate optimization: eliminate MonoBehaviour scene scans and add tiered telemetry caching

- 基于 17:08 实机 `LogOutput.log`、`Player.log` 与 `HudTelemetryModel` 排查，卡顿来自旧 DLL 每帧 `OnGUI` 异常刷屏、全场景 `FindObjectsOfType<MonoBehaviour>()` 的 4Hz 反射遍历，以及 VMware `LIBGL_ALWAYS_SOFTWARE=1` CPU 软渲染。
- 本次优化使用强类型 `FindObjectsOfType<T>()` 替代全量 `MonoBehaviour` 扫描，在主菜单和隐藏 HUD 状态短路，并加入基础 0.5s、慢周期 1.5s 分频与场景对象缓存，同时修复 `Worker` 工匠统计。
- 外部虚拟机软渲染可关闭游戏内垂直同步 VSync、调低画质，并使用 `1280×720` 或更小窗口（如 `960×540`）降低负载。该建议尚待下次实机运行对比验证。

### 11. ShopPlanner Nullable<Side> signature fix and Chinese HUD localization

- 实机 17:50 的 `LogOutput.log` 显示，`ShopPlanner.QueueNewShopForPlacement` 和 `ShopPlanner.AttemptPlaceShop` 的第 2 个参数实际为 `Il2CppSystem.Nullable<Side>`。补丁声明使用 `Side`，Harmony 无法匹配目标方法，导致 `Plugin.Load()` 中止。两个补丁均已改用实际参数类型。
- HUD 主面板的日历、季节、血月倒计时与警告、经济、人口、坐骑耐力与状态、主城和科技时代均已中文化。技能槽显示中文槽位名、状态和冷却单位，左右 POI 显示中文名称和距离单位。左侧 POI 移至主面板下方，避免遮挡面板文案。
- HUD 沿用 `GUI.skin.label` 创建标签样式，避免调用缺少 `NATIVE_PTR` 的 `Font` 接口。
- `dotnet build KingdomThreeIslands.csproj -c Release --no-restore` 编译通过，结果为 `0 Error(s)`，有 1 条基线 `MSB3246` 警告。待实机重启并加载存档，复验插件加载和 HUD 显示。

### 12. HUD visibility deadlock fix and spike elimination

- 18:56 实机截图显示进档后 HUD 和技能槽均未出现。`ResolvePlayer` 和 `ResolveDirector` 依赖由黎明回调 `HandleOnDayStart` 建立的局内标记，导致 HUD 在黎明前无法自行确认局内状态。`!director.playing` 门禁也会阻断绘制，技能槽的进度公式则把就绪状态画成空条。卡顿热点包括付费升级检查频繁调用 `FindObjectsOfType<Castle>()`，以及传送门、人口和 POI 扫描集中在同一帧。
- `RuntimeServices.cs` 记录局内状态和场景句柄。`BloodMoonPatches.cs` 在黎明回调标记当前场景，`CampaignPatches.cs` 在存档应用后也标记场景，并按场景缓存主城。付费升级检查使用缓存，当前场景缺少缓存时只查询升级组件的父级主城。
- `HudTelemetryModel.cs` 根据活跃玩家及场景标记、Director 或存档状态判定是否进入局内，玩家和 Director 缺失时按 1 秒间隔重试。遥测默认每 0.5 秒刷新，传送门、人口、POI 与缺失单例分别以 2、2.5、6 和 4 秒为刷新间隔，分帧执行到期扫描。POI 快周期只计算缓存目标的距离和方向，技能快照每 0.1 秒刷新。局内等待及进入诊断在每个场景各输出至多一次。
- `AbilitySlotManager.cs` 按固定 Q/W/E 顺序填充快照。`HudOverlayView.cs` 过滤 Layout 和输入事件，按就绪进度填充已装备槽，字体回退使用已加载且能显示中文的字体。`HudPresenter.cs` 将样式失败及首次绘制诊断送入插件日志。
- Release 编译通过，结果为 `0 Error(s)`，有 1 条基线 `MSB3246` 警告。静态校验覆盖日志调用、场景扫描、硬编码路径和差异。待实机重新进档核验 HUD、技能槽、帧时间及 `LogOutput.log`。

### 13. Step 2.4: Three switchable rulers and Q-slot cooldown integration

- Miriam、Gebel、Zangetsu 分别在到达第 1、2、3 岛时解锁。同一存档返航时保留最高岛屿进度。F8 在已解锁君主间循环，切换前结束可取消的原生技能并同步一号玩家外观。
- Q 默认可用，通过原生角色能力触发或取消技能。模型重建、神龛交易及能力初始化后重新绑定 Q 槽，跨生态读档保留受管理君主的外观。W/E 输入继续由实验开关控制。
- 生态缺少原生能力时，Miriam 短暂减速附近敌怪，Gebel 短暂提速，Zangetsu 触发瞬发冷却。三者降级冷却分别为 15、18、25 秒。HUD 使用 `Time.time` 计算技能状态，按键成功触发后当帧刷新。
- `dotnet build KingdomThreeIslands.csproj -c Release --no-restore` 编译通过，结果为 `0 Error(s)`，有 1 条基线 `MSB3246` 警告。三岛解锁及返航、F8 切换、Q 触发与取消、跨生态外观与降级效果、HUD 冷却显示的实机验证为 pending。

### 14. Classic-only rule isolation and vanilla ruler statue injection

- 以当前橡木桦木生态识别经典战役。三岛索引、主城升级与商店门槛、坐骑调整、血月调度和敌怪血量倍率仅用于经典战役。全地图继续采集日历、经济、人口、坐骑、POI 和原生技能冷却，DLC 的 HUD 使用存档岛屿索引。
- 经典战役只初始化 Miriam 的解锁与开局外观。第 2 岛通过原版雕像解救 Gebel，第 3 岛解救 Zangetsu。金币商店保留三位君主的原版付费切换，进度由原版存档保存。此步骤替代第 13 节记录的 F8 循环、按到岛进度解锁和模拟技能。
- 从 Dead Lands 岛屿配置对应地块、生态专属预制体或已载入的项目资源查找原版对象。克隆保存于场景间保留的停用容器，缩放和占地目标均为 0.8×，地块宽度取整且至少为 2。解救雕像优先右侧，金币商店优先左侧。使用原版 `LevelLayout.AddBlock` 放置并在首选侧失败时尝试另一侧。
- 配置中的生态覆盖仅应用于经典战役的加载请求。DLC 沿用原版君主外观、交易、地图与游戏规则。
- 实机验收待核对经典第 2、3 岛的放置与返航读档、原版解救状态、金币扣除、Q 槽冷却和 DLC 的原版行为。

### 15. Step 2.5 坐骑 W 槽与经典神器 E 槽

- 完成坐骑 W 槽中文映射、自动技能防触发、换马与下马残留清理，以及经典三神器 E 槽的 `0.8x` 原版地块克隆注入、独立宿主共存、真实冷却和取消同步。奖励、商店、读档和跨岛流程均回写神器进度模型，HUD 补充力量之石与神器 POI。
- `dotnet build KingdomThreeIslands.csproj -c Release --no-restore` 编译自检通过，结果为 `0 Error(s)`，仅有既有 `MSB3246` 警告。游戏内 Windows 实机验证待完成。

### 16. Step 2.6 三岛怪物池与狂战士

- 经典三岛按岛屿、天数和波次调整全怪物池梯度，并共享当夜双侧的巨人等精英配额。原版同日拆门反扑在实际调度时消费待触发标记，防止次日重复反扑。
- 第 2、3 岛解锁石头科技并升至 5 级主城后，原版商店规划器在有空位时放置狂战士药水屋。空闲工匠饮用购得的药水，转职为双斧狂战士。
- 狂战士贤者的 0.8× 地块优先投放第 2 岛，第 3 岛为符合条件的旧档补位。贤者可将 4 级石塔改造为狂战士塔，原版支付每次扣 4 金币，库存由原版火塔存档保存。双斧狂战士认领并饮用强化药水后晋升为巨斧形态。
- 巨斧狂战士首次遭受致命重击时恢复双斧形态并获得 0.6 秒伤害保护。双斧狂战士遭受致命重击时走原版平民退役流程，缺少原版生成时原位补生。巨斧数按战役起始时间、生态和岛屿独立存储，新一代清零。
- Release 编译自检通过，结果为 `0 Error(s)`，仅有既有 `MSB3246` 警告。源码路径、日志语言和两组 Harmony 补丁的经典战役守卫通过静态检查。使用临时替身运行的模型断言覆盖药水认领、升降级、保护窗和进度恢复。药水屋放置、贤者改造、支付、受击退役、跨岛读档及 DLC 回归均待 Windows 游戏内验证。

### 17. Windows 首启补丁与经典战役君主 Q 槽

- **首启崩溃**。Metadata v39 中不完整的属性定义触发了 build 793 内置 Cpp2IL 的空引用。将已验证的 `Cpp2IL.Core.dll` 与 `LibCpp2IL.dll` 成对打包到仓库，并附适用版本及覆盖步骤。 [运行时补丁说明](dist/bepinex-core-patch/README.md)
- **Miriam 开局缺 Q**。经典生态缺少 Dead Lands 君主骑手并回退皮肤。原生技能挂在坐骑下，原绑定只查玩家子层级，首帧失败后也未重试。现按坐骑补齐三位原生骑手，保留经典生态下的对应皮肤，沿骑手和坐骑解析能力及玩家。Q 槽绑定成功后才标记完成，失败时等待 0.5 秒重试，换马时重新检查，并同步独立的神器 E 槽。
- **`RulerAbility.Start` 告警**。原挂钩查询了基类缺失的方法。现挂接基类实际存在的 `Awake`、`OnEnable`、`OnDisable`，以及 Miriam、Zangetsu 和 Alfred 子类的 `Start`。
- 三项修复均待使用本轮产物在 Windows 实机复验。 [Windows 实机问题记录](WINDOWS_RUNTIME_REPORT.md)

### 18. Windows 本地双人、君主与神器特效、分屏 HUD

1. **切换状态机。** 从 `Game.P2StateChanged` 追到 `OnP2JoinLeave`，确定经典合成神器宿主因缺少北欧网络和视觉引用会中断回调。按宿主名隔离该回调，普通遥测在无神器时跳过宿主创建，发奖、付费或读档有装备时按需创建。所有能力、坐骑和神器重绑避开双人切换窗口。插件异常由相应 Harmony 边界处理，英文告警按键去重。
2. **玩家身份与重绑。** `SetupAsPlayer(id)` 登记 P1/P2，场景、活跃状态或身份变化使缓存失效。无缓存时以本地权限及较早实例优先，修正 P2 刚生成时 ID 默认为 0 且实例编号更小造成的误选。切换 Finalizer 恢复过渡标志、更新分屏状态并通知遥测重绑。P2 换马沿用原版坐骑与模型流程。
3. **骑手生命周期。** 先在失活模板容器克隆骑手并停用，再挂到 P1 坐骑，补齐后才调用 `SetupPlayerModel`。入场与换马共用激活前的引用准备，预写能力所属玩家和 Gebel 的坐骑。修复过期的活动骑手、动画和火把引用，完成 `ResetAnimRefs` 与 Q 槽绑定。君主重绑用 `try/finally` 处理重入锁。
4. **运行时 VFX 池。** 确认经典生态缺少跨生态 prefab 对应的池。只在经典运行时查池和建池，主动预热 Miriam 冰柱、Thor 雷击、Heimdal 和 Hel 粒子及幽灵、换君主和换神器的雕像效果。七参数 `Pool.SpawnGO` 为缺池对象开放按需建池，管理器未就绪时容许原版实例化。该路径同时覆盖碎冰、Gebel 蝙蝠烟雾和 Zangetsu 战吼粒子。
5. **E 槽动画事件。** 独立神器宿主原本收不到当前骑手动画器上的 Unity 动画事件。在动画器上注入 `ArtifactAnimEventBridge`，跟踪经典宿主当次激活及其装备，实际事件优先消费。帧末补发尚在等待的原版事件，保留即时施法、引导和冷却，切换骑手、装备或双人状态时丢弃旧事件。经典同帧 Q/E 输入由成功触发的 Q 优先。
6. **分屏 HUD。** 遥测统一复用 P1 解析，场景未变化且 P1 瞬态失活时保留有效快照。过渡完成后使绑定检查立即到期。两类 HUD 快照都携带分屏状态，上半屏左上安排完整主面板，底左安排 Q/W/E，左右 POI 用独立行号排布。F6 控制全部 HUD，F7 独立控制 POI。窗口狭窄或矮小时继续缩放，单人沿用原坐标。
7. **验证。** Release 编译结果为 `0 Error(s)`，有 1 条既有 `MSB3246`。发布 DLL 与 Release DLL 逐字节一致。Windows 双人、实际特效及 DLC 回归按第六节第 4 条验收，当前待实机复验。 [问题分析与复验记录](WINDOWS_RUNTIME_REPORT.md)

### 19. 合作复验修复与 F10 无限资源

1. **定位商店跳板。** 将 Windows 的 `System.Buffer.Memmove` 栈与 Interop 签名对照，定位到 Windows x64 将空 `Nullable<Side>` 按值传入时使用零值，托管跳板却按引用解读。删除两处相关 Harmony 目标。药水屋调用改传显式构造的空包装器。沿用商店科技和主城工坊门禁，在主城追级及建筑重排之后、规划器处理边境及读档之前倒序剔除不满足石器门禁的 `shopType`，保留队列其余项目和顺序。
2. **恢复君主冷却。** 在经典君主 `OnEnable` 及常态能力检查中分别检查到期与到期后 1.5 秒。跳过神器和仍可取消的形态。停止冷却协程、清理指示器、复位原生冷却完成状态，Miriam 的控制器仍为临时覆盖时恢复角色及火把动画。每种君主首次恢复输出 `Ruler cooldown recovered`。
3. **恢复插件 Q 绑定。** 遥测按活跃组件检查 Q 槽，经典最多每 0.5 秒尝试补绑；DLC 从 P1 当前原版骑手寻找活跃的角色能力。Presenter 在真实 Q 按键被阻断时读取状态，无论 HUD 是否显示。将冷却剩余时间的是否到期用作去重条件，日志仍保留具体秒数，最短输出间隔为 3 秒。
4. **隔离分屏君主。** 用玩家 ID、活跃状态及本地玩家缓存识别 P2。共用经典骑手和能力初始化，先在失活容器中克隆，补齐后再激活。经典 P2 需要默认外观时使用索引 1 保存 Miriam，原生输入由 `UpdateControllerInput()` 绑定。双人过渡结束、换马和模型重建后校验骑手及能力；交易前捕获付费玩家供交易后重绑。P1 独占插件 Q/W/E 和 `campaign.Rulers` 同步，P2 运行独立的原生能力与冷却恢复。
5. **加固 HUD 显示。** 同场景有存档时保留游戏态标记，将 `InPlayableStateOrMenu` 作为补充判据。隐藏时保留历史完整快照，重显后强制采集日历、世界、人口、经济、技能及启用的 POI。分屏复用标签样式，在 `finally` 中归还其字号与 IMGUI 全局状态。按状态变化记录游戏态及分屏日志，按键时记录 F6 开关，首次绘制分屏时记录视口数据。
6. **实现 F10 调试开关。** Presenter 持有默认关闭的会话状态，按键立即触发遥测同步并记录英文日志。编译确认 `Wallet.InfiniteMoney` 是静态属性。有效开关仅用于经典存档，余额按 P1 和活跃 P2 的独立钱包补齐，跳过双人切换窗口。容量缺省取 32，钻石目标为 4 至 12，金币目标为 8 至 16，并按总余额预留两个容量单位。高于目标的原余额不做覆盖，关闭时只清除无限消费标志。重新进入经典或切岛时自动同步，经济行显示 `[F10无限资源]`。
7. **验证。** Release 构建为 `0 Error(s)`，只有既有的 `MSB3246`，发布 DLL 与 Release DLL 逐字节一致。Windows 实机验收沿用第六节第 4 条，详细步骤见复验记录。 [本地合作复验](WINDOWS_RUNTIME_REPORT.md#本地合作复验2026-12-09-续)

### 20. 经典缺块补放、君主重绑与分屏 P2 统计

1. **统一缺块注入。** `ClassicBlockInjector` 追踪生成期的加性模板场景，按四级来源解析原版模板，以隐藏克隆保存。经典三岛经原版布局放置、放宽距离和空隙兜底加入相应建筑。旧档检查已存在的建筑及解锁状态，按安全坐标补放。只有模板缺失时才发起加性场景加载，由宿主逐帧推进并卸载临时场景。
2. **分步重绑君主。** 激活骑手前准备能力、玩家及动画引用。模型、视觉、火把和输入各自捕获异常，P1 Q 槽核对绑定所有者，P2 的失败重绑和输入补调以 0.5 秒节流。
3. **采集独立 P2 HUD。** 分屏捕获 P2 钱包、耐力和活跃技能组件，冷却与 P1 同步以 10 Hz 刷新。面板在下半屏左上，沿用 P1 的技能进度条配色。F6 同步显隐，F7 仅控制 POI。此遥测覆盖经典与 DLC。
4. **验证。** Release 构建为 `0 Error(s)`，仅有既有的 `MSB3246`。发布 DLL 与 Release DLL 逐字节一致。Windows 实机复验待执行。 [本轮 Windows 复验记录](WINDOWS_RUNTIME_REPORT.md#解决与修复记录2026-12-09)

---

## 六、Windows 端实机验证与 AI 接手指引

### 1. 产物与部署方式

- 本轮预编译插件在 `dist/KingdomThreeIslands.dll`，本地 Release 构建输出在 `bin/Release/net6.0/KingdomThreeIslands.dll`。进行 Windows 实机验证时，将插件 DLL 复制到 `<GameDir>\BepInEx\plugins\KingdomThreeIslands.dll`，然后通过 Steam 启动游戏。
- 如需在 Windows 本机重编，从仓库根目录执行以下命令。

```powershell
dotnet build KingdomThreeIslands.csproj -c Release -p:GameDir="<SteamLibrary>\steamapps\common\Kingdom Two Crowns"
```

### 2. Windows 环境前置注意（Unity 6000.3.8f1 / Metadata v39）

- 安装 BepInEx `6.0.0-be.793+dbc82f0`（Unity.IL2CPP win-x64）。
- 关闭游戏并备份原 DLL。从仓库 `dist/bepinex-core-patch/` 直接复制预编译的 `Cpp2IL.Core.dll` 和 `LibCpp2IL.dll`，成对覆盖 `<GameDir>\BepInEx\core\` 中的同名文件，再通过 Steam 启动游戏。补丁适用于 Unity `6000.3.8f1` / IL2CPP Metadata v39。 [运行时补丁说明](dist/bepinex-core-patch/README.md)

### 3. 当前版本功能边界（Step 2.1 ~ Step 2.6 已完成编码）

- **全地图/全 DLC 通用**：中文 HUD 显示日历、季节、经济、7 类人口、坐骑耐力、主城等级与科技和 POI 标记，并显示原生 `Q`/`W`/`E` 技能槽冷却。`F6` 开关 HUD，`F7` 开关 POI，键盘热键不影响手柄操作。
- HUD 语言可在 `[Localization] Language` 选择 `Auto`、`SimplifiedChinese` 或 `English`；语言 JSON 随插件 DLL 放在 `Localization/Languages/`。`Auto` 按系统语言选择中英文。
- **仅限经典战役（Classic / Oak & Birch）修改玩法与地图**：主城 0~7 级与科技门禁、第 2 岛多坐骑集中投放、三岛怪物池梯度、血月周期与拆门反扑、第 3 岛敌怪血量倍率、3 位君主的原版雕像解锁与金币切换、经典神器，以及狂战士药水屋、贤者和狂战士塔。已禁用 `F8` 免费切换君主。**所有 DLC 100% 保持原版玩法与地图生成不变。**

### 4. Windows 端实机验收清单

逐项验证并回写结果。遇到问题时记录战役、岛屿、复现步骤和相关日志。

- **日志校验（`BepInEx\LogOutput.log`）**：确认输出 `KingdomThreeIslands runtime initialized.`、`HUD entered gameplay`、`HUD first draw`，且 Harmony 查找失败告警为 **0 条**，`Method unstripping failed` 异常为 **0 条**。
- **HUD 与文字**：确认中文无底边裁切或方块乱码。难民营按营地聚合显示，避免单个难民的标记刷屏。
- **本地双人防卡死**。分别从经典第 1 岛无神器档、经典第 2 或第 3 岛已装备神器档、Dead Lands 和 Norse Lands 进档。依次加入 P2、用 P2 移动和换马、离开并再次加入。确认分屏及暂停流程完成，P1 的 Q/W/E 和外观保持归属，P2 外观、坐骑和原版技能正常。日志无 `NullReferenceException`、`OnP2JoinLeave` 或 `P2StateChanged` 异常。
- **双人 F6/F7**。确认日历、岛屿、季节、血月、经济、人口、耐力、主城科技、Q/W/E 与左右 POI 全部显示在 P1 上半屏安全区。缩小窗口检查 POI 两列、主面板与技能槽无重叠或跨分割线。F6 整套隐藏和重显，F7 独立开关 POI，退出双人回到原单人布局。加载双人存档时也应识别分屏。
- **本轮合作复验**。确认进档和边境更新无 `Buffer.Memmove` 或商店互操作异常，经典 4 级到 5 级主城门禁正确。用 Miriam 和 Gebel 分别跨昼夜、疾跑、换马及双人切换连续施放至少 10 次，按 Q 受阻时核对 `Ability Q blocked`。P2 用原生按键或手柄施放，付费换君主后重试，确认 P1 Q/W/E 归属。F6 重显时核对完整经济与人口统计和 `HUD toggled`，首次分屏绘制核对 `HUD splitscreen first draw`。
- **经典三岛缺块及旧档补放**。新档航行至第 2、3 岛，逐岛核对神器、力量之石和换君主神龛，以及第 2、3 岛解救雕像和有资格时的火贤者屋。分别载入缺块的第 1、2 岛旧档，检查安全间距、交互、保存后重读防重及已解锁内容，核对 `[ClassicBlockInjector]` 的 `Generate`、`Backfill`、来源和坐标。
- **经典君主重绑**。进岛、换马、切君主和 P2 离开重加后分别施放技能。校验 P1 Q/W/E 的实际效果和 P2 原生输入，遇到降级时记录 `Player.RebindClassicRuler.<step>` 和异常消息。
- **分屏 P2 独立 HUD**。经典及至少一个 DLC 分屏中分别拾取和消费货币、奔跑耗耐力并施放 P2 君主与坐骑技能。核对两位玩家统计各自更新、P2 面板和技能条位于下半屏、短窄窗口内边界安全、F6 同步显隐、F7 独立控制 POI，退出分屏后 P2 面板消失。
- **经典 F10 调试开关**。默认关闭，可在 `[Debug] InfiniteResourcesKey` 改键。单人和双人均测试金币与钻石补齐、近满钱袋、HUD 隐藏、P2 重新加入和造船去第 2 岛。确认经济行显示 `[F10无限资源]`，再次按键后恢复扣费。从开启状态切到 DLC，确认原版钱包行为。
- **Q 槽实际 VFX**。第 1 岛 Miriam 挥鞭后连续生成冰柱，有碎冰且能冻结敌人。第 2 岛 Gebel 有蝙蝠与烟雾，玩家和坐骑正确隐藏，可再次按 Q 还原。第 3 岛 Zangetsu 战吼时显示粒子，附近友军出现增益染色。读档、换马和购买新君主后复测。
- **E 槽实际 VFX**。分别装备 Thor、Heimdal、Hel 验证落雷、号角和赫尔幽灵实际发动。检查引导、取消和冷却，切换骑手或重新加入双人后仍只触发一次。单独按 Q 不应触发神器，单独按 E 不应发动君主技能。复测北欧 DLC 原版神器、雕像和特效。
- **经典战役 1 岛**：开局自动为 `Miriam`。`Q` 触发原生冰霜技能并显示冷却条，按 `Esc` 暂停后冷却停止计时且技能无法触发。岛上仅有基础马。主城 4 级（市政厅）解锁银行家，无投石车且无法升至 5 级。`F8` 无反应。
- **经典战役 2 岛**：地图集中生成多种特色坐骑（麋鹿、狮鹫、火蜥蜴、独角兽等）。修复采石场解锁石头科技后，主城可升至 5 级并解锁投石车工坊和长矛手，HUD 的 `长矛` 正常计数。森林中出现收窄至 `0.8x` 的 `Gebel` 解救雕像（`UnlockNewRulerStatue`）和切换祭坛（`ChangeRulerShop`），分别花金币解锁和切换后，`Q` 槽正常联动。确认雕像未挤占城墙、农田或难民营。
- **经典战役 3 岛**：出现 `Zangetsu` 解救雕像和切换祭坛，7 级钢铁城堡解锁正常，血月周期与敌怪血量缩放生效。
- **Step 2.6 经典狂战士**：核对 5 级主城药水屋与长矛手商店共存、空闲工匠转职、狂战士贤者第 2 岛与旧档第 3 岛补位、4 级石塔改造和 4 金币扣费。确认无双斧时禁止付费、强化药水可认领、巨斧降级后 0.6 秒内挡住后续伤害、再次致命受击退回平民。验证切岛、同岛重载及换代后的库存与巨斧数。
- **Step 2.6 经典怪物池**：核对各岛常规夜、周期血月和拆门反扑的怪物梯度，确认第 2 岛血月双侧合计 1 只巨人，拆门当日原版反扑后次日黎明无重复反扑。
- **任意 DLC（如北欧之地 / 奥林匹斯的召唤 / 死亡之地）**：确认真实岛屿号、HUD 统计和原生技能展示正常，坐骑、主城、血月和地图生成均沿用原版规则。
