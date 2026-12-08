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

### 3. 当前代码清单（Milestone 1 已完成）
- 工程与配置：`KingdomThreeIslands.csproj`、`Directory.Build.props`、`src/PluginInfo.cs`、`src/Plugin.cs`、`src/Config/ModConfig.cs`
- 核心底座：`src/Core/InteropAccessor.cs`、`src/Core/ModRuntimeHost.cs`、`src/Core/RuntimeServices.cs`
- 业务模型：`src/Models/CampaignIslandModel.cs`、`src/Models/BloodMoonModel.cs`、`src/Models/EnemyScalingModel.cs`、`src/Models/AbilitySlotManager.cs`、`src/Models/HudTelemetryModel.cs`、`src/Models/HudStateDtos.cs`
- UI 与交互：`src/Presenters/HudPresenter.cs`、`src/Views/HudOverlayView.cs`
- Harmony 补丁：`src/Patches/CampaignPatches.cs`、`src/Patches/BloodMoonPatches.cs`、`src/Patches/EnemyHealthPatches.cs`、`src/Patches/AbilityPatches.cs`

---

## 三、Milestone 2 小步单点迭代计划

> 原则：按顺序逐项实施，每完成一步即编译、验证、提交。

| 步骤 | 单点任务 | 核心范围 | 验收标准 |
| :--- | :--- | :--- | :--- |
| **Step 2.1** | 实机运行时校准 | 读取 `BepInEx/LogOutput.log`，核对并修正 `Damageable` 血量字段、`EnemyManagerData`/`DirectorData` 血月回写、坐骑耐力与 POI 计数 | 日志无候选成员探测失败告警；HUD 数值与游戏实际状态一致 |
| **Step 2.2** | 主城 0~7 级与解锁校验 | 确认 4 级市政厅无投石车仅解锁银行家；5 级石制要塞解锁投石车工坊、长矛手与狂战士药水屋 | 4 级与 5 级建筑/兵种解锁严格符合需求规格 |
| **Step 2.3** | 2 岛多坐骑集中投放 | 在保持原版程序化随机地形与点位顺序前提下，控制 2 岛坐骑刷新池 | 2 岛可集中刷出多坐骑，1/3 岛保持原定生态规则 |
| **Step 2.4** | 3 位君主能力与切换（Q 槽位） | 实现 3 位可切换君主的专属主动/被动能力及 Q 键冷却联动 | Q 键触发、冷却计时与 HUD 展示正常 |
| **Step 2.5** | 坐骑与神器能力接入（W / E 槽位） | 接入坐骑专属能力（W 槽位）与 3 种神器能力（E 槽位） | W / E 槽位独立冷却、触发与 HUD 展示正常 |
| **Step 2.6** | 狂战士强化与全怪物池梯度 | 完善北欧狂战士逻辑与 1/2/3 岛全怪物池刷怪梯度、拆门反扑血月联动 | 三岛怪物梯度、拆门血月与狂战士行为符合预期 |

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
- **本机 Linux Steam 路径**：`/home/yjh/.steam/steam/steamapps/common/Kingdom Two Crowns/BepInEx/plugins/KingdomThreeIslands.dll`
- **Windows Steam 通用路径**：`<SteamLibrary>\steamapps\common\Kingdom Two Crowns\BepInEx\plugins\KingdomThreeIslands.dll`

### 3. Linux 虚拟机调试启动选项（参考）
在 VMware 等无硬件加速环境下，Steam 启动选项可使用：
```text
WINEDLLOVERRIDES="winhttp=n,b" LIBGL_ALWAYS_SOFTWARE=1 PROTON_USE_WINED3D=1 %command% -force-d3d11
```
（注：纯 CPU 软渲染仅用于功能与日志验证，真实帧率请以物理机显卡或 Windows 实机为准。）

### 4. 日志排查
启动后优先检查 `BepInEx/LogOutput.log`，重点关注：
- `KingdomThreeIslands` 加载与 Harmony Patch 挂载是否成功；
- `InteropAccessor` 是否输出候选成员未命中的警告；
- 是否存在未捕获异常导致游戏逻辑中断。
