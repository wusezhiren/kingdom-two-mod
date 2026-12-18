# 架构与扩展

[索引](README.md) · [默认配置](../../src/Campaigns/five-islands/) · [架构审查与优化建议](architecture-review.md)

## 模块边界

1. **内容包**定义可用物件；**岛屿**引用包中条目并声明实例；**战役**声明岛的顺序、依赖和首访规则。各包可跨战役共享。输入只含数据，不解析 C# 类型、脚本或任意资源路径。
2. **通用计算**读取一份校验后的配置。`CampaignContent` 负责解析、引用和版本；`CampaignRules` 根据已登岛集合及首访序号求值；`CampaignLayout` 用种子、岛号、预留槽选择产生逻辑点位；`PlacementPlanner` 对照真实占地求整批锚点。这里不引用 Unity、存档单例或五岛类型。
3. **战役适配**：`FiveIslandLayout` 对接五岛奖励、发现位和科技槽；`FiveIslandVoyage` 持有不可变航程、持久化和终局语义；`FiveIslandBackfill` 检查当前身份和一次性奖励。地图、输入、波次读取同一航程。新战役单独实现身份、进度和胜利策略。
4. **原生适配**：当前 [TemplateRegistry](../../src/Campaigns/TemplateRegistry.cs) 按 `kind + key` 选择只读测量函数，具体资源和字段见[原版适配与复测](adapters.md)。实例化、支付、保存是后续独立接入项。缺少模板、授权或依赖时报告不支持，不能自动解锁。真实场景的生成和存档必须另过[验收](verification.md)。

## 配置约定（schema 1）

五岛从 `BepInEx/config/KingdomThreeIslands/five-islands/` 读取同名 JSON；只需复制要改的文件，其他文件取 DLL 内置版。重启加载，单个文件整份替换。非法文件使本次五岛预览停止加载。调试时从文件名、项目 ID 和引用开始检查。

| 文件 | 字段与含义 |
|---|---|
| `campaign.json` | `id` 战役身份；`packs` 包名；`islands` 文件名列表，顺序就是显示岛号；`rules` 规则文件名。引用均不带扩展名。 |
| `rules.json` | `start` 开局岛；`requires` 按岛号列出必须先登过的岛；`visits` 按首访序号给 `percent`、`mixed`、`facility`。 |
| `包名.json` | `items` 每项有包内 `id`、`kind`、展示用 `label`、逻辑格 `width`、可选适配键 `key`（默认完整内容 ID）。 |
| `islandN.json` | `sites` 每项用 `item` 引用 `包名.id`。可指定稳定 `id`、`count` 个副本、`pairs` 每侧外围个数、`marker` 独立发现位或 `diamonds`。`count` 与 `pairs` 互斥。动态点位改用 `id` 和等宽 `choices`。 |

例：给第三岛再放一个药水屋，在 `island3.json` 的 `sites` 里加 `{"item":"extras.potion-house","id":"east-brew"}`。`id` 只作身份，不指定方位。同物件多个独立实例要用不同 ID。点位键在战役、运行、岛内唯一，不用中文名、随机序号或 X 坐标。改数量、顺序、尺寸、规则或内容时，旧进度须匹配原配置或显式迁移；禁止静默重排。

## 接入新 DLC 和新战役

1. 新建 `aurora.json`：`{"items":[{"id":"elk","kind":"mount","key":"AuroraElk","label":"极光鹿","width":2}]}`，将 `aurora` 加到 `packs`，在一座岛加入 `{"item":"aurora.elk","marker":32}`。同理 `artifact` 可增加神器，新增类别使用自己的 `kind`。包名和局部 ID 只用 ASCII 字母数字、短横线、下划线。
2. 预览可以显示新条目。要能使用，先核对所需 DLC、任务前置和实际资源，再注册处理器，核验付款、多人归属、技能、卸载和重载。不因 JSON 存在就认定玩家拥有资源。
3. 新战役从独立 `campaign.json`、`rules` 和任意岛清单开始，可复用相同内容包。[两岛样例](../../examples/two-islands/)从 2 岛出发，引用内置 `core` 和样例 `aurora`。运行 [CampaignContentTests](../../tests/five-island-voyage/CampaignContentTests.cs) 可查阅如何从不同来源装配同一份清单、绑定模拟模板、选址及处理返航。新入口、身份、持久化、胜利和兼容测试单独接入；五岛入口只接受五岛契约。

## 兼容与限制

- `percent` 为 100–200；逻辑宽度为 1–256，单行数量或对数为 1–64，每岛展开后最多 512 个点。`marker` 是岛内唯一的单个位，已有位 1/2/4/8/16 依次为雕像、第一/第二贤者、第一/第二坐骑。重复实例需要分别标记时用多行不同 `id`，每行一个标记。
- 快照的 `ContentDigest` 覆盖清单、内容包、规则和岛配置。包括显示名、属性顺序在内的变更也可能导致摘要不同。无摘要的旧 v2 只认重构时固定的默认配置。摘要不匹配时找回原配置或单独做迁移，不能直接覆盖摘要。实际世界点位仍须原生存档恢复。
