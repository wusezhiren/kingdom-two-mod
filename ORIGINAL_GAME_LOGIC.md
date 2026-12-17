# 《Kingdom Two Crowns》原版游戏逻辑梳理（审阅初稿）

> 文档基线：仓库提交 `7765d00`。
> 状态：基于该基线的仓库分析，并以本次 Interop 签名核对补充接口级证据；尚未进入功能开发。
> 签名核对确认包装层成员与参数，不提供原生方法体、调用顺序或算法证据。
> 本文描述对象职责和系统关系，不声称恢复了原版方法体、完整调用链或全部 DLC 规则。

## 1. 怎样阅读这份文档

本文先回答“原版有哪些系统、彼此如何关联”，再指出目前不能回答的算法和数值问题。
“可确认”默认只指当前证据级别内可确认，不能自动提升为本机原版实测结论。

| 标记 | 来源与可支持的结论 | 不支持的结论 |
| --- | --- | --- |
| ① 本机签名确认 | 本机 `Assembly-CSharp.dll` 与生成的 Interop 签名核对，可确认命中成员、声明类型及参数 | 只确认包装层接口，不证明方法体、调用顺序或算法 |
| ② 模组结构证据 | 源码确实调用、读取或尝试 Hook 某个原版接口，能梳理模组依赖的结构 | 不等于当前安装版本必有该接口，更不等于 Hook 已成功或行为已验证 |
| ③ 历史文档转述 | 既有需求、开发日志、Windows 问题记录中的设计或历史观察 | 不直接作为当前本机签名、原版数值表或当前版本验收结果 |
| ④ 推断／未知 | 根据命名、使用方式给出的解释，或证据未覆盖的内容 | 不作为已经确认的原版实现 |

- `Interop` 是 IL2CPP 的托管包装层，便于模组访问原生对象；不是原版 C# 方法体。
- 本次签名核对所依据的 `Assembly-CSharp.dll`：MVID `deaedfce-a3b8-49fe-8532-2d16960f5b5d`，大小 15,156,224 bytes，SHA256 `DC1B5C0FE2DE97FEF962CAB93646BF0AC8C2A999DB50EBD495FBDE3F878962DE`；Interop 共 139 个 DLL。包装层成员签名仍不等于原生方法体。部分类位于 `Assets.Scripts.Rulers`／`Rulers` 命名空间。
- `Harmony Prefix/Postfix/Finalizer` 只说明补丁想介入哪个方法边界。
- 不能由两个 Hook 的存在推导原生方法之间必然互调，也不能推出完整、固定的执行顺序。
- 可选反射目标可能在运行时不存在；源码中 `Prepare()` 放行前的候选更不能视为已绑定。
- 没有方法体、配置表或实测证据的价格、产出、刷新周期、波次公式，本文均不填精确数值。

主要背景：[DEVELOPMENT.md](DEVELOPMENT.md) 与 [WINDOWS_RUNTIME_REPORT.md](WINDOWS_RUNTIME_REPORT.md)。
两者包含多个阶段的变更和待复验记录，应按各节状态理解，不能把历史叙述全部叠加成现状。
[需求规格](kingdom-three-islands-requirements.md) 是自定义三岛设计，混合了原版参考和新增目标，属于③。

## 2. 原版整体轮廓与启动支路

玩家可先把核心循环理解为：进入战役，在岛屿上生成场景并发展据点，招募居民、安排生产与主城建设，经历昼夜敌袭，再乘船前往其他岛屿继续推进。
这是面向玩家的④整体工作模型；各环节之间的完整原生时序尚未确认，也不代表每种战役／DLC 完全相同。经济、生产、敌袭和跨岛规则均不在此处补写未经证实的数值。

原版运行依托 Unity／IL2CPP，BepInEx 是安装模组后增加的加载支路，不是原版启动入口。
③ Windows 报告记录 Unity 6000.3.8f1、Metadata 39 及 BepInEx 首次生成互操作程序集的问题。
历史记录与本次运行日志均记录 Unity 6000.3.8f1（本次环境核验见附录）；这些环境证据不用于推导游戏业务初始化顺序。

下面是**系统关系图**，不是时序图；虚线全部表示④待核验的原生关联方向。

```mermaid
flowchart LR
    U[Unity / IL2CPP 游戏运行] -.-> G[Game 与场景管理]
    G -.-> B[BiomeHolder 生态资源]
    G -.-> S[CampaignSaveData 战役状态]
    B -.-> L[Level / LevelLayout 岛屿场景]
    S -.-> L
    L -.-> D[Director 时间状态]
    D -.-> E[EnemyManager 敌袭调度]
    L -.-> P[Player / Castle / 人口与经济]
    U -. 模组加载支路 .-> M[BepInEx / Harmony / 插件]
```

② 图中对象名称来自后文列出的调用和 Hook；图中箭头不代表已证明的直接调用。
原生入口场景、主菜单状态机、加载屏与异步步骤先后关系，目前属于④未知。

## 3. 生态与场景生命周期

**职责（①／②）：** 签名核对命中本节所列 `Level` 生成和加载边界；模组源码据生态持有者取得生态索引、资源和岛屿配置，并在关卡边界处理场景内容。签名不证明这些方法的原生调用顺序。
这里的“生态”是 `Biome` 配置／资源语境，不等同于草地、动物繁殖等自然生态算法。

| 原版对象／接口 | 当前源码中的关系 | 证据边界 |
| --- | --- | --- |
| `BiomeHolder.LoadBiome(int)` | 模组在请求前可改索引，返回后同步存档 | ②目标方法；签名不说明原生加载内部阶段 |
| `BiomeHolder.inst`、`BiomeIndex`、`hostNewBiomeIndex` | 模组用于判断当前／待加载生态 | ②读取结构；两个索引的原生切换时点未确认 |
| `curBiomeAssets`、`GetConfigFromIndex` | 模组寻找生态资源、匹配岛屿配置 | ②资源与配置关联；不代表资源已全部加载 |
| `Level.GenerateInternal(LevelConfig, int)` | 模组捕获生成期模板场景上下文 | ①成员及参数签名命中；整数参数原生语义未知 |
| `Level.OnLevelLoaded(bool fromSave)` | 模组在 `fromSave` 为真时尝试旧档补放 | ①成员与参数名命中；签名不证明具体分支执行时序 |

证据：[CampaignPatches.cs](src/Patches/CampaignPatches.cs)，`TargetMethod`、`SyncFromActiveSave`；
[ClassicBlockInjector.cs](src/Patches/ClassicBlockInjector.cs)，`GenerateInternalPatch`、`LevelLoadedPatch`；
[SteedPoolPatches.cs](src/Patches/SteedPoolPatches.cs)，`ResolveIslandIndex`。

④ 可以提出“生态配置参与关卡内容选择”的关系假设，但不能确定先加载生态还是先应用存档。
② `_loadedBlocksScene`、`BlocksSceneName` 被用于定位地块模板；模组另外维护自己的加性场景加载与卸载状态。
模组为缺失模板主动加载场景、克隆模板及保留隐藏容器，是扩展逻辑，不能当成原版必经生命周期。
③ 当前设计以 Oak & Birch 识别经典战役并设置隔离守卫；这不构成 DLC 全部行为不变的证明。
模组代码还把 `CampaignSaveData.realStartDateTime` 与 `reign` 用于同步其自有战役状态；字段的原生语义、持久化粒度和跨岛变化仍需①／运行证据核验。

## 4. 战役、岛屿与存档

**职责（①／②）：** 签名核对命中 `CampaignSaveData` 目标成员；模组据活动战役对象同步岛屿、科技、君主和神器进度。
它与场景局部状态有关联，但不能只靠这些读取点还原原版完整存档格式。

| 原版对象／成员 | 模组可证的使用方式 | 目前不能确认的内容 |
| --- | --- | --- |
| `CampaignSaveData.current` | 取得活动战役对象 | 何时创建、替换、持久化及销毁 |
| `ApplyToScene` | Postfix 后同步模组状态并标记局内场景 | 原生内部恢复顺序、与地图生成的先后 |
| `CurrentLand`、`currentLand` | 源码直接访问两者；先读 `CurrentLand`，其值为负时再取 `currentLand` | ①两成员签名命中；②数值回退逻辑见源码，各自原生语义未知 |
| `FurthestUnlockedLand`、`visitedIslands` | 模组估计已到达的岛屿范围 | 解锁、访问、返航的全部原生规则 |
| `BiomeIndex`、`FurthestUnlockedTech` | 读取生态与已解锁科技进度 | 各生态科技解锁地点和确切门槛 |
| `realStartDateTime`、`reign` | 模组识别战役及换代关联状态 | 原生继承、失败与重置算法 |
| `PlayerAppearance`、君主／神器状态接口 | 读写外观、装备和锁定状态 | 所有状态是否、何时写盘及跨岛保留 |

① 本机签名核对命中 `CampaignSaveData` 目标成员；②源码访问及数值回退见 [CampaignPatches.cs#L60](src/Patches/CampaignPatches.cs#L60)，`SyncFromActiveSave`，以及 [ClassicBlockInjector.cs#L683](src/Patches/ClassicBlockInjector.cs#L683)，`ReadIsland`。签名不证明原生存档规则。
② 其他证据：[CampaignPatches.cs#L153](src/Patches/CampaignPatches.cs#L153)，`CampaignSaveApplyPatch`；[RulerPatches.cs](src/Patches/RulerPatches.cs)，`ApplyClassicRuler`、`CampaignCheckRulerAppearancePatch`；[ArtifactPatches.cs](src/Patches/ArtifactPatches.cs)，`RestoreProgress`、`RecordEquipment`。

② 三岛索引截断、最高三岛范围及相关缓存清理来自模组，不能据此断定原版只有三岛。
源码对 `CurrentLand` 与 `currentLand` 均为直接成员访问，后者是前者为负时的数值回退；不是通过反射或成员存在性探测实现的兼容分支。两成员签名已由本机核对命中，但签名不证明其原生状态语义。
③ 需求文档把经典五岛流程作为设计参考，但本文尚未用本机配置核实原版各模式岛屿数量。
④ 航行、返航、离岛期间的衰败、王冠丢失后的继承和保留规则，是后续独立核验项。
④ 当前证据也不能确认自动保存触发点、存档槽位、文件布局或云存档冲突处理。

## 5. 地图地块与内容生成

**职责（①／②）：** `LevelConfig`、`LevelLayout`、`LevelBlock` 和放置记录共同表达关卡配置、模板与坐标；签名核对命中布局生成、放置及合法性检查接口。模组通过这些接口插入或替换内容。

```mermaid
flowchart LR
    C[LevelConfig 配置] --- L[LevelLayout 布局]
    B[LevelBlock 模板] --- L
    L --- P[LevelBlockPlacement: block / position]
    B --- R[CanPlace / CountAtMax / 距离与侧向成员]
    P -. 实例化关系待核验 .-> O[场景建筑与交互对象]
```

实线表示②源码使用中可见的数据联系，不表示函数调用；虚线为④。
证据：[ClassicBlockInjector.cs](src/Patches/ClassicBlockInjector.cs)，`TryPlaceInLayout`、`BlockInterval`；
[SteedPoolPatches.cs](src/Patches/SteedPoolPatches.cs)，`CollectCandidates`、`GetPoolOrder`、`TryAddBlock`。

- ② `LevelLayout.Generate(LevelConfig)` 是坐骑、君主和神器布局补丁共同选择的完成边界。
- ② `layout` 保存放置记录，`blocks` 提供模板；模组读取 `placement.block` 与 `placement.position`。
- ② `LevelLayout.AddBlock` 调用带配置、模板、布尔参数和可空侧向参数；①布尔参数名为 `fromSharedPool`，其对原生放置及共享池处理的具体影响仍待核验。
- ① `LevelLayout.Generate(LevelConfig)`、`AddBlock` 相关重载及 `LevelBlock.CanPlace`／`CountAtMax` 签名命中；签名确认仅限包装层。
- ② `LevelBlock` 有侧向、距离、宽度相关访问。模组在 `TryPlaceInLayout` 内局部、临时绕过这些放置限制；原生调用的嵌套时序未知。
- ② `perCampaignSharedBlocks`、`perIslandSharedBlocks` 被模组用来给候选块分组排序。
- ④ 共享池名称暗示作用范围，但不能据此断言原版抽样、去重、耗尽或跨岛继承算法。

① `Level.GenerateInternal(LevelConfig, int)`、`Level.OnLevelLoaded(bool fromSave)`、`LevelLayout.Generate`／`AddBlock` 重载及 `LevelBlock` 相关目标签名命中；签名不还原嵌套调用顺序。
**边界：** 种子来源、随机权重、地形长度、门与营地间距、冲突消解和失败重试公式均未还原。
② 注入器会临时绕过 `CanPlace`／`CountAtMax`、放宽距离，甚至直接插入空隙放置记录。
这些兜底和安全距离属于模组算法；0.8× 缩放与跨生态雕像／神器补放也不是原版生成规则。
② 旧档补放路径表明模组把加载存档作为另一种处理入口；不足以证明所有原版读档都完全跳过生成。

## 6. Director：日历、昼夜与季节

**职责（①／②）：** 本机签名核对命中 `Director` 相关目标；模组读取天数／季节状态，并可从 `EnemyManager.director` 取得该对象。成员签名不证明时间推进和事件调用关系。
④ 将其理解为世界时间协调对象有助于阅读，但完整昼夜事件广播机制仍未确认。

| 可见状态 | 模组如何使用 | 证据边界 |
| --- | --- | --- |
| `TotalDaysInReign` | 天数读取的第一候选 | 不代表它必然等于所有敌袭计算用天数 |
| `CurrentIslandDays` | 第一候选无正值时回退，也参与波次上下文 | 与统治天数的起算、取整关系未知 |
| `CurrentDayForSpawning`、`_lastDayAdded` | 后续回退候选 | 不能把模组回退顺序当成原生时间推进算法 |
| `CurrentSeason` | 转成模组季节枚举 | 模组解析失败回退春季，不证明原版此时是春季 |

证据：[BloodMoonPatches.cs](src/Patches/BloodMoonPatches.cs)，`ReadActualDay`、`ReadCurrentSeason`；
[HudTelemetryModel.cs](src/Models/HudTelemetryModel.cs)，`Capture`、`ResolveDirector`。

② 本稿所读的每日调度 Hook 是 `EnemyManager.HandleOnDayStart`，不能写成已确认的 `Director` 调用链。
④ 日出／日落比例、季节长度、首次冬季日期、跨岛计时、暂停和倍速影响均待核验。
③ 需求文档中的冬季日期、猎物消失和农田停产描述只作历史参考，不作为已确认日历规则。
② HUD 的血月倒计时由模组模型提供；它不是原版未来调度表的直接读取。

## 7. EnemyManager：波次、血月与拆门反扑

**职责（①／②）：** 本机签名核对命中敌怪管理器的波次、每日开始与反扑相关目标；预制体接口 `GetPrefab` 目前只有②模组源码证据。模组通过这些接口读取或调整蓝图和调度状态，签名不恢复夜袭生成算法。

| 原版对象／方法 | 模组中的证据 | 能说明到哪一步 |
| --- | --- | --- |
| `EnemyManager.HandleOnDayStart` | Prefix／Postfix 同步并可能回写血月 | ②每日边界目标；原版内部如何裁决未知 |
| `GetEnemies(Wave, int, int, int, bool)`／`GetEnemies(Wave, bool)` | Postfix 取得并替换蓝图列表 | ①两种重载签名命中；参数含义与列表算法未知 |
| `Wave.type`、`spawnOnBothSides` | 模组分类波次、判断双侧 | ②可见元数据；不证明实际出怪顺序 |
| `EnemyBlueprint`、`EnemyType`、`GetPrefab` | 蓝图描述类型并解析预制体 | ②计划与资源联系；不证明最终实例一定生成 |
| `PortalDestroyed(Portal)`、`SpawnRetaliation` | 登记、消费模组反扑标记 | ①两个成员签名命中；不证明彼此调用关系 |
| `isRedMoon`、反扑队列／倒计时成员 | 模组读取或写入调度状态 | ②状态结构；原生转移条件和计时未知 |

① 本机签名核对命中 `EnemyManager` 的两种 `GetEnemies` 重载、`HandleOnDayStart`、`SpawnRetaliation`、`PortalDestroyed(Portal)`；②补丁边界见 [BloodMoonPatches.cs#L9](src/Patches/BloodMoonPatches.cs#L9)、[BloodMoonPatches.cs#L86](src/Patches/BloodMoonPatches.cs#L86) 与 [EnemyWavePoolPatches.cs#L83](src/Patches/EnemyWavePoolPatches.cs#L83)、[EnemyWavePoolPatches.cs#L189](src/Patches/EnemyWavePoolPatches.cs#L189)。这些是独立接口命中，不证明原生调用链。

② 源码引用 `Regular`、`BossWave`、`Retaliation`、`Recovery`、`PortalDefence`、`PortalProximity`、`EventWave` 等分类。
这些名称不能证明每个生态都会生成每类波次，也不能证明血月与某类波次严格一一对应。
④ 可提出“拆门事件与反扑调度相关”的关系假设；尚不能证明 `PortalDestroyed` 内部直接调用 `SpawnRetaliation`。
③ 旧开发记录提到 `Portal.HandleOnDeath`；本轮当前补丁检索未见该目标，不把它纳入已证实链路。

**边界：** 原版血月周期、夜袭预算、天数／岛屿倍率、怪物权重、双侧配额及反扑延迟均未确认。
② 三岛敌怪池转换、血月间隔、同日反扑去重、额外预制体查找和血量倍率属于模组处理。
③ “拆门当日反扑且次日不重复”是当前模组设计与待验收行为，不能扩写成所有原版版本的固定规则。
④ 敌人攻击／偷窃 AI、护甲、伤害、撤退、传送门防御和洞穴战斗不在这些 Hook 的证明范围内。

## 8. 城堡、科技与商店规划

**职责（①／②）：** 本机签名核对命中 `Castle` 相关目标；模组读取主城状态、从战役存档读取科技进度，并处理商店规划队列。签名不证明升级和规划算法。
升级支付、科技需求、队列和具体建筑实例属于不同层次，不能混为“升一级立即生成所有建筑”。

| 原版对象 | 模组依赖的关系 | 证据边界 |
| --- | --- | --- |
| `Castle.level`、`_payableUpgrade` | 主城等级及其自身升级组件 | ②可以区分主城升级与子建筑升级 |
| `CatchupToLevel(bool)`、`ReQueueAllBuildings` | 模组前后同步规则、清理队列 | ②目标边界；追级和重排的原生算法未知 |
| `noWorkshop`、`optionalShopType` | 工坊开关、可选商店类型 | ②成员使用；默认值与原生条件未知 |
| `PayableUpgrade.IsLocked`、`CanPay(Player)` | 补丁可收紧升级可用性 | ②存在锁定／支付检查，不证明实际扣费逻辑 |
| `requiresStoneTech`、`requiresIronTech` | 模组写入科技需求提示 | ②科技需求结构，原生门槛未复核 |
| `ShopPlanner.OnBorderUpdate`、`OnLevelLoaded` | 规划前清理不合模组门禁的队列项 | ②队列与边境／读档边界有关联 |
| `GetTechAgeForShop`、`PayableSidedShop.GetSidedShopType` | 商店科技查询与左右类型匹配 | ②可见查询结构；不知全部商店规则 |

证据：[CampaignPatches.cs](src/Patches/CampaignPatches.cs)，`ApplyCastleRules`、`ShopPlannerGatePatch`、`CastleUpgradeCapPatch`。
③ Windows 报告还记录商店方法的 `Nullable<Side>` 跳板问题及删除两个 Hook 的处理，属于兼容历史。
不能以旧 Hook 说明当前仍挂接 `QueueNewShopForPlacement`／`AttemptPlaceShop`。

**边界：** 主城 0～7 级、第一岛封顶、石器商店门禁及 6→7 要求，是当前模组规则，不能反推原版等级表。
④ 原版各生态升级价格、自动赠送建筑、科技地点、工坊／长矛／骑士开放条件，需要配置和运行补证。
② 存档科技值与场景主城等级分开读取，支持二者不是同一状态；跨岛永久性及重置例外仍需核验。

## 9. 经济、人口与自然生态

**职责（①／②）：** 本机签名核对命中 `Wallet` 与玩家相关目标；模组读取货币并统计场景人口组件和经济交互对象。接口签名不证明经济或人口机制。
人口“有这种类型”与“原版如何招募、转职、工作和产金”是两种证据问题。

| 对象／状态 | 当前可确认的结构 | 待验证机制 |
| --- | --- | --- |
| `Wallet.Coins`、`Gems`，`Player.coins`、`gems` | 模组读取玩家货币，后者作回退 | 掉落、拾取、溢出、丢失、共享与容量规则 |
| `Banker._stashedCoins` | 模组读取银行库存 | 存取钱、利息、时间点及被抢机制 |
| `Peasant`、`Worker`、`Archer`、`Farmer` | 模组统计活跃组件，分别展示平民／工匠／弓箭手／农夫 | 招募、领取工具、任务分配与收入算法 |
| `Pikeman`、`Berserker`、`Knight` | 同样有强类型计数入口 | 各生态是否存在、转职、装备、编队和退役 |
| `BeggarCamp`、`Merchant`、`Chest`、`PayableGemChest` | 模组作为 POI 扫描 | 刷新上限、交易产出、宝箱奖励和保存 |
| `Boat`、`PayableBoat`、`Hermit`、`Statue` | 模组识别场景交互类型 | 支付、乘船、改造、祝福效果及持续时间 |

证据：[HudTelemetryModel.cs](src/Models/HudTelemetryModel.cs)，`ResolveWallet`、`CapturePopulationCounts`、`ScanPoiTargets`。
② 人口计数依据活跃组件并按实例去重，是模组 HUD 口径，不等于原版权威人口总量或每位玩家所属人数。
② HUD 对利息有本地估算式；源码没有调用原版计息方法，因此不能拿该式证明原生银行利息。
② `Wallet.InfiniteMoney` 及补币逻辑被模组用于 F10 调试；无限资源不是原版正常经营规则。
③ 需求中的难民招募价格、营地人数上限、毁营条件、商人收益、银行利率和贤者改造表均待核验。
④ 兔／鹿刷新、草皮蔓延、森林砍伐、农作、捕鱼、季节停产与经济损失机制，当前片段不足以确认。

## 10. 君主、骑手、坐骑、神器与技能

**职责（①／②）：** 本机签名核对命中君主能力、坐骑、玩家与神器相关目标；模组源码据此访问玩家身份、坐骑和骑手视觉关系。类型成员签名不证明对象生命周期或技能算法。
`RulerAbility` 与 `SteedAbility` 分别提供君主和坐骑能力接口；神器使用装备及物品能力路径。

| 对象关系 | 当前证据 | 边界 |
| --- | --- | --- |
| `Player` ↔ `Steed` ↔ `Rider` | 模组访问坐骑的 `Rider`、`activeRider`、`riderAnchor` 及玩家 `_activeRider` | ②关系可见；注意坐骑的 `Rider` 被当成玩家引用，区别于 `Rider` 组件 |
| `RiderData`、`MonarchType` | 模组按模型取得骑手预制体、处理皮肤回退 | ②资源结构；各生态原生可用名单未确认 |
| `Steed.InitializeBiomeSpecificRulers`、`SetActiveRiderVisual(MonarchType)`、`SetMode(SteedMode, Player)` | 骑手初始化、视觉切换、换马的补丁边界 | ②接口目标；无法推出原生初始化的完整时序 |
| `RulerAbility.player` | 能力归属玩家，并可从骑手／坐骑层级寻找归属 | ②模组解析路径，不是唯一原生层级保证 |
| `RulerAbility` 生命周期与技能接口 | 本类声明 `Awake`／`OnEnable`／`OnDisable`／`Activate`／`CanActivate`／`CancelRulerAbility` | ①上述成员在 `RulerAbility` 本类声明命中；不证明内部固定状态机 |
| `SteedAbility` | 读取就绪、进行中、自动能力、冷却，调用 `Activate` | ②区分自动和主动能力；不知各坐骑实际参数 |
| `ItemBasedRulerAbility`、`ItemOfPower` | 当前装备、装备切换、激活、引导和动画事件接口 | ②神器能力路径；不是所有君主都自带神器 |
| `MiriamRulerAbility.Start()`、`ZangetsuRulerAbility.Start()`、`AlfredRulerAbility.Start()` | 三个具体子类声明的 Start 可选目标 | ①各自类型声明的无参数方法签名命中；不代表 `RulerAbility` 基类声明 Start，也不证明运行时 Hook 成功 |

① `RulerAbility` 本类声明命中 `Awake`、`OnEnable`、`OnDisable`、`Activate`、`CanActivate`、`CancelRulerAbility`；本类 `Start` 未命中。`MiriamRulerAbility`、`ZangetsuRulerAbility`、`AlfredRulerAbility` 各自声明 `Start()` 命中。② 模组反射目标仍需区分声明类型和是否实际绑定。
证据：[AbilityPatches.cs](src/Patches/AbilityPatches.cs)，`TargetMethods`、`BindRuler`、`BindSteed`、`ResolveRulerPlayer`；
[RulerPatches.cs#L465](src/Patches/RulerPatches.cs#L465)，`EnsureClassicSteedRiders`、`PrepareRiderAbilities`、`SteedSetModePatch`；
[ArtifactPatches.cs](src/Patches/ArtifactPatches.cs)，`EnsureArtifactHost`、`ItemOfPowerRewardPatch`、`ItemBasedRulerAbilitySetItemPatch`。
坐骑生成关联另见 [SteedPoolPatches.cs#L259](src/Patches/SteedPoolPatches.cs#L259)，`SteedPoolLayoutPatch`、`SteedPoolSpawnPatch`。

② `MiriamRulerAbility`、`GebelRulerAbility`、`ZangetsuRulerAbility`、`AlfredRulerAbility` 出现在能力目标查找中。
③ 冰霜、化蝠、战吼和神器特效的描述见 Windows 报告；当前本机效果、范围和持续时间没有补证。
② `UnlockNewRulerStatue`／`ChangeRulerShop` 有解救和付费切换目标；`ItemOfPowerReward`／`ChangeItemOfPowerShop` 有奖励和装备切换目标。
② 存档调用可见君主／神器锁定状态、玩家外观和装备字段；准确保存、恢复及交易顺序待核验。
② 冷却读取包含时间字段与状态检查；模组还会修复卡住的冷却，不能把修复逻辑当成原版收尾算法。
② 坐骑遥测读取 `Stamina` 等状态，但最大值有观察估算，不能据 HUD 推导原版耐力表。

**边界：** Q/W/E 独立槽、经典 Miriam 开局、跨生态骑手克隆、独立神器宿主及动画桥接均是模组安排。
② 第一岛的规则是模组尝试限制为基础马；布局替换资源缺失时可能保留原坐骑，不能概括为必然只有基础马。第二岛集中特色坐骑、三神器按三岛投放同样属于模组地图调整。
③ 需求中的技能秒数、伤害、坐骑收益与解谜费用均不作为原版数值依据。
④ 原生键鼠／手柄映射、完整技能优先级、碰撞、取消窗口和网络同步还需单独检查。

## 11. 本地双人

**职责（①接口签名命中）：** 签名核对命中玩家身份设置与 P2 状态变化目标；模组源码据此区分两位玩家并处理分屏重绑。

- ① `Player.SetupAsPlayer(int)` 成员签名命中；②源码声明其为补丁目标，补丁按参数 0／1 登记 P1／P2。签名不证明原生身份生命周期。
- ① `Game.P2StateChanged(bool)` 成员签名命中；②源码声明其为补丁目标，补丁逻辑设置模组过渡标志并在 Finalizer 更新缓存与分屏状态。签名不证明运行时绑定成功或原生调用顺序。
- ① `ItemBasedRulerAbility.OnP2JoinLeave(bool)` 成员签名命中；②源码声明其为补丁目标，跳过逻辑按模组自建经典宿主名称识别后拦截，不据此概括所有神器宿主行为。
- ② P2 遥测独立读取钱包、坐骑和能力；这支持独立组件状态的存在，不证明所有世界资源都独立。
- ③ Windows 报告将 P2 状态变化与加入／退出广播联系起来，但当前没有原版方法体确认其完整调用链。

证据：[AbilityPatches.cs](src/Patches/AbilityPatches.cs)，`P2StateChangedPatch`、`SetupAsPlayerPatch`；
[ArtifactPatches.cs](src/Patches/ArtifactPatches.cs)，`ArtifactP2JoinLeavePatch`；
[HudTelemetryModel.cs](src/Models/HudTelemetryModel.cs)，`CapturePlayerTwo`、`DetectSplitscreen`。

**边界：** P1 独占插件 Q/W/E、P2 骑手补齐、上下半屏统计与 F6/F7 都是模组策略。
④ 原版输入设备配对、暂停权、相机过渡、共同失败和复活条件未覆盖；本地双人证据不能推广为在线联机结论。

## 12. 难度配置、尚未覆盖项与 DLC 隔离边界

2026-12-14 在本机 loader 场景无输入读取原版规则。证据：`%TEMP%/ktc-t05b-4jHbIAOY/check-GNMuFK/closed.log`，构建及存档对照见 `IMPLEMENTATION_TASKS.md` T05b-1。诅咒对应 `VeryHard=4`，不是王冠或挑战模式。

| 字段 | 正常 Normal=2 | 艰难 Hard=3 | 诅咒 VeryHard=4 |
|---|---:|---:|---:|
| difficultyMultiplier | 1 | 1.35 | 2 |
| difficultyMultiplierBosses | 1 | 1 | 1.1 |
| difficultyMultiplierBBBCrushers | 0.5 | 1 | 1.1 |
| retaliationMultiplier | 1 | 1.15 | 1.25 |
| portalDefenseMultiplier | 1 | 1.25 | 1.75 |
| eventMultiplier | 1 | 1.15 | 1.25 |
| portalHealthAddition | 0 | 30 | 60 |
| levelSizeAddition | 0 | 16 | 32 |
| maskedTrollHealthAddition | 0 | 1 | 3 |
| BerryBushCount | 7 | 5 | 5 |
| FallingStoneToughTrollChance | 0.1 | 0.25 | 0.6 |
| BBBDefenseCooldown | 50 | 30 | 28 |
| allowAchievements | True | True | True |

`difficultyMultiplier=2` 不代表每波实际出场数翻倍。需在相同岛屿、天数和事件类型下分别统计蓝图计划数、实际出场数、同时在场峰值和触发次数。成就开关为真不证明平台已发放成就。

下列系统有些仅在需求或 POI 类型中出现，尚没有足够原版逻辑证据：
船只建造与航线、灯塔、离岛衰败、洞穴／炸弹与通关、王冠丢失与继承、贤者与雕像完整规则、野生动物与植被、敌我 AI 和伤害结算、教程、挑战模式、难度菜单输入前的默认选项与实际波次、在线联机及平台成就。

③ 模组设计意图是把玩法改动限制于经典战役，并让通用遥测覆盖其他生态。
② 多处经典守卫确实存在，但也有全局生命周期 Hook、HUD、玩家缓存与技能绑定路径。
因此只能说“有隔离意图和相应守卫，DLC 仍待回归”，不能承诺 DLC 100% 保持原版。
同名类型也可能被多个生态共用；跨生态资源的存在不意味着每个 DLC 的规则一致。

## 13. 优先待核验清单（供审阅与后续补证）

| 优先级 | 要核验的问题 | 下一步所需证据与可更新结论 |
| --- | --- | --- |
| P0 | 扩展接口签名覆盖 | 本轮已核对关键目标；其余具体类型或重载需按后续审阅重点补签名，签名只确认包装层接口 |
| P0 | 岛屿字段与存档入口 | 本次已确认目标成员签名命中；仍需通过运行证据核实存档变化和应用时点，不从签名推导行为 |
| P0 | 场景生成和读档关系 | 关键接口签名已命中；仍需用日志或运行观察核实分支与时序，不能仅凭签名补写 |
| P0 | Director 与敌袭接口 | 关键敌袭入口签名已命中；仍需运行证据核实状态变化，波次及季节算法继续列未知 |
| P1 | 原版主城、商店与科技表 | 核对等级枚举、科技配置和支付接口；取得配置或实测后再列价格与开放条件 |
| P1 | 原版人口和经济 | 核验招募、工具领取、生产、银行计息入口与相关配置，区分类型证据和行为证据 |
| P1 | 技能归属、生命周期与冷却 | 核对能力基类／子类声明、骑手层级、装备和动画接口，避免把候选 Hook 当成实际绑定 |
| P1 | 本地双人与 DLC 回归 | 检查加入退出、身份、钱包、坐骑、能力和存档；按经典及代表性 DLC 分别记录结果 |
| P2 | 未覆盖系统 | 按审阅重点扩展航行／衰败、继承、自然生态、战斗和终局证据，避免一次全量扫描 |

每次补证保留来源标记：签名只能确认接口形状，方法体、配置表和运行行为分别记录。
本稿当前结论是①关键包装层签名已命中，②对象结构可梳理；原生算法、精确数值与完整时序仍待核验。

## 附录：本次环境核验

本次使用稳定 SDK 8.0.428 构建 `net6` 目标。命令为 `& "$env:USERPROFILE\.dotnet-sdk-8\dotnet.exe" build .\KingdomThreeIslands.csproj -c Release -p:GameDir="<游戏目录>" --no-restore`；首次构建需先执行 restore。结果为 0 error、1 warning，警告是原生 `dobby.dll` 的 MSB3246。

运行环境为 BepInEx 6.0.0-be.793（构建提交 `dbc82f0`）、Unity 6000.3.8f1，生成 139 个 Interop DLL。部署文件与构建产物 SHA256 均为 `36bd6a046b6c5a03931890dcd1eeb1c4c169b48f05cdfa2d0684c8143832824c`。实际 `LogOutput.log` 第18行记录 runtime initialized，第19行记录 Chainloader；第12行有 `Class::Init` 替代签名 warning；第23／25行记录 `ComputeDimensions` 捕获异常并执行 Fallback。

运行只到主菜单，不构成玩法或原版行为验证。部署执行记录中，主存档与启动前备份的 SHA256 一致；这仅核对了该文件，未验证其他存档文件或未来保存时的持久化影响。日志中的 `Backfill`／`CloneInto` 也不单独证明是否写盘。另有本机 `Assembly-CSharp.dll` 签名清单核对，关键命中与证据边界见第1、3至7、10至11节；签名清单不作为仓库文件链接。
