# 拉神法杖原生任务

Steam build 27444405 的 `RaSite` 关卡块与 `RaSiteObject` 重建模板都含两个镜位、一个雕像位、日照触发器和初始停用的法杖奖励。独立的 `Staff_Of_Ra_Blocks_Egypt` 只带领取台。旧试玩版的未领取凭据只能证明独立领取台存在，不能证明完成过任务。

## 本机复核

以下命令从仓库根目录运行。前三条只读本机 Unity 6000.3.8f1 资源和 IL2CPP 接口元数据。后两条分别使用内存替身和本机 interop 编译独立测试项目。

```powershell
node tests/ra-site/assets.cjs '^RaSite$'
node tests/ra-site/verify-assets.cjs
powershell -NoProfile -ExecutionPolicy Bypass -File tests/ra-site/cargo-metadata.ps1
dotnet run --project tests/ra-site/RaSite.csproj -c Release
dotnet build tests/ra-site/RaSite.csproj -c Release "-p:GameDir=C:/Program Files (x86)/Steam/steamapps/common/Kingdom Two Crowns"
```

资源验证逐项比对了生成、掉落和重建路径，三个 `PersistentId` 为 1、2、3。原生收件项目指向 `FreeRa` 的阶段 1，完成开关为关闭。游戏内 12:00 至 14:30 的时间窗通过 `TimeWindowPlacementActivator` 把项目连接到完成触发器。领取台启用器与保护组件共同指向任务阶段 3 和 `StaffOfRa`。运行时由原生组件处理这些事件。

## 携带与交付的持久化证据

Steam build 27444405 的 [cargo-metadata.ps1](cargo-metadata.ps1) 校验 36 个接口、资源字段顺序、货物枚举、掉落预制体与数据的双向引用。脚本不启动游戏，不读取玩家存档。旧测试岛提交 `b75900d` 仅找到法杖登记和绑定，未找到可用的三件货物恢复记录。

| 物件 | 资源 `Data.PlayerCargoData.ID` | 类型 `CargoType` | 启用变体 | 收件器 `PersistentId` |
| --- | --- | --- | --- | --- |
| 镜子 | 12 | `MirrorOfRa` = 6 | 否 | 1、2 |
| 雕像 | 11 | `StatueOfRa` = 7 | 否 | 3 |

玩家侧有 `Player.Persistent_IBehaviour_RetrieveData()` 与 `Persistent_IBehaviour_ApplyData(Object)`。候选载荷 `PlayerIslandData` 含三个整数 `playerId`、`carryingCargoDataID`、`carryingCargoVariant`。需要在隔离测试中核对原生返回类型、实际落盘字段、玩家归属，以及重启后的 `Player.CargoCarrier`、`IsCarryingCargo`、`CargoData.ID`、`CarryingCargoID` 和 `CarryingCargoVariant`。不要从类型枚举推导货物 ID，也不要猜测空货物或无变体的存档值。两面镜子共享数据，单靠 ID 无法区分初始位置。

收件器有 `PlayerCargoCollector.RetrieveData()` 与 `ApplyData(Object)`，候选载荷 `PlayerCargoCollectorSaveData.PlayerCargoCollectorState` 为整数。嵌套类型 `PlayerCargoCollector.State` 以静态 getter 提供 `Uncollected` 和 `Collected`，元数据不能证明数值或初值。祭坛的 `PersistentMultiRouterSaveData.Data` 是字节数组。尚未核实其编码及各收件器的实际载荷路径，不能直接按收件器编号取字节。应在原生恢复完成后逐项比对 `PersistentId`、`_expectedCargo`、`IsPlaced` 和项目总状态，另行核对日照、任务与奖励。

付款相关入口包含 `PlayerCargo.OnPayHandler(Player)` 和 `PlayerCargoCollector.OnPayHandler(Player)`。收件器还提供 `UsesPayment` 与 `OnTriggerEnter2D`，实际调用顺序仍需现场取证。只有核实地面、携带、交付三处总数和每次单件变更，并确认保存及重启结果一致后，才能开放对应操作。未验证时保留原检查点，不补发物件。

## 隔离宿主接线

首岛落位测试使用 `-p:RaSiteDrill=true` 定义 `RA_SITE_DRILL`。关闭时仍生成雷神谜题与独立领取台。开启时 `FiveIslandArtifactsPlan` 在当前运行中把首岛扩展为五个主对象，沿用原有战役配置和种子。预留阶段最多过滤 96 单位地砖上的植被，现场仍须重新测量并整批验收。布局回归可分别运行以下命令。

```powershell
dotnet run --project tests/artifacts/Artifacts.csproj -c Release
dotnet run --project tests/artifacts/Artifacts.csproj -c Release -p:RaSiteDrill=true
dotnet build tests/artifacts/Artifacts.csproj -c Release -p:RaSiteDrill=true "-p:GameDir=C:/Program Files (x86)/Steam/steamapps/common/Kingdom Two Crowns"
```

`FiveIslandArtifacts` 已在该开关下接入下述第一步。宿主在 `artifacts.Ready` 成立且尚未解除任何支付保护时调用 `artifacts.TryRaPlacement(out var site, out var cargo)`，取得新场景的祭坛与两个镜子、一尊雕像的副本。两面镜子按各自的点位编号排列，按坐标建收据时另行排序。该接口只适用于新开首岛。原 `FirstIslandTemplate(false)` 仍对应旧的独立领取台。

首轮祭坛实测记录为 548 单位地图、697 个障碍，18 块地砖经过预留，最终容量不足。旧的 `shortRight` 只计算初始排列的右侧缺口。新版在所有排列失败后记录 `freeLeft`、`freeRight`，分别列出含中心、边缘和障碍间距保护后的前五个净空宽度。地砖预留优先合并连续空间，货物按精灵边界、支付范围和排斥范围三者的并集落位。当前版本的货物支付半径为 1，排斥半径为 1.1。离线用例模拟了上述地图跨度和障碍数量，具体障碍坐标未记录，仍需实机复核。

第二轮实机地图跨度 551，重叠地砖 2 处，预留 11 块，过滤植被 102 次。现场复查 743 个障碍，左侧净空最大 9.11，右侧无净空，无法容纳宽 12.5 的祭坛或宽 10.10 的雷神谜题。预留现保留主区，再用剩余预算优先在营火另一侧选择独立可用区。模拟场景使用 4 单位宽的地砖，预留 24 块共 96 单位，在左右任一侧被完全阻挡时分别验证另一侧能容纳五个主对象。实际布局与地砖宽度仍以现场记录为准。

1. 仅在五岛独立身份、UI 第 1 槽映射、当前首岛、埃及 DLC 和隔离读写均已验证时调用 `FiveIslandRaSite.Load()`。使用返回的 `Site`、两份 `Mirror` 和一份 `Statue` 分别测量、预留和克隆。保留模板的局部高度和朝向，避免重复投放独立领取台。创建期间先阻止所有副本的 `Payable`，包括隐藏子物件，不修改模板。不要手动激活隐藏奖励。
2. 关卡可操作且主对象登记成功后，调用 `FiveIslandRaSite.Bind(level, site, cargo, verified)`。传入已认证的祭坛和地上货物副本。回访时还要核查场上、玩家携带、已经交付三处货物总数。绑定器要求两面镜子和一尊雕像，不会补发缺失物件。每次调用 `verified` 都要重新检查当前五岛会话、DLC、关卡、槽位和保存屏障。
3. 为已绑定对象安装原生选择、支付和领取前置守卫。只对 `IsControl(payment)` 返回真的目标使用 `Allows(payment, player, equipmentReady)`。返回假时阻止操作，返回真时继续原版检查。设备和玩家归属由宿主与 `FiveIslandArtifactsHost.Prepare(player, first, ItemOfPower.ItemType.StaffOfRa)` 核实。保留原生费用、锁、任务触发与奖励回调。
4. 守卫生效后调用一次 `ReleasePrerequisites()` 去除这轮克隆时的货物和收件器支付保护。完成交付、日照触发、原生任务状态和首槽任务记录均一致时，调用 `ReleaseReward(player, equipmentReady)`。它只去除临时支付保护，不授予物品。玩家交互时仍需按实际付款人再次运行守卫。场景或会话离开前调用 `Dispose()`，恢复保护。新掉落物或读档重建使用重新认证的对象重新绑定。
5. 宿主需为祭坛、两个同路径的独立镜子、雕像和奖励状态建立独立的检查点证据，区分地面、携带和已交付。旧独立领取台的两件神器凭据保持原含义。未核实原生任务初始化、实际交付与日照、装备特效、保存恢复和返航前，不能宣称该链路已实机通过。
