# 架构审查与优化建议

[索引](README.md) · [架构与扩展](architecture.md) · [原版适配与复测](adapters.md) · [实施看板](../../IMPLEMENTATION_TASKS.md)

> 审查基线：`main` @ `c9101ee`（2026-12-18）。所有结论均基于当前源码与工程文件静态审计，不涉及代码行为修改。

## 1. 现状概览与可保留基线

当前仓库包含两个独立插件产物：`KingdomThreeIslands.dll`（主插件）与 `KingdomCampaignHud.dll`（全战役通用只读 HUD），`src/` 共 110 个 C# 文件（21,628 行），`tests/` 共 42 个子目录（35 个独立 `.csproj`）。

以下设计已经过充分验证，后续演进应继续保持：

1. **纯逻辑域零 Unity 依赖**：[src/Campaigns/](../../src/Campaigns/)（715 行）与活跃的 [src/Models/](../../src/Models/) 不引用 `UnityEngine`、`Il2Cpp`、`BepInEx` 或 `Harmony`，航程、布局、波次预算、首槽拼接与备份守卫可完全离线回归。
2. **数据驱动与摘要锁定**：`five-islands/*.json` 支持外部热覆盖并通过 `ContentDigest` 防静默重排，具备良好的新 DLC / 新战役扩展基础。
3. **独立只读 HUD 解耦**：[KingdomCampaignHud.csproj](../../src/CampaignHud/KingdomCampaignHud.csproj) 与主插件完全分离，零存档读写，适合作为长期稳定交付物。
4. **严格的防误写与钩子自检**：首槽映射、后九槽语义校验与 Harmony `VerifyOwner` 自检有效兜住了隔离底线。

---

## 2. 核心架构问题与优化建议

按对**正式版上线路径**和**维护成本**的影响，分为 P0 / P1 / P2 三个优先级。

### P0｜直接影响从“隔离试玩”向“正式生产”演进

#### 2.1 运行时主编排倒挂在 `tests/profile-drill/`，`src/` 反向依赖测试目录
- **现状证据**：
  - `tests/profile-drill/` 已增长至 **22 个文件、4,733 行**（超过 `src/Core/` 的 1,922 行与 `src/Presenters/` 的 1,600 行），其中 `partial class ProfileDrill` 横跨 14 个文件，混合了测试夹具（`ProfileFixture`、`ProfileIo`）与真正的五岛运行期编排（`ActiveStart`、`ActiveTravel`、`TravelHooks`、`ActiveCheckpoint`、`ActivePlayers`、`ArtifactReservation`、`ArtifactRestore`、`ThorReward`）。
  - `src/` 中至少 7 个活跃文件通过 `#if` 直接调用 `tests/` 中定义的类型：[Plugin.cs](../../src/Plugin.cs#L34)、[Phase0ProbeDriver.cs](../../src/Core/Phase0ProbeDriver.cs#L47)、[CampaignProbePatches.cs](../../src/Patches/CampaignProbePatches.cs#L306)、[LevelObservation.cs](../../src/Patches/LevelObservation.cs#L41)、[FiveIslandCarousel.cs](../../src/Presenters/FiveIslandCarousel.cs#L163)、[FiveIslandFirstSlotEntry.cs](../../src/Presenters/FiveIslandFirstSlotEntry.cs#L242)、[FiveIslandPlayer.cs](../../src/Adapters/FiveIslandPlayer.cs#L164)。
- **风险**：依赖方向倒置（`src -> tests`），且测试隔离逻辑与正式玩法编排强耦合在同一个静态类中，导致正式首槽入口开放时不得不大面积复制或重写编排代码。
- **优化方案**：
  - 在 `src/` 下新增 **`src/Runtime/`**（如 `FiveIslandSessionCoordinator`），承接开局、跨岛、检查点发布、玩家与神器调度等正式运行时编排。
  - 抽象存储后端接口 **`ISaveStorageBackend`**（隔离路由的私有 `Filer.DotNetAgent` 实现留在 `tests/profile-drill/`，未来正式版提供 `FirstSlotGuardedBackend`），抽象观测回调接口 **`ICampaignLifecycleSink`**，彻底消除 `src -> tests` 引用。

#### 2.2 条件编译宏（`#if`）过度散落与组合爆炸
- **现状证据**：
  - [KingdomThreeIslands.csproj](../../KingdomThreeIslands.csproj) 定义了 10+ 个嵌套条件开关（`PROFILE_DRILL`、`PRIVATE_BLOCK_DRILL`、`ISLAND_SCENE_DRILL`、`AUTO_SCENE_DRILL`、`MAP_DRILL_ONLY`、`TEMPLATE_DRILL_ONLY`、`BLOCK_RESTORE_DRILL_ONLY`、`DECAY_DRILL_ONLY`、`NATIVE_SLOT_DRILL`、`LEVEL_OBSERVATION`、`THOR_REWARD_DRILL`、`THOR_PAYMENT_TEST`、`RA_SITE_DRILL`）。
  - `src/` 存在 **66 处 `#if`**，集中在 [CampaignProbePatches.cs](../../src/Patches/CampaignProbePatches.cs)（13 处）、[FiveIslandFirstSlotEntry.cs](../../src/Presenters/FiveIslandFirstSlotEntry.cs)（13 处）、[FiveIslandCarousel.cs](../../src/Presenters/FiveIslandCarousel.cs)（7 处）、[FiveIslandArtifacts.cs](../../src/Adapters/FiveIslandArtifacts.cs)（6 处）与 [FiveIslandPlayer.cs](../../src/Adapters/FiveIslandPlayer.cs)（4 处，已出现 4 宏逻辑与组合）。
- **风险**：常规构建不会编译检查绝大部分新实现，修改共享类型签名容易在特定宏组合下编译失败；业务分支被预处理器切碎，排查困难。
- **优化方案**：
  - 区分**编译期安全隔离**与**运行期特性开关**：主工程收敛为最多 2～3 种顶层配置（如 `DiagnosticOnly`、`IsolatedTrial`、未来的 `Production`）。
  - 将 `RA_SITE_DRILL`、`THOR_REWARD_DRILL`、`THOR_PAYMENT_TEST`、`*_DRILL_ONLY` 等子实验开关改为**运行期只读策略/配置对象（默认关闭）**或独立测试入口，确保核心模块始终参与常规编译检查。

#### 2.3 游戏版本指纹（`ModuleVersionId` / `MetadataToken`）硬编码分散
- **现状证据**：
  - `d964f0cf-e7b4-4161-8518-7b10090e5858`（build 27444405）与 30 余个 `0x0600xxxx` `MetadataToken` 及编译器生成名（`__c__DisplayClass90_0`、`__c__DisplayClass50_1`、`__Run_b__124_8`）硬编码分布在 **15+ 个文件**中（涵盖 `SaveInterop.cs`、`LevelObservation.cs`、`CampaignProbePatches.cs`、`FirstSlotPanelReader.cs`、`IslandFileTable.cs`、`FiveIslandPlayer.cs`、`FiveIslandHammer.cs`、`FiveIslandWaves.cs`、`FiveIslandArtifactsHost.cs` 及 `tests/profile-drill/` 多处）。
- **风险**：官方发布任意热修或小更新后，所有 `ModuleVersionId` 和大部分 `MetadataToken` 都会同步变化，需要跨目录逐文件排查修改，极易遗漏。
- **优化方案**：
  - 集中抽取 **`src/Adapters/GameInteropManifest.cs`**，统一维护已验证的 `ModuleVersionId`、命名钩子签名与必需 Token 映射表，所有 Adapter/Patch 仅通过 `GameInteropManifest.Resolve(HookId)` 获取目标方法。
  - 区分钩子等级：普通具名方法优先使用**精确类型 + 方法名 + 完整参数/返回类型签名**匹配；仅对编译器生成闭包、协程状态机及高危存档写入点保留 `MetadataToken` 强锁，降低版本升级成本。

---

### P1｜显著提升代码可读性、生命周期安全与测试维护效率

#### 2.4 `src/` 中 36% 为未编译的旧三岛遗留代码
- **现状证据**：
  - `src/` 下 110 个文件中有 **30 个文件（7,810 行，占比 36%）** 未被 `KingdomThreeIslands.csproj` 或 `KingdomCampaignHud.csproj` 纳入编译（如 `ClassicBlockInjector.cs` 978 行、`BerserkerPatches.cs` 940 行、`HudTelemetryModel.cs` 817 行、`RulerPatches.cs` 750 行、`ArtifactPatches.cs` 662 行、`AbilityPatches.cs` 388 行、`CampaignPatches.cs` 305 行等）。
  - 另有个别新文件（如 `FirstSlotAsyncCandidate.cs`、`FirstSlotGlobalDocumentComparer.cs`、`WaveObservation.cs`）仅被离线测试引用而未纳入主工程。
- **风险**：新旧代码混居在相同目录（`src/Models`、`src/Patches`、`src/Presenters`、`src/Views`），全局搜索和代码阅读时容易混淆五岛规则与旧三岛经典覆写代码。
- **优化方案**：
  - 将旧三岛参考源码迁移至独立的 `legacy/` 目录（或确认已在 Git 历史 `e132dac` / `7765d00b` 归档后移除），保持 `src/` 全部为当前有效代码；仅由模型测试依赖且待接入主工程的模块在文档中显式标注状态。

#### 2.5 表现层/补丁层边界越界与单文件职责过重
- **现状证据**：
  - **层级越界**：[FiveIslandCarousel.cs](../../src/Presenters/FiveIslandCarousel.cs)（397 行）与 [FiveIslandPreviewLifetime.cs](../../src/Presenters/FiveIslandPreviewLifetime.cs) 位于 `Presenters`，但直接持有 `Harmony` 实例、直接改写原生 `BiomeSelect` 内部字段并引用 `Patches.CampaignProbePatches`。
  - **日志工具错位**：`CampaignProbePatches.TryLog` 作为通用安全日志封装，被 `Plugin`、`Presenters`、`Core`、`tests/profile-drill` 跨层直接调用。
  - **高复杂度大文件**：
    - [FiveIslandTravel.cs](../../src/Adapters/FiveIslandTravel.cs)（799 行）单类承担会话边界校验、选岛地图交互、出航/抵达状态机、科技购买钩子、主洞清除与终局结算、返航衰败/宝石追踪。
    - [CampaignProbePatches.cs](../../src/Patches/CampaignProbePatches.cs)（828 行）合并了 Harmony 安装/自检、日志、阶段 0 采样、保存追踪和选档窗口读取。
    - [FiveIslandFirstSlotEntry.cs](../../src/Presenters/FiveIslandFirstSlotEntry.cs)（532 行）混杂了 MonoBehaviour 生命周期、键盘输入、OnGUI 渲染和 3 类 Drill 调度。
- **优化方案**：
  - 抽离 `src/Core/ModLog.cs` 替代各处调用 `CampaignProbePatches.TryLog`。
  - 将 `FiveIslandCarousel` 中的 Harmony 挂钩与原生 `BiomeSelect` 字段读写下沉到 `src/Patches/CarouselPatches.cs`（或 `src/Adapters/`），`Presenters` 仅负责入口状态机与展示协调。
  - 按单一职责将 `FiveIslandTravel` 拆分为：**会话边界守卫（`FiveIslandSessionGuard`）**、**航行与选岛适配器（`FiveIslandVoyageAdapter`）**、**科技与终局结算适配器（`FiveIslandEndgameAdapter`）**；将 `FiveIslandFirstSlotEntry` 中的 OnGUI 绘制独立到 `Views/`。

#### 2.6 运行期状态分散在多个静态字段中，缺乏统一会话作用域
- **现状证据**：
  - `FiveIslandCarousel._active`、`FiveIslandPlayer.active`、`CampaignProbePatches._session` 以及 `ProfileDrill` / `ProfileSave` 中共 28 个可变静态字段分散持有运行时指针与租约状态。
- **风险**：切场景、回主菜单、换档、失焦或异常中止时，清理逻辑分散在多个类的 `Stop` / `Reset` / `Dispose` 路径中，易发生部分状态残留或同帧竞态。
- **优化方案**：
  - 引入单一聚合的 **`FiveIslandSessionScope : IDisposable`**，统一持有当前运行 ID、验证委托、选定槽位租约以及全部子适配器（玩家、神器、航行、敌潮、检查点）。任何失效条件只需 `Dispose()` 该作用域即可原子撤销全部运行期状态与临时钩子。

#### 2.7 测试工程碎片化与重复手写 `Interop.cs` 桩
- **现状证据**：
  - `tests/` 包含 **35 个独立 `.csproj`**，其中 **18 个测试工程各自复制维护一份手写 `Interop.cs`（共 2,610 行）**（如 `tests/artifact-host/Interop.cs`、`tests/travel/Interop.cs`、`tests/ra-site/Interop.cs`、`tests/hud-*/Interop.cs` 等）。
  - 回归脚本横跨 PowerShell、Node.js（`.mjs`/`.cjs`）和多个 `dotnet run`，缺乏顶层解决方案和分层统一命令。
- **优化方案**：
  - 抽出共享测试桩类库 **`tests/SharedInteropStubs/`**（按 `Unity` / `Kingdom` / `Rewired` 最小切分），逐步替换 18 份手写副本，避免不同测试对同一原生类签名认知漂移。
  - 增加顶层 `KingdomFiveIslands.sln` 与分层回归入口（`offline-unit`、`interop-metadata`、`replay-audit`），使纯逻辑回归可跨平台一键跑完。

---

### P2｜中长期稳定性与构建规范

#### 2.8 构建配置统一与存档收据/云同步边界架构化
- **现状证据**：
  - [KingdomThreeIslands.csproj](../../KingdomThreeIslands.csproj#L8) 默认 `GameDir` 指向 Linux Steam 路径，而 [KingdomCampaignHud.csproj](../../src/CampaignHud/KingdomCampaignHud.csproj#L5) 默认指向 Windows 路径 `C:/Program Files (x86)/...`；常规五岛构建长期保留一条 `MSB3246` 警告。
  - 存档体系经历了 v1 / v2 / v4 检查点演进；2026-12-18 实机中断后的 Steam 云同步重下事件表明，仅在进程运行期锁定文件不足以防外部云端回写。
- **优化方案**：
  - 在 [Directory.Build.props](../../Directory.Build.props) 中统一跨平台 `GameDir` 解析、公共 `BepInEx`/`Interop` 引用属性并消除 `MSB3246` 警告。
  - 收敛检查点收据版本（明确 v4+ 向前兼容格式与旧版本淘汰时机），并在正式首槽写入路径前增加明确的**云同步前置检查契约**（检测同步状态与启动/退出前后代际一致性），不单靠退出后延时等待。

---

## 3. 目标依赖方向

```mermaid
flowchart TD
    Config["JSON 内容包与规则<br/>(src/Campaigns/five-islands)"] --> Campaigns["通用引擎<br/>(src/Campaigns, 无 Unity)"]
    Campaigns --> Models["业务模型与首槽守卫<br/>(src/Models, 无 Unity)"]
    Models --> Runtime["会话编排与作用域<br/>(src/Runtime: SessionScope / Coordinator)"]
    Runtime --> Adapters["原生适配器与统一版本清单<br/>(src/Adapters + GameInteropManifest)"]
    Adapters --> Patches["Harmony 钩子层<br/>(src/Patches)"]
    Runtime --> Presenters["交互协调层<br/>(src/Presenters)"]
    Presenters --> Views["纯绘制视图层<br/>(src/Views)"]
    Tests["离线测试与隔离演练<br/>(tests/ + IsolatedFilerBackend)"] --> Runtime
    Tests --> Models
    Tests --> Campaigns
```

核心约束：**`src/` 绝不反向依赖 `tests/`**；隔离试玩与未来正式入口通过替换 `ISaveStorageBackend` 共享同一套 `src/Runtime/` 编排代码。

---

## 4. 建议分阶段实施顺序（低风险、小步推进）

为避免在当前“暂停实机回归”窗口期引入大面积破坏，建议按以下顺序小步重构，每步独立过离线回归与编译核验：

| 阶段 | 目标 | 涉及范围 | 验收标准 |
| --- | --- | --- | --- |
| **Step 1（无行为变更）** | 清理视图噪音与统一构建属性 | 迁移 30 个旧三岛未编译文件至 `legacy/`；抽出 `Core/ModLog.cs`；在 `Directory.Build.props` 统一 `GameDir` | 常规版、HUD 版、`PrivateBlockDrill` 产物编译零新增警告，离线回归全通过 |
| **Step 2（单点收口）** | 集中游戏版本指纹 | 抽取 `GameInteropManifest`，先迁移 `src/Patches/` 与 `src/Adapters/` 的 `ModuleVersionId` / `MetadataToken` | 仓库不再分散硬编码 MVID，游戏接口元数据测试全通过 |
| **Step 3（解耦倒挂）** | 反转 `src -> tests` 依赖 | 抽取 `ISaveStorageBackend`、`ICampaignLifecycleSink` 与 `FiveIslandSessionScope`；将 `ActiveStart` / `ActiveTravel` / `ActiveCheckpoint` 等编排迁入 `src/Runtime/` | `src/` 零引用 `tests/` 类型；保留 `ProfileDrill` 隔离后端实现，历史双轮回放审计全通过 |
| **Step 4（拆分与收敛）** | 降宏、拆大类、合测试桩 | 拆分 `FiveIslandTravel` 与 `FiveIslandCarousel` 钩子；用策略对象替换子实验 `#if`；抽出 `tests/SharedInteropStubs` | 核心模块全量纳入常规编译检查，重复手写 `Interop.cs` 明显减少 |
