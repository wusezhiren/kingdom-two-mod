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

## 最新 Windows 复验（2026-12-09）

部署 `f2e0cd3` 产物后启动经典战役。Miriam 绑定告警已消除，HUD 正常绘制。但出现能力视觉缺失、进程崩溃和本地合作卡死。

| 现象 | 影响 | 初步判断 |
| --- | --- | --- |
| `RulerAbility.SetupRulerTorch` 空引用 | 技能效果不显示，且反复抛出异常 | 君主能力组件被激活，但 torch 视觉对象未初始化 |
| 首次运行进程栈溢出退出 | 游戏崩溃 | 退出码 `0xC00000FD`，疑与反复触发 `OnEnable`/torch 异常相关 |
| 本地合作卡死 | 双人同屏无法继续 | 需要进一步排查双 `Player` 解析与能力绑定 |
| 技能能触发但无显示 | Q 槽可用、能施放，但看不到冰霜波等效果 | 与 torch 空引用高度一致 |

日志证据：

```text
[Info   :KingdomThreeIslands] KingdomThreeIslands runtime initialized.
[Info   :KingdomThreeIslands] HUD entered gameplay: scene=-3404 island=0 day=1 marked=True directorPlaying=False
[Error  :Il2CppInterop] During invoking native->managed trampoline
Exception: ... System.NullReferenceException ...
  at RulerAbility.SetupRulerTorch (UnityEngine.GameObject torchObject) ...
  at RulerAbility.OnEnable () ...
  at Rulers.ItemBasedRulerAbility.SetRulerItemLocal (ItemOfPower+ItemType itemType) ...
[Info   :KingdomThreeIslands] HUD first draw: ... abilities=3 ...
```

`RulerAbility.OnEnable` 在骑手视觉激活时执行，`SetupRulerTorch` 收到空的 `torchObject`。这可以解释“技能能触发但看不到效果”。开发端应核对经典生态下骑手预制体是否包含并初始化 torch，同时排查本地合作时对二号玩家能力的重复激活或绑定。
