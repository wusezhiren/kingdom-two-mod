# Windows 实机问题记录（2026 年 12 月 8 日）

在 Windows Steam 版实测了 2 个问题和 1 条兼容告警。三项均已定位并完成修复或打包，待使用本轮产物进行 Windows 实机复验。

| 问题 | 影响 | 归属 | 状态 |
| --- | --- | --- | --- |
| Cpp2IL 生成互操作程序集时崩溃 | BepInEx 无法加载任何插件 | BepInEx / Cpp2IL 运行时兼容与发布打包 | 已打包成对补丁，待 Windows 干净环境复验 |
| Miriam 开局缺少 Q 技能 | 经典战役第 1 岛无法释放预期的冰霜技能 | Mod 君主初始化与技能绑定 | 已修复骑手创建、玩家解析与绑定重试，待 Windows 复验 |
| `RulerAbility.Start` 查找失败 | 跳过一个可选的技能生命周期挂钩 | Mod 挂钩与互操作程序集兼容性 | 已修正目标方法，待 Windows 日志复验 |

## 实测环境

- 游戏为 Windows Steam 版《Kingdom Two Crowns》，App ID `701160`，Unity `6000.3.8f1`，IL2CPP Metadata `39`。
- 加载器为 BepInEx `6.0.0-be.793`（`dbc82f0`），Windows x64 IL2CPP。
- 基线提交 `2a5aece`。插件 `KingdomThreeIslands 0.1.0`，本地安装与仓库 `dist/KingdomThreeIslands.dll` 的 SHA-256 均为 `A975CDCD8258AF08A114D6E9CBDDCC3609735D3239275550C4EF2F0323DF4A49`。
- 以下结论来自 Windows 上的实测和仓库源码。尚无 Linux 运行结果可用来判断平台差异。

## 1. Cpp2IL 阻止插件加载

原版 BepInEx build 793 在首次生成 `BepInEx/interop/` 时，处理 `AndroidManager+<_InitiateSignIn>d__21_Server` 进入 `Il2CppPropertyDefinition.get_RawPropertyType()` 并抛出 `NullReferenceException`。当时 `interop` 内有 0 个 DLL，随后 `UnityEngine.CoreModule` 加载失败，BepInEx 报 `no plugins will be loaded`。

测试机将 [开发说明中记录的空值修复](DEVELOPMENT.md) 应用到现有 build 793 的 `Cpp2IL.Core.dll` 和 `LibCpp2IL.dll` 并成对替换。重启后成功生成 139 个互操作 DLL，出现 `KingdomThreeIslands runtime initialized.` 和 `Chainloader startup complete`。补丁前后的结果支持 Cpp2IL 为这次首启失败的直接原因，未发现游戏或插件 DLL 被杀毒软件移除的证据。

**修复与复验。** 已打包与 BepInEx `6.0.0-be.793+dbc82f0` 匹配的两个预编译 DLL。待在尚未生成 `interop` 的 Windows 安装中成对覆盖，确认互操作程序集生成成功且插件正常加载。[预编译补丁与替换说明](dist/bepinex-core-patch/README.md)

## 2. Miriam 开局缺少 Q 技能

**复现。** 带着上面的运行时修复启动游戏，进入经典战役第 1 岛。HUD 可以绘制，但玩家报告开局没有默认技能。当前配置 `SlotQKey = Q`，Q 默认走单独的触发路径。预期是 Miriam 开局自带冰霜技能，按 `Q` 可触发并显示冷却。

同一次启动的 `BepInEx/LogOutput.log` 有以下记录：

```text
[Info   :KingdomThreeIslands] KingdomThreeIslands runtime initialized.
[Warning:KingdomThreeIslands] Interop member 'RulerAbility.Miriam' is unavailable. No native character ability was created for player one.
[Info   :KingdomThreeIslands] HUD entered gameplay: scene=-3598 island=0 day=1 marked=True directorPlaying=False
[Info   :KingdomThreeIslands] HUD first draw: screen=2560x1440 scale=1 font=LegacyRuntime cjkSupported=True abilities=3 poi=0
```

`abilities=3` 是 HUD 记录的槽位条目数。`BindPlayerOneAbility` 在玩家子层级找不到同名能力、现有绑定也不匹配时，会用上面的告警并清除 Q 槽。由这条日志还无法判断实际场景中组件是否从未创建。当前生成的 `Assembly-CSharp.dll` 中可找到 `Assets.Scripts.Rulers.MiriamRulerAbility` 类型。

开发侧定位了三个叠加问题。

1. 经典生态的原版坐骑初始化未创建三位 Dead Lands 君主的骑手，皮肤查找也会回退为普通君主。修复在当前坐骑上补齐 Miriam、Gebel、Zangetsu 的原生骑手，并在经典生态保留对应皮肤。 [RulerPatches.cs](src/Patches/RulerPatches.cs)
2. 原生技能挂在坐骑的骑手节点上。修复沿玩家当前骑手、坐骑骑手和玩家层级查找角色能力，通过坐骑回填所属玩家，并在重绑 Q 后同步独立的神器 E 槽。 [AbilityPatches.cs](src/Patches/AbilityPatches.cs)
3. 进档首帧尝试绑定前就将初始化标为完成。修复仅在确认 Q 槽已绑定后标记完成，未就绪时每 0.5 秒允许重试，换马时重新检查。 [HudTelemetryModel.cs](src/Models/HudTelemetryModel.cs)

**修复与复验。** 代码已修复，待在 Windows 验证经典第 1 岛新开档和读档时 Miriam 的初始外观、`Q` 冰霜和 HUD 冷却。复验第 2、3 岛解救与商店切换、换马后的 Q 槽和已装备神器的 E 槽，并检查 DLC 原版君主与地图行为。日志应无 `No native character ability was created for player one.`。

## 3. `RulerAbility.Start` 兼容告警

基线安装挂钩时查询了基类 `RulerAbility` 上缺失的 `Start`，HarmonyX 和插件各输出一条告警，随后继续初始化。互操作程序集显示，基类声明了 `Awake`、`OnEnable` 和 `OnDisable`，Miriam、Zangetsu 和 Alfred 的子类各声明了 `Start`。

**修复与复验。** 已移除基类 `Start` 查找，挂接基类的三个实际生命周期方法，并为声明了 `Start` 的子类保留可选挂钩。待在 Windows 复验启动日志，确认 Harmony 查找失败告警为 0 条，并复测 Dead Lands 的 Alfred 技能。 [AbilityPatches.cs](src/Patches/AbilityPatches.cs)

## 4. 本地双人合作加入或退出时卡死

**本轮现象。** Windows 单人进档后开启本地合作，P2 加入时可能卡在分屏切换流程。需要分别覆盖经典第 1 岛无神器、第 2、3 岛已装备神器，以及原版 DLC。

1. 沿 `Game.P2StateChanged(bool)` 排查 P2 创建、分屏切换和 `Game.OnP2JoinLeave` 广播。经典神器合成宿主即使没有装备也会被遥测创建，原版 `ItemBasedRulerAbility.OnEnable` 会订阅广播。该宿主缺少北欧网络头和装备视觉引用，进入原版 `OnP2JoinLeave` 会发生空引用，打断游戏切换协程。现按宿主名拦截该回调，经典无神器时不建宿主，已装备或 P1 发奖、付费时才创建。 [ArtifactPatches.cs](src/Patches/ArtifactPatches.cs)
2. 核对 `Player.SetupAsPlayer(int)` 前后的身份。新实例起初可能和 P1 同为 `playerId == 0`，运行时分配的负 `InstanceID` 又比旧实例小。旧的升序扫描会把初始化中的 P2 当成 P1，访问未就绪的输入、坐骑和骑手，还可能抢占插件技能槽。现按 `SetupAsPlayer` 的 ID 登记玩家，切场景、失活或销毁时淘汰缓存。冷启动时跳过 P2 与正 ID，优先本地权限，同级选择更大的实例编号。 [AbilityPatches.cs](src/Patches/AbilityPatches.cs)
3. `P2StateChanged` 的 Prefix 开启过渡保护。Finalizer 恢复过渡标志，同步分屏状态并刷新陈旧缓存，通过版本计数通知下一次遥测重新校准。嵌套调用由最外层收尾。过渡期间插件暂停能力生命周期、坐骑模型重绑、神器准备与快捷键派发。附加逻辑捕获异常并记录一次英文告警，避免 Mod 回调打断原版流程。 [AbilityPatches.cs](src/Patches/AbilityPatches.cs)
4. 原来在激活的坐骑锚点下克隆骑手，会在马上停用前触发生命周期和重入。现于失活模板容器内克隆、关掉骑手再移到坐骑锚点。装配与换马仅处理 P1，君主重绑在 `try/finally` 中释放重入锁。 [RulerPatches.cs](src/Patches/RulerPatches.cs)

**Windows 复验。** 在上述三类档中完成 P2 加入、移动、换马、离开和再次加入，核对 P1 的外观、装备和 Q/W/E 归属。Dead Lands 和 Norse Lands 的原版双人技能与外观应正常。检查 `BepInEx/LogOutput.log` 中的 `NullReferenceException`、`OnP2JoinLeave` 和 `P2StateChanged` 异常。

## 5. 君主和神器只有施法动作，没有实际特效

1. 核对 Miriam 的触发链。Q 槽的取消处理与原版一致，Gebel 处于可取消的蝙蝠形态时可用第二次 Q 还原。Miriam 播放挥鞭后，`SpwanIceEffect` 走 `Pool.SpawnGO` 生成冰柱。经典 `OakAndBirch` 的 `PoolManager.InitPools` 只加载本生态的池，跨生态特效在禁止自动建池的调用中会返回空。 [AbilityPatches.cs](src/Patches/AbilityPatches.cs)
2. 在经典战役运行时按 prefab 查池，缺失时经场景 `PoolManager.CreatePoolFor` 建池。初始化后、绑定君主、装备神器及放置或激活雕像时预热 Miriam 冰柱、Thor 雷击、Heimdal 和 Hel 的粒子与幽灵，以及三类换装和解救效果。Heimdal 和 Hel 通过实际原生类型定位生成的字段属性，跳过场景对象。七参数 `Pool.SpawnGO` 对尚无池的有效 prefab 开放按需建池，管理器尚未就绪时允许直接实例化。碎冰、蝙蝠烟雾、战吼和幽灵子特效走同一兜底。池修复以经典生态为门禁，DLC 的池清单和生态切换资产沿用原版。 [RulerPatches.cs](src/Patches/RulerPatches.cs)
3. 原先 `SetupPlayerModel` 早于补齐骑手，旧骑手和动画引用可能残留。现在先在 P1 坐骑补齐骑手，再切换默认 Miriam 模型。激活前预设 `ability.player` 和 Gebel 的 `steed`，使原版 `OnEnable` / `Start` 能初始化动画、火把和渲染器。选中的骑手有变更或原引用失效时更新 `_activeRider` 并调用 `ResetAnimRefs`。Q 绑定前补齐缺失的 Animator 和火把，确认能力有玩家引用再注册。 [RulerPatches.cs](src/Patches/RulerPatches.cs)
4. Unity 只把 `OnAnimUseItem` 派发到当前动画器节点，经典神器宿主在另一个节点。注册 IL2CPP 转发组件并挂到 P1 当前骑手的动画器，仅在合成宿主此次 E 激活且装备、骑手和双人状态仍匹配时转发。原版仍在等待动画而本帧未消费事件时，`LateUpdate` 补发一次原版 `OnAnimUseItem`，由原版处理立即发动或引导、冷却和动画收尾。无动画的原版即时路径照常执行，重复或过期事件会被丢弃。经典模式同帧 Q/E 由已成功触发的 Q 优先。 [ArtifactPatches.cs](src/Patches/ArtifactPatches.cs)

**Windows 复验。** 第 1 岛看 Miriam 的连续冰柱、碎冰和敌人冻结。第 2 岛看 Gebel 化蝠时的烟雾、飞行、再次按 Q 还原。第 3 岛看 Zangetsu 战吼粒子和附近友军增益染色。装备 Thor、Heimdal、Hel 逐个按 E，分别核对落雷、号角和赫尔幽灵的实际效果、冷却、引导及取消。换马、切君主和双人重新加入后检查事件是否仍只触发一次，并复测原版 DLC。

## 6. 双人 F6 HUD 显示不全或进入 P2 视口

1. 旧 HUD 自行扫描并按升序选玩家。双人切换时 P1 短暂失活会使遥测清除游戏态，导致 HUD 闪烁或改读 P2。统一从 `FindPlayerOne` 取值。过渡中或同一游戏场景仍有存档但 P1 暂不可用时，沿用上一帧快照。过渡结束后立即使君主、坐骑和神器绑定检查到期。 [HudTelemetryModel.cs](src/Models/HudTelemetryModel.cs)
2. 分屏状态结合 `P2StateChanged` 和启用的 `DividerInterface.targetImageRef` 采集，兼容以分屏状态加载。世界快照与高频技能刷新都携带该状态。HUD 更新异常由 Presenter 捕获，保留最后一次成功快照。 [HudTelemetryModel.cs](src/Models/HudTelemetryModel.cs) [HudPresenter.cs](src/Presenters/HudPresenter.cs)
3. 双人时以半屏减 10 像素为安全高度，按可用空间缩放主面板、Q/W/E 冷却槽和最多六条 POI。主面板在左上，技能槽在 P1 底左，左右 POI 各自从第一行开始排在主面板右侧和屏幕右上。窄窗及低矮窗口继续缩放以避免列重叠与越过分割线。退出双人后恢复单人坐标。 [HudOverlayView.cs](src/Views/HudOverlayView.cs)

**Windows 复验。** 加入双人后核对日历、血月、经济、人口、坐骑耐力、主城科技、技能冷却和左右 POI 可见，所有元素位于分割线上方。切换 F6 检查整套 HUD 显隐，切换 F7 检查仅 POI 显隐。退出双人后核对单人布局。复验读档即分屏和缩小窗口时的显示。

**本轮交付状态。** 本地 Release 构建和 DLL 字节比对通过，Windows 加载、双人切换与技能实际效果待实机复验。 [Windows 验收清单](DEVELOPMENT.md#4-windows-端实机验收清单)

## 本地合作复验（2026-12-09 续）

部署 `26ed744` 后，本地双人模式仍有三项异常。本轮 `BepInEx\LogOutput.log` 共 27 行，仅出现一次错误，没有针对技能、P2 或 HUD 的异常日志，说明这些问题多属于状态/可见性，而非抛异常。

### 日志证据

```text
[Info   :KingdomThreeIslands] KingdomThreeIslands runtime initialized.
[Info   :KingdomThreeIslands] HUD entered gameplay: scene=-2836 island=0 day=2 marked=True directorPlaying=False
[Info   :KingdomThreeIslands] HUD first draw: screen=2560x1440 scale=1 font=LegacyRuntime cjkSupported=True abilities=3 poi=0
[Error  :Il2CppInterop] During invoking native->managed trampoline
Exception: System.NullReferenceException: Object reference not set to an instance of an object.
   at System.Buffer.Memmove(Byte& dest, Byte& src, UIntPtr len)
   at (il2cpp -> managed) QueueNewShopForPlacement(IntPtr , ShopType , IntPtr , Il2CppMethodInfo* )
```

### 现象与判断

1. **君主技能施放几次后无法再次释放。** 日志没有 `Ability.*` 的 `WarnOnce` 异常，说明 `TryTrigger` 没有抛异常，更可能是 `CanTrigger` 因冷却读取、组件存活状态或 Q 槽被意外注销而持续返回 false。需要开发端在复现时记录槽位绑定与冷却值。
2. **分屏 P2 没有技能。** 当前 `IsPlayerOne` 明确拒绝 `playerId > 0`，只绑定 P1；P2 应保留原版技能。若经典生态的骑手/能力创建只覆盖 P1 坐骑，P2 可能根本没有对应能力组件。建议检查 `EnsureClassicSteedRiders` 是否也要处理 P2 的坐骑。
3. **F6 不显示插件统计。** 日志显示 `HUD first draw` 已发生一次，说明绘制链路启动过；后续不显示更可能和分屏 `OnGUI` 的屏幕坐标/视口有关，而不是按键切换失败。建议在分屏下确认 `Screen.width/height` 与 P1 实际 viewport 是否一致。

### 已定位的独立错误

`BerserkerPatches.QueuePotionShop` 调用 `planner.QueueNewShopForPlacement(PotionShop, default)`。补查发现这里有两处独立的互操作问题。调用点向接受 `Il2CppSystem.Nullable<Side>` 的方法传入托管空引用，Harmony 也挂钩了两个包含该参数的原生方法。日志中的 `System.Buffer.Memmove` 出现在原生到托管跳板，说明单独修正调用点仍会留下跳板风险。 [BerserkerPatches.cs](src/Patches/BerserkerPatches.cs) · [CampaignPatches.cs](src/Patches/CampaignPatches.cs)

### 本轮根因与修复

1. **商店规划崩溃。** Windows x64 按值传递空 `Nullable<Side>` 时，跳板把寄存器中的零值当作地址复制。删除 `QueueNewShopForPlacement` 和 `AttemptPlaceShop` 的 Harmony 前缀，药水屋改传显式构造的空 `Nullable<Side>`。保留商店科技等级与 `castle.noWorkshop` 门禁。主城追平等级及重新入队之后、商店规划器处理读档及边境更新之前，倒序剔除经典战役尚未解锁的石器商店队列项。
2. **Q 槽卡死与失绑。** 冷却时间已经走完时，火把恢复事件或协程仍可能因熄火、疾跑打断、换马或角色停用而漏掉收尾。经典君主启用时检查到期状态，常态给原版动画额外 1.5 秒。确认无法取消后，停止残留协程与冷却指示，并恢复完成标记。Miriam 的人物及火把动画器若仍使用临时控制器，则恢复已保存的原版控制器。经典 Q 处理器缺失或失活时按 0.5 秒节流重绑，DLC 从当前原版骑手恢复插件快捷槽。按 Q 失败时按状态去重并至少间隔 3 秒记录 `Ability Q blocked: ...`，包含游戏态、输入权限、绑定、存活和冷却。
3. **经典双人 P2 技能。** 此前骑手初始化只放行 P1。现在经典本地 P2 复用失活容器克隆骑手，未选择经典君主时补为 Miriam，外观写入玩家索引 1。激活骑手后修复玩家、动画、火把和 Gebel 坐骑引用，准备特效池，并由 `UpdateControllerInput()` 恢复 P2 原生输入。换马、重建模型、实际付费玩家的商店和雕像回调，以及稳定分屏中的遥测均可触发就绪检查。双人切换期间暂停补齐，P1 继续独占插件 Q/W/E 和君主名册同步。
4. **分屏 F6 HUD。** 同场景存档仍有效时保留游戏态标记和最近的完整快照，结合 `InPlayableStateOrMenu` 补充判断。F6 重显后重新采集世界及技能数据；玩家瞬态失活时最多沿用同场景的完整快照，恢复后继续重算。绘制时固定 IMGUI 矩阵、深度和颜色，结束后恢复五项 GUI 全局状态及标签字号。新增 `HUD gameplay changed`、`HUD splitscreen changed`、`HUD toggled` 和 `HUD splitscreen first draw`。
5. **F10 无限金币和宝石。** `[Debug] InfiniteResourcesKey` 默认 F10，开关初始关闭，状态在本次运行的经典战役中跨岛和重开保留。Interop 的 `Wallet.InfiniteMoney` 是静态开关，补币则逐个作用于 P1 和活跃 P2 的钱包。按钱袋容量计算目标，并用实际剩余空间限制每次补充，保留原有高额余额。HUD 隐藏时仍同步，重显后经济行带 `[F10无限资源]`。停用时关闭全局无限扣费标志并保留现有余额。日志为 `Infinite resources toggled: enabled=...`。

### Windows 复验清单

本节为待执行的 Windows 实机复验。Linux Release 构建、发布 DLL 比对及静态检查已完成。

1. 从经典第 1 岛和第 2 岛分别测试读档、边境更新、主城追平及重新入队。第 2 岛解锁石头科技后确认 4 级主城仍无石器商店，升至 5 级后可放置工坊、长矛手和药水屋。确认日志中的 `System.Buffer.Memmove`、`QueueNewShopForPlacement`、`OnP2JoinLeave` 和 `P2StateChanged` 异常为零。
2. 在第 1 岛用 Miriam、第 2 岛用 Gebel 分别连续施放至少 10 次，覆盖昼夜切换、疾跑、换马、暂停及双人加入退出。确认冰柱或蝙蝠效果、冷却和再次触发。若触发修复，检查 `Ruler cooldown recovered`；在冷却或暂停时按 Q，检查 `Ability Q blocked` 的字段、去重和最短间隔。
3. 经典战役中加入、退出和重新加入 P2，检查默认 Miriam、P2 原生键位及手柄、换马后能力和特效。在后续岛屿分别用两位玩家付费，核对个人外观、P2 原生技能及 P1 Q/W/E 归属。用 Dead Lands 与 Norse Lands 验证 DLC 原版技能和合作流程。
4. 双人模式反复按 F6 和 F7，覆盖暂停、窄窗口、读档及返回单人。确认重显后完整面板、Q/W/E 和 POI 位于 P1 上半屏，P2 界面不受 IMGUI 状态影响，四种 HUD 诊断日志与实际操作吻合。
5. 经典第 1 岛单人和双人分别开启 F10，检查低余额补充、近满钱袋、高于目标余额、隐藏 HUD 和 P2 重新加入。造船前往第 2 岛并检查状态仍生效，关闭后确认正常扣费。最后从开启 F10 的经典存档切进 DLC，确认无限消费标志已清除，DLC 钱包沿用原版。

## 最新复验：神器/国王获取缺失与 P2 统计（2026-12-09）

本轮 `BepInEx\LogOutput.log` 无 `[Error]`，仅有以下 `[Warning]`，集中指向跨生态预制体查找失败。

```text
[Warning:KingdomThreeIslands] Interop member 'ArtifactBlock.HeimdalItem' is unavailable. No original artifact block or shop prefab was found.
[Warning:KingdomThreeIslands] Interop member 'ArtifactBlock.None' is unavailable. No original artifact block or shop prefab was found.
[Warning:KingdomThreeIslands] Interop member 'FireHermitPrefab' is unavailable. The Norse fire hermit house prefab is unavailable.
[Warning:KingdomThreeIslands] Interop member 'UnlockNewRulerStatue.Prefab' is unavailable. No original ruler statue prefab was found.
[Warning:KingdomThreeIslands] Interop member 'ChangeRulerShop.Prefab' is unavailable. No original ruler statue prefab was found.
[Warning:KingdomThreeIslands] Interop member 'Player.RebindClassicRuler' is unavailable. Could not update the classic ruler (Il2CppException).
```

### 为什么没有神器获取方式

`ArtifactPatches.GetTemplate` 在经典生态下找不到原始神器块或神器商店预制体，`ArtifactBlock.HeimdalItem` 和 `ArtifactBlock.None` 均返回空，因此第 2 岛没有生成神器获取入口。[ArtifactPatches.cs](src/Patches/ArtifactPatches.cs)

### 为什么没有国王获取方式

`RulerPatches.AddStatue<UnlockNewRulerStatue>` 和 `AddStatue<ChangeRulerShop>` 依赖 Dead Lands 的 `BiomeData` 中的原始雕像预制体。`FindOriginal<T>(deadlands)` 找不到这些预制体，导致第 2 岛没有解救雕像和切换祭坛。[RulerPatches.cs](src/Patches/RulerPatches.cs)

### P2 为什么没有计数统计

当前 HUD 快照只统计一号玩家 `activePlayer` 的经济、人口、坐骑等数据。`playerTwo` 仅用于 `SyncInfiniteResources` 和 `EnsurePlayerTwoRulerReady`，没有写入 HUD 展示，所以分屏下 P2 没有独立计数统计。若需要 P2 统计，需要在 `HudViewState` 增加 P2 字段，并在 `HudTelemetryModel.Capture` 中单独采集。[HudTelemetryModel.cs](src/Models/HudTelemetryModel.cs)

### 开发端建议

- 确认经典生态能否加载 Dead Lands 的 `BiomeData` 与神器/雕像预制体；若不能直接读取，需要提供跨 DLC 的预制体回退源或手动构造模板。
- `Player.RebindClassicRuler` 抛出 `Il2CppException`，会影响经典君主的同步，需单独排查该互操作方法签名或调用时机。

### 解决与修复记录（2026-12-09）

1. **经典缺块与旧档补放。** 原有查找会过滤具有有效场景句柄的 `LevelBlocks` 模板，经典生态的布局列表也会省略其他生态的地块。原版放置上限可拒绝已找到的模板，旧档反序列化则绕过布局生成。统一按加性场景、生态资源、已加载对象和精确资源路径解析模板。放置时临时放宽克隆模板的限制，仍无结果时按占用区间找空隙。旧档先校验现有建筑和解锁状态，再尝试同步补放。模板缺失时由运行宿主轮询加性场景加载，并在处理结束后卸载临时场景。
2. **经典君主重绑。** 进入岛屿、换马和重建模型期间，原版视觉、火把和输入引用可能暂未就绪。重绑提前准备骑手与动画引用，逐步隔离原生异常，并核对 P1 Q 槽处理器的实际所有者。P2 重绑失败或输入尚未就绪时按 0.5 秒重试。步骤日志包含异常类型和消息。
3. **分屏 P2 独立统计。** 原先 P2 引用只用于经典战役的资源和技能维护。现在所有生态均从活跃 P2 读取独立钱包、坐骑耐力及君主和坐骑技能。技能冷却以 10 Hz 刷新，面板绘制在分割线下方，并随 F6、合作退出和场景切换更新。

Windows 实机复验待执行。

- 新开经典战役，从第 1 岛航行至第 2、3 岛。核对三岛各自的神器入口、力量之石和换君主神龛，第 2、3 岛对应的解救雕像，以及满足条件时的火贤者屋。检查 `phase=Generate` 的模板来源、投放方法及坐标，并验证北欧力量之石展示三件神器。
- 分别加载此前缺块的经典第 1、2 岛旧档。检查 `phase=Backfill`、建筑交互和与城墙、传送门等设施的间距，保存后重读确认无重复。覆盖神器、君主已解锁和第 3 岛火贤者补位条件。检查旧的五条缺块告警及构造、加卸载异常。
- 覆盖进岛、换马、付费切君主和 P2 加入、离开、重加。检查 P1 Q/W/E 和 P2 原生输入及技能特效，并核对可能出现的 `Player.RebindClassicRuler.<step>` 诊断。
- 在经典战役及 Dead Lands 或 Norse Lands 分屏中分别增减 P1、P2 金币和宝石，让 P2 骑乘、疾跑并施放两个技能。核对个人余额、耐力、激活和冷却显示。测试 F6 同步显隐、F7 独立控制 POI、缩小窗口和退出分屏，并核对 `HUD splitscreen P2 first draw`。复验 DLC 原版玩法与钱包。

## 经典方块注入复验（2026-12-09）

`2445a97` 后已有明显进展，但两个“切换商店”方块注入失败。

### 进展

- `UnlockNewRulerStatue`、`HeimdalItem`、`HermitHouseFire` 均显示 `AlreadyPresentOrUnlocked`，说明经典生态已能找到这些内容。
- 分屏 P2 已开始绘制统计：`HUD splitscreen P2 first draw: screen=2560x1440 originY=730 scale=1`。

### 剩余问题

`ClassicBlockInjector` 注入 `ChangeItemOfPowerShop` 和 `ChangeRulerShop` 时，游戏原生 `LevelBlock.ComputeDimensions()` 抛出 `ArgumentOutOfRangeException`：

```text
[Warning:KingdomThreeIslands] [ClassicBlockInjector] phase=Backfill island=2 kind=ChangeItemOfPowerShop failed reason=Il2CppException System.ArgumentOutOfRangeException: Index was out of range. Must be non-negative and less than the size of the collection. Parameter name: index
  at System.Collections.Generic.List`1[T].get_Item (System.Int32 index)
  at LevelBlock.ComputeDimensions () in D:/AP_Rep/kingdom-two-crowns/kingdom/Assets/Scripts/LevelBlock.cs:474
```

`ChangeRulerShop` 同样在 `LevelBlock.ComputeDimensions()` 报同一错误。

### 判断

这两个切换商店（换神器、换君主）仍未在经典第 2 岛成功生成。错误发生在游戏侧 `LevelBlock.ComputeDimensions()`，通常是注入的方块模板内某个列表为空或尺寸数据不完整，导致按索引读取越界。建议开发端核对 `ClassicBlockInjector` 为 `ChangeItemOfPowerShop` 和 `ChangeRulerShop` 构造的 `LevelBlock` 数据是否与游戏期望的维度/占位列表一致。[ClassicBlockInjector.cs](src/Patches/ClassicBlockInjector.cs)

## 经典方块“已存在但实际不可见”问题（2026-12-09）

玩家反馈第 2 岛看不到解锁神器与解救君主的方块，但日志显示注入器将 `HeimdalItem` 和 `UnlockNewRulerStatue` 判为 `AlreadyPresentOrUnlocked` 并跳过放置。

```text
[Info   :KingdomThreeIslands] [ClassicBlockInjector] phase=Backfill island=2 kind=HeimdalItem skipped reason=AlreadyPresentOrUnlocked
[Info   :KingdomThreeIslands] [ClassicBlockInjector] phase=Backfill island=2 kind=UnlockNewRulerStatue skipped reason=AlreadyPresentOrUnlocked
```

本轮没有任何 `Backfill ... method=CloneInto` 的实际放置日志，说明注入器没有在场景中新建这些方块，玩家自然看不到。

### 判断

`IsBackfillPresent` 或 `IsUnlocked` 把“存档已解锁”当成“场景里已有实体方块”而跳过。对 `UnlockNewRulerStatue`，只要 `GetRulerStatus(model).lockState == Unlocked` 就直接跳过；对 `HeimdalItem`，只要 `ArtifactPatches.IsArtifactUnlocked(item)` 为真也跳过。这样存档解锁状态与实体方块是否存在被混为一谈。

建议：

- 把“已解锁”和“场景中存在可交互方块”分开判断。即使已解锁，也应确认场景中存在实体块；不存在则继续注入。
- 对 `IsBackfillPresent` 的 `GetComponentsInChildren<T>(true)`，需要排除 `!activeInHierarchy`、模板/提示对象，避免把不可见或未激活对象当成已放置。
- 增加放置成功的 `CloneInto` 日志，便于确认实体方块确实出现在可玩区域。[ClassicBlockInjector.cs](src/Patches/ClassicBlockInjector.cs)

## P2 缺少 POI 左右标注（2026-12-09）

P2 已有坐骑耐力和技能显示，但没有“传送门、难民营、商人”等左右方向与距离标注。

### 原因

`PlayerTwoHudViewData` 只包含 `Coins`、`Gems`、`HasSteed`、`Steed`、`RulerAbility`、`SteedAbility`，没有 POI 字段。`DrawPlayerTwo` 也只绘制金币、耐力、技能，不绘制 `PointsOfInterest`。[HudStateDtos.cs](src/Models/HudStateDtos.cs) · [HudOverlayView.cs](src/Views/HudOverlayView.cs)

POI 采集 `CapturePointsOfInterest` 只基于一号玩家 `activePlayer`，结果存入 `HudViewState.PointsOfInterest`，P2 未复用。

### 建议

- 在 `PlayerTwoHudViewData` 增加 P2 的 `IReadOnlyList<PoiMarkerViewData>`。
- 为 P2 单独采集相对 P2 的传送门、难民营、商人、坐骑、宝箱等方位和距离。
- 在 `DrawPlayerTwo` 中绘制 `◄/► 距离` 标记。

## 第 2 岛狮鹫等特色坐骑缺失（2026-12-09）

玩家反馈狮鹫坐骑缺失。按当前设计，经典 1 岛只保留基础战马，经典 2 岛才投放 4 种特色坐骑（优先级含 `P1Griffin`）。[DEVELOPMENT.md](DEVELOPMENT.md)

### 现状

本轮 `2445a97` 的 `LogOutput.log` 没有任何 `Island 2 featured steeds` 日志，但玩家已进入 `island=1`（即经典第 2 岛），且 `ClassicBlockInjector` 的 Backfill 正在运行。这说明当前是**加载旧存档**，而不是重新生成地图。

### 判断

`SteedPoolLayoutPatch` 只挂接 `LevelLayout.Generate(LevelConfig)`，地图生成时才会调整坐骑地块。[SteedPoolPatches.cs](src/Patches/SteedPoolPatches.cs)

而 `ClassicBlockInjector` 有“已生成存档的 Backfill”机制，但只覆盖神器、君主雕像、狂战士隐士屋，不覆盖特色坐骑。因此加载一个在地图生成时还没修好坐骑的旧存档，狮鹫等特色坐骑不会补回来。

### 建议

- 为坐骑池增加类似 `ClassicBlockInjector` 的读档 Backfill，或在 `SteedSpawn.SpawnSteed` 兜底时针对第 2 岛补入 `P1Griffin` 等特色坐骑。
- 先新开一局经典战役并直达第 2 岛验证：新生成地图是否出现狮鹫；若能出现，则基本确认是旧存档未回填。
- 若新开档也缺失，则继续查 `ConcentrateIsland2` 的候选与 `AddBlock` 放置。

## 第 2 岛只有森林鹿（2026-12-09 续）

玩家在第 2 岛实际只看到森林鹿（Stag），狮鹫、火蜥蜴、独角兽均未出现。

### 进一步定位

`SteedPoolPatches.AddPrefabCandidates` 会从 `BiomeHolder.curBiomeAssets.biomeSteeds` 取得当前生态的坐骑类型集合，并用 `biomeSteeds.Contains(type)` 过滤候选预制体。[SteedPoolPatches.cs](src/Patches/SteedPoolPatches.cs)

经典 Oak & Birch 生态的 `biomeSteeds` 很可能只包含 Stag 和基础马，不包含 Dead Lands / Norse 的 `P1Griffin`、`Lizard`、`Unicorn`。这样跨生态特色坐骑候选被过滤掉，最终只剩 Stag。

### 建议

- 在日志里打印 `GetBiomeSteedTypes()` 返回的类型集合，确认经典生态是否真的没有 Griffon/Lizard/Unicorn。
- 若确认缺失，应改为从目标 DLC 的 `BiomeData` 读取特色坐骑预制体，而不是依赖 `curBiomeAssets.biomeSteeds`。
- 同时核对 `ConcentrateIsland2` 是否真的执行了 `AddBlock`，以及新块是否能在经典第 2 岛实际生成可骑乘坐骑。
