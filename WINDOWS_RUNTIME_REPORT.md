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

`BerserkerPatches.QueuePotionShop` 调用 `planner.QueueNewShopForPlacement(PotionShop, default)`，而互操作签名是 `QueueNewShopForPlacement(ShopType, Il2CppSystem.Nullable<Side>)`。当前传 `default` 触发了 `System.Buffer.Memmove` 的空引用。该调用与商店放置有关，建议开发端核对该参数是否需要显式构造 `Nullable<Side>`，或改用不依赖该 trampoline 的路径。[BerserkerPatches.cs](src/Patches/BerserkerPatches.cs)
