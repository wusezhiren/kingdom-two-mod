# Windows 实机问题记录（2026 年 12 月 8 日）

在 Windows Steam 版实测了 2 个问题和 1 条兼容告警。首启的加载阻断已在测试机修复。经典战役第 1 岛的 Miriam 开局技能仍需开发侧排查。

| 问题 | 影响 | 归属 | 状态 |
| --- | --- | --- | --- |
| Cpp2IL 生成互操作程序集时崩溃 | BepInEx 无法加载任何插件 | BepInEx / Cpp2IL 运行时兼容与发布打包 | 本机已验证修复，待提供可复用的 Windows 运行时补丁包 |
| Miriam 开局缺少 Q 技能 | 经典战役第 1 岛无法释放预期的冰霜技能 | 优先由 Mod 开发侧排查技能初始化和绑定 | 复现，根因待查 |
| `RulerAbility.Start` 查找失败 | 跳过一个可选的技能生命周期挂钩 | Mod 挂钩与当前互操作程序集的兼容性 | 有告警，未证实与 Q 缺失存在直接因果关系 |

## 实测环境

- 游戏为 Windows Steam 版《Kingdom Two Crowns》，App ID `701160`，Unity `6000.3.8f1`，IL2CPP Metadata `39`。
- 加载器为 BepInEx `6.0.0-be.793`（`dbc82f0`），Windows x64 IL2CPP。
- 基线提交 `2a5aece`。插件 `KingdomThreeIslands 0.1.0`，本地安装与仓库 `dist/KingdomThreeIslands.dll` 的 SHA-256 均为 `A975CDCD8258AF08A114D6E9CBDDCC3609735D3239275550C4EF2F0323DF4A49`。
- 以下结论来自 Windows 上的实测和仓库源码。尚无 Linux 运行结果可用来判断平台差异。

## 1. Cpp2IL 阻止插件加载

原版 BepInEx build 793 在首次生成 `BepInEx/interop/` 时，处理 `AndroidManager+<_InitiateSignIn>d__21_Server` 进入 `Il2CppPropertyDefinition.get_RawPropertyType()` 并抛出 `NullReferenceException`。当时 `interop` 内有 0 个 DLL，随后 `UnityEngine.CoreModule` 加载失败，BepInEx 报 `no plugins will be loaded`。

测试机将 [开发说明中记录的空值修复](DEVELOPMENT.md) 应用到现有 build 793 的 `Cpp2IL.Core.dll` 和 `LibCpp2IL.dll` 并成对替换。重启后成功生成 139 个互操作 DLL，出现 `KingdomThreeIslands runtime initialized.` 和 `Chainloader startup complete`。补丁前后的结果支持 Cpp2IL 为这次首启失败的直接原因，未发现游戏或插件 DLL 被杀毒软件移除的证据。

发布侧验收可在尚未生成 `interop` 的 Windows 测试安装上进行。配套提供与 build 793 匹配的两个预编译 DLL 及替换说明，确认只使用预编译产物也能依次完成互操作生成和插件初始化。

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

开发端排查入口：

1. [`HudTelemetryModel`](src/Models/HudTelemetryModel.cs) 在场景内首次尝试初始化前将 `_ensuredSceneRuler` 设为 `true`。本次首次进档日志当时为 `directorPlaying=False`。核对模型和技能组件是否在这一帧之后才出现，以及后续 `OnEnable`、`Start` 或模型重建能否补绑。
2. [`RulerPatches`](src/Patches/RulerPatches.cs) 的 `EnsurePlayerOneRulerReady` 解锁 Miriam，并在需要切换模型时调用 `SetupPlayerModel`。核对这个路径是否实际实例化了当前经典战役的一号玩家能力组件。若组件存在，记录原生类型名、所属玩家和挂载位置，核对 `BindPlayerOneAbility` 的筛选和匹配条件。
3. [`AbilityPatches`](src/Patches/AbilityPatches.cs) 的 `BindRuler` 在注册 Q 槽前会确认能力所属玩家。检查生命周期回调触发时，玩家引用是否已就绪，以及绑定是否随后被清除。按键入口在 [`HudPresenter`](src/Presenters/HudPresenter.cs)。

**验收。** 经典战役第 1 岛分别新开档和读档。Miriam 无需额外解锁，进入可操作状态后按 `Q` 能释放冰霜，HUD 显示并更新冷却。记录组件创建、Q 槽绑定和首次成功触发，确认新开档与读档都能走通。

## 3. `RulerAbility.Start` 兼容告警

当前生成的 `Assembly-CSharp.dll` 显示，基类 `RulerAbility` 声明了 `Awake`、`OnEnable`、`OnDisable`，未声明 `Start`。`MiriamRulerAbility` 子类声明了 `Start` 和 `OnEnable`。目前安装挂钩时仍查找基类 `Start`，因此 HarmonyX 和插件各输出一条告警，随后继续初始化。开发侧应在技能复验时确认实际生效的挂钩，以及是否可以移除当前无效的基类查找。
