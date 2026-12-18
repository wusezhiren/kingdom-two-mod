# 冬季野猪与战熊

五岛沿用经典生态的冬季野猪事件。[五岛坐骑表](players.md)没有选战熊。旧测试岛提交 `26ed744`、`e132dac`、`5e93105` 中的 `SteedPoolModel` 把战熊列为特色坐骑，未发现按季节生成熊的补丁。需求填写表中的 M06 熊和 M18 黄金野猪都是坐骑候选项。

## 本机核对

2026-12-18 在 Steam build 27444405 上检查了 Unity 资源与游戏接口。下表列出预制体配置，实际触发条件和掉落数量仍待过冬验证。

| 对象 | 资源和行为线索 | 地图显示 |
|---|---|---|
| 冬季野猪 | `Vegetation/BoarBush` 带 `ForestItem`，引用 `Wildlife/BoarPiglet` 和 `Wildlife/Boar`。灌木的 `spawnBoarTime` 为 3 秒。野猪的 `killReward` 为 60，币种为金币 | 灌木未触发时显示野猪灌木，出兽后显示活野猪的位置，死亡后隐藏 |
| 战熊 | `Bearcave` 的 `SteedSpawn` 指向 `Steeds/Bear`，带奔跑冲撞能力 | 战熊 |
| 黄金野猪 | `Steeds/Gullinbursti` 带强化土地的坐骑能力 | 黄金野猪 |

以下三项检查均已通过，可从仓库根目录单独运行。前两项只读本机安装文件，第三项模拟场景对象并调用实际的地图采集代码。共核对 21 个接口、相关枚举、预制体引用和 8 组地图状态，包括两种坐骑与野猪同场、骑乘、死亡、换岛和返回。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests/winter/metadata.ps1
node tests/winter/verify-assets.cjs
& "$HOME/.dotnet-sdk-8/dotnet.exe" run --project tests/winter/Winter.csproj
```

## 实机验证待办

[五岛地形计划](../../src/Adapters/FiveIslandGenerationPlan.cs)沿用经典森林数量范围，每处额外落位增加 48 单位宽度。[既往开档和重启](balance.md#冬季野猪)均看到森林和灌木资源。森林总数无法说明其中有多少位置适合刷新。

1. 在隔离测试环境对照同难度、相近森林条件的经典战役与五岛，记录自然入冬前后 `World.IsWinter`、`boarViableForests?.Length`、`hasSpawnedBoarThisSeason` 和 `boarSpawnGroup` 是否存在。候选森林集合未初始化时记作未知。只在原生生成逻辑已经检查过森林后判断候选数。
2. 观察野猪灌木和幼崽，靠近并停留，记录触发、离开、再次靠近的结果。对照地图标记与活野猪坐标，区分浆果丛。避免强制生成或改写季节标志。
3. 猎杀后核对实际掉落。分别观察当季中途读回、离岛返航和下一冬季的刷新次数，检查有无重复发奖。保持原生奖励逻辑。
