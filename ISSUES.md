# Windows 实机问题汇总（2026-12-09）

本文件汇总 Windows 实机测试中发现的所有问题，供开发端一次排查。每个问题的复现步骤、日志和更细的定位见 [WINDOWS_RUNTIME_REPORT.md](WINDOWS_RUNTIME_REPORT.md)。

## 总表

| # | 问题 | 现象 / 影响 | 归属 | 状态 |
| --- | --- | --- | --- | --- |
| 1 | Cpp2IL 首启生成互操作程序集时崩溃 | BepInEx 无法加载任何插件，报 `no plugins will be loaded` | Windows 端（BepInEx / Cpp2IL 运行时与发布打包） | 已打包成对补丁，待干净环境复验 |
| 2 | Miriam 开局缺少 Q 技能 | 经典战役第 1 岛无法释放预期的冰霜技能 | 开发端（君主初始化与技能绑定） | 已修复，待复验 |
| 3 | `RulerAbility.Start` 查找失败 | 跳过一个可选的技能生命周期挂钩 | 开发端（Mod 挂钩与互操作兼容） | 已修正，待复验 |
| 4 | 本地双人合作加入或退出时卡死 | P2 加入时可能卡在分屏切换流程 | 开发端（P2 状态回调空引用） | 已修复，待复验 |
| 5 | 君主和神器只有施法动作，没有实际特效 | 技能无粒子 / 冰柱 / 雷击等实际效果 | 开发端（跨生态特效池缺失） | 已修复，待复验 |
| 6 | 双人 F6 HUD 显示不全或进入 P2 视口 | 分屏 HUD 布局异常 | 开发端（HUD 视口 / 布局） | 已记录，待复验 |
| 7 | 第 2 岛缺少神器获取与解救君主入口 | 看不到解锁神器、解救君主的地方 | 开发端（跨 DLC 预制体缺失） | 已修复，待复验 |
| 8 | P2 没有独立计数统计 | 分屏 P2 无金币 / 宝石 / 坐骑等独立统计 | 开发端（HUD 只采集一号玩家） | 已修复，待复验 |
| 9 | 换神器 / 换君主商店生成时越界崩溃 | `LevelBlock.ComputeDimensions()` 索引越界 | 开发端（方块模板维度 / 占位列表不完整） | 待开发端修复 |
| 10 | 经典方块“已存在但实际不可见” | 注入器把“已解锁”当成“已放置”而跳过 | 开发端（解锁状态与实体存在混淆） | 待开发端修复 |
| 11 | P2 缺少传送门 / 难民营 / 商人等 POI 标注 | 分屏 P2 没有左右方向与距离标注 | 开发端（P2 HUD 数据模型缺 POI） | 待开发端修复 |
| 12 | 第 2 岛狮鹫等特色坐骑缺失 | 旧档第 2 岛没有狮鹫等特色坐骑 | 开发端（旧档未回填 / 地图生成） | 待开发端修复 |
| 13 | 第 2 岛只有森林鹿 | 跨生态坐骑被 `biomeSteeds` 过滤，只剩 Stag | 开发端（坐骑池过滤逻辑） | 待开发端修复 |

## 归类结论

- 只有第 1 项与 **Windows 端运行时 / 发布打包** 相关，是 BepInEx build 793 配合 Cpp2IL 处理 IL2CPP 元数据时的首启崩溃，已通过成对替换预编译补丁解决，需在未生成 `interop` 的干净安装中复验。
- 其余第 2 至第 13 项均为 **Mod 开发侧逻辑问题**，不是 Windows 平台本身的问题。需要在开发端修复后，再回 Windows 实机验证。

## 定位索引

| # | 详细报告章节 | 关键源码 |
| --- | --- | --- |
| 1 | `1. Cpp2IL 阻止插件加载` | [dist/bepinex-core-patch/README.md](dist/bepinex-core-patch/README.md) |
| 2 | `2. Miriam 开局缺少 Q 技能` | [RulerPatches.cs](src/Patches/RulerPatches.cs) · [AbilityPatches.cs](src/Patches/AbilityPatches.cs) |
| 3 | `3. RulerAbility.Start 兼容告警` | [AbilityPatches.cs](src/Patches/AbilityPatches.cs) |
| 4 | `4. 本地双人合作加入或退出时卡死` | [ArtifactPatches.cs](src/Patches/ArtifactPatches.cs) · [AbilityPatches.cs](src/Patches/AbilityPatches.cs) · [RulerPatches.cs](src/Patches/RulerPatches.cs) |
| 5 | `5. 君主和神器只有施法动作，没有实际特效` | [AbilityPatches.cs](src/Patches/AbilityPatches.cs) · [RulerPatches.cs](src/Patches/RulerPatches.cs) |
| 6 | `6. 双人 F6 HUD 显示不全或进入 P2 视口` | [HudOverlayView.cs](src/Views/HudOverlayView.cs) |
| 7 | `最新复验：神器/国王获取缺失与 P2 统计` | [ArtifactPatches.cs](src/Patches/ArtifactPatches.cs) · [RulerPatches.cs](src/Patches/RulerPatches.cs) |
| 8 | `最新复验：神器/国王获取缺失与 P2 统计` | [HudTelemetryModel.cs](src/Models/HudTelemetryModel.cs) · [HudStateDtos.cs](src/Models/HudStateDtos.cs) |
| 9 | `经典方块注入复验` | [ClassicBlockInjector.cs](src/Patches/ClassicBlockInjector.cs) |
| 10 | `经典方块“已存在但实际不可见”问题` | [ClassicBlockInjector.cs](src/Patches/ClassicBlockInjector.cs) |
| 11 | `P2 缺少 POI 左右标注` | [HudStateDtos.cs](src/Models/HudStateDtos.cs) · [HudOverlayView.cs](src/Views/HudOverlayView.cs) |
| 12 | `第 2 岛狮鹫等特色坐骑缺失` | [SteedPoolPatches.cs](src/Patches/SteedPoolPatches.cs) |
| 13 | `第 2 岛只有森林鹿（2026-12-09 续）` | [SteedPoolPatches.cs](src/Patches/SteedPoolPatches.cs) |

## 对应报告分支

| # | 报告分支 |
| --- | --- |
| 1、2、3 | `reports/windows-runtime-and-miriam-q` |
| 1、2、3 复验 | `reports/windows-runtime-followup-20261209` |
| 4、5、6 | `reports/windows-coop-skill-hud-20261209` |
| 7、8 | `reports/windows-artifact-ruler-p2stats-20261209` |
| 9 | `reports/windows-block-injector-20261209` |
| 10 | `reports/windows-classic-block-visibility-20261209` |
| 11 | `reports/windows-p2-poi-missing-20261209` |
| 12 | `reports/windows-island2-griffin-missing-20261209` |
| 13 | `reports/windows-island2-only-stag-20261209` |