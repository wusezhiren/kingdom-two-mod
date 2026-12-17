# 原版适配与复测

[文档库](README.md) · [配置格式](architecture.md) · [建筑清单](sites.md) · [实机验收](verification.md)

## 官方更新后先查哪里

| 现象 | 适配位置 | 交给通用模块的结果 |
|---|---|---|
| 资源改名、模板组件或预计算字段变化 | [LevelBlockReader](../../src/Adapters/LevelBlockReader.cs) 的各包 `Bind`、`ReadBlock`、`Measure` | `Pending(LeftOffset, Width)`，左侧相对锚点的偏移和正宽度；缺失返回 `null` |
| 模板未激活、预计算尺寸不可用 | 同一适配器的 `ReadGeometry` | 精灵局部边界与非触发盒的角点变换到模板根坐标，取 X 范围；空范围拒绝 |
| 地面、场景句柄、关卡宽度或边界坐标变化 | [LevelTerrainReader](../../src/Adapters/LevelTerrainReader.cs) 的 `TryRead` | 核对场景和生成状态，裁剪得到关卡局部 `Span`。未知坐标空间拒绝 |
| 模板重复请求或返航重复补放 | [TemplateRegistry](../../src/Campaigns/TemplateRegistry.cs)、[五岛补放](../../src/Models/FiveIslandBackfill.cs) | 先排除已释放奖励，再处理 `AwaitingTemplate`。`Present`、`Removed` 不触发读取。缓存只在本批测量有效 |
| 读档漏项、错岛、重名或位置漂移 | [SiteInventory](../../src/Campaigns/SiteInventory.cs)、[停用副本夹具](../../tests/island-scene-drill/BlockRestoreFixture.cs) | 对照已保存和实际恢复的完整点位集合。按稳定键核对，不依赖层级遍历顺序；交给规划器复查边界、障碍和顺序。只接受零新增 |
| 读回商人、营地或额外宝石箱 | [PrimaryBlockReader](../../src/Adapters/PrimaryBlockReader.cs)、[BlockInventory](../../src/Campaigns/BlockInventory.cs) | 按组件类型定位唯一主子对象，核对模板路径、相对位置、状态类型、宝石数量和已开箱证据。仅从可信模板取资源，不按存档路径加载 |
| 原版存档接口签名、版本或回调改变 | [SaveInterop](../../src/Patches/SaveInterop.cs)、[接口检查](../../tests/slot-trace/verify.ps1) | 重新核对当前游戏构建的签名、版本、调用顺序及槽位语义；独立检查写入条件 |

### 替换读取实现

1. 先核对本地游戏版本和对应 interop。若官方新增可靠的占地查询，在 `LevelBlockReader` 内优先调用；保持偏移、单位、正方向和根锚点契约。若只能拿到世界坐标，先转换并验证，不能直接当作局部坐标。
2. 通过 `registry.Register(kind, key, reader)` 注册一次；已由宿主解析的 `LevelBlock` 可用 `LevelBlockReader.Bind` 读取有效预计算尺寸。JSON 只引用受信任的处理器键。官方新增类型时，先核实 DLC 可用性、前置和资源，再实现相应适配器。不得把临时 Unity 引用保存到战役配置。
3. 只读测量不调用 `ComputeDimensions()`，不修改 `_dimensionsComputed`、缩放、碰撞体或解锁标志。缺少有效尺寸要中止整批。`TryMeasure` 的 `failedSite` 可定位实例；先检查资源和测量来源，再检查空间是否足够。
4. 跑 `tests/slot-trace/verify.ps1`。再以 `-p:IslandSceneDrill=true -p:TemplateDrillOnly=true` 单独构建，按[验收流程](verification.md)核对安装基线，用 Steam 菜单执行[模板夹具](../../tests/island-scene-drill/ClassicTemplateFixture.cs)。退出后恢复插件、配置并逐槽审计。该专用入口仅用于隔离验证。
5. 核对实例与读回时改用 `-p:IslandSceneDrill=true -p:BlockRestoreDrillOnly=true`。夹具在菜单中创建停用父物体，带父节点实例化模板，再按反序扫描子物体，测量父空间的实际占地。每轮销毁整棵临时层级。通过隔离 `CampaignSaveData.SetIsland` 内嵌带原生组件数据的 `IslandSaveData`，禁止将该数据交给场景加载器或正式存档。正式注册、自动序列化和衰败后的替换关系仍需另验。
6. 测场景切换用 `-p:IslandSceneDrill=true -p:AutoSceneDrill=true`，不指定 `*Only`。检查每站 `Scene drill PASS` 后都有 `Scene drill unloaded`，最后 `Timed scene complete routes=2 stops=18 synthetic=true`。首次到访 10 次、读回 8 次。场景保持非活动，独立的 2D 物理空间只启用测试触发盒，`Level` 与灯塔宿主停用。

## 基准记录：Steam build 27444405

资源前缀 `Prefabs/BlockPrefabs/`。下表是此版本的观测值，不是默认建筑宽度。三个模板都有 `LevelBlock`，本次均走 `geometry` 路径。

| 内容 ID | 资源 | 实例数 | 左偏移 | 宽度 |
|---|---|---:|---:|---:|
| `core.camp` | `BeggarCamp_Blocks` | 3 | -6 | 12 |
| `core.merchant` | `Merchant_Blocks` | 1 | -6 | 12 |
| `core.chest` | `GemChest_Blocks` | 1 | -6 | 12 |

夹具从第一岛筛出这五个点位，使用合成边界 `[-200,200]` 和两段障碍。实测 `Template drill PASS native=3 planned=5 repeat=0 syntheticTerrain=true`。模拟返航时明确四个现存点和一个已移除宝箱，空注册表也能得到零新增。只能证明模板读取、选址和给定状态下的去重。后续须在真实地形核对模板根缩放、实例碰撞范围、支付可达性、对象身份以及保存重载。

停用副本：`8EA00690` / `round-27a1256e16664bdf9659ba79ca4ca001`，父节点 X=80、横向缩放 2，实测 `placed=5 reloaded=5 returned=4 repeat=0`。`JsonUtility` → `Util.CompressData` → .NET gzip 解压 → `JsonUtility` → `GetIsland(0)`，两次修订校验均通过。独立的 `TrySaveToStream` 在同版本菜单测试中返回成功但解压后对象数不符；不要用它替代内嵌路径。

### 独立物理场景

`4B40B8E6` / `round-d8166db6c173432fb6912cd314a723bf`。旧的 `CreateScene` 路径出现 `MissingMethodException`。场景专用构建改用 `CreateScene_Injected`，只在同步调用时固定 UTF-16 名称，创建后验证场景名与活动场景句柄。每站分帧读取地面和占地、验证零补放、内嵌压缩读回，等异步卸载完成后核对旧引用已销毁。路线 `1→2→1→2→1→3→4→5→3`，四次离岛间隔为 20、1、0、19 天。灯塔状态为给定输入；合成地面不能确认实际生成时的 `_levelEdges` 空间或 `OnLevelLoaded` 先后顺序。

### 双路线全点位

`927C5C55`：每个战役各用一个运行 ID，场景按下表创建和异步卸载。对照 `nativeBlocks`、触发盒与 `RestoreExisting` 点位记录，核验修订、缩放、坐标与 `Item` 身份。返航记录反序送入 `TryRebuild`；只有整岛核对通过才交给 [IslandBlockStage](../../src/Adapters/IslandBlockStage.cs)。每条路线开局另把末项宝箱换成营地，应看到一次 `Scene rollback PASS` 且次帧残留为零。

| 站次（按岛号） | 停用原版实例数 | 输入 |
|---|---|---|
| 1→2→1→2→1→3→4→5→3 | 10、15、10、15、10、14、16、13、14 | 保留全部，石器在 2 |
| 1→3→1→3→1→2→4→5→2 | 10、15、9、12、9、14、16、13、11 | 首次离岛模拟开箱；有小门时各侧移除第一座，石器在 3 |

采石场和铁矿以未建 `PayableUpgrade.nextPrefab` 的 `EraUpgradeBuilding.techAge` 验证；普通门只接受 `Regular`。君主仅设置副本的 `rulerToUnlock`。希腊锤是 `Hephaestus` 的 `PlayerCargoPickedUp` 任务触发器；埃及两件神器按 `_rewardType` 区分。`69F59B81` 定位任务完成白屏为停用 `End_Game_Statue_WhiteOut_Widescreen` 的 `pixel`，宽 0.125 × 缩放 10000。测量只排除奖励下的这一特效，保留完整任务地块。药水屋核对商品 `ToolBerserker`。点位存的是验证用占地记录，未保存任务、支付、激活后的原生对象图或玩家状态。

### 五岛主子对象与状态

`92FD9F90` / `round-c07077213fdb4207bcc357fde448944c`。三个地块的根都没有 `Persistent`。各自的 `BeggarCamp`、`MerchantSpawner`、`Chest` 位于独立的 `CreateObject` 子对象上，`persistObject=true`、`serializeComponents=false`，资源路径能反查出同一路径的模板。树中另有草、地砖、难民等 `Persistent`，不能拿遍历到的首个对象代表点位。

商人和宝箱明确调用 `Persistent_IBehaviour_ApplyData` 与 `RetrieveData`；先把待恢复值设成相反的布尔值或多一颗宝石，再比较字段和原生返回对象。停用宝箱未执行 `Awake`，需要先绑定副本自身的 `Animator`、`Collider2D`、`SpriteRendererFX`。商人使用 `MerchantSpawnerData.hasSpawned`，宝石箱检查 `CurrencyType.Gems` 并读回 `ChestData.coins`。营地只核对主对象，无虚构组件。

十次内嵌读回：五岛初放与重建分别 5/5/4/4/4，开箱后返航 4/4/3/3/3。`uniqueID`、`ObjectData` 外壳与组件标签由夹具构造，`Island.State` 保存对照清单，组件内容来自原版接口。没有用 `GetID`、`SerializeObjects`、`TryPopObjectsToScene`，不能从这些结果推断原版会自动注册、保存并还原同一实例。

### 原生 ID 与 ObjectData

`E26C6333` / `round-fbf26c56ddca46949cc316d18495b71a` 探测停用副本。`CabinData.currencyType` 和 `SteedSpawnData.currency` 字段名不同，两种都需连同 `price`、`needsGems` 校验。石铁尚未建成时读取 `PayableUpgradeData.cooldown`。雕像的 `serializeComponents=true`，此时只观察到 `CRPCStamp`，不说明献祭状态已保存。狮鹫另有 `GriffinAnimHelperData`，火贤者另有 `PersistentMultiRouterSaveData`，必须校验附加组件在正确点位上且不重复。普通小门和三头犬在直接构造 `ObjectData` 时抛异常，该轮未通过。

`5498E053` / `round-85bf1f7f9b57488b9f06854c5c909471`：已将可正常构造的主对象纳入 [BlockInventory](../../src/Campaigns/BlockInventory.cs)。原生对象保存前按可信模板路径定位唯一子对象，完整批次先核对稳定键、占地、付款或冷却字段及组件标签，再捕获；读回按本次捕获的原生 ID 反序关联稳定键，不依赖对象顺序。每个岛的 `Block stream PASS` 同时核对对象 JSON、组件数量、修订和新指针。普通门、三头犬、实际付款和已激活状态继续排除在通过范围外。

`EB07C979` / `round-72d9a8688aff493e883798abd9460b4f`：停用副本上执行 `RecalcCache`、`RegisterPersistent`、`GetID`、`new IslandSaveData.ObjectData(child, false)`。构造器记录的是**直接父节点的局部坐标**，原地块根没有持久身份。即使 `serializeComponents=false`，三种主对象都会产生 `CRPCStamp/CRPCSaveData`，商人生成器与宝箱各多一个玩法组件。不能根据开关推断组件列表为空。

`6DD9C3D9` / `round-fe84498cc18543f5840e5dd032aa74fa`：在停用测试层级把主对象移到统一原点下，保持世界位置，再捕获原生对象。注册集合和双向 ID 表仅在菜单主线程同步调用期间换成临时空表，`finally` 恢复并核对三个引用。只在同一次捕获内关联原生 ID 和稳定键，不能假定重新注册的 ID 不变。对象反序写入，核对双向查询、路径、位置、组件与完整对象 JSON；十次读回共 39 条对象记录、48 条组件记录。未调用 `SerializeObjects`、`TryPopObjectsToScene` 或正式保存。
