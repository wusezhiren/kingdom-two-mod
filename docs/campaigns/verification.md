# 存档与验收

[索引](README.md) · [存档约束](../../AGENTS.md) · [实施看板](../../IMPLEMENTATION_TASKS.md) · [存档读回](../../src/Models/FiveIslandNativeProgress.cs)

1. 只能覆盖 UI 第一槽。自然选档映射、身份连续性、备份、写入守卫和失败恢复必须先验证。不得创建、替换、删除、隐藏或改变后槽，也不改全局格式、路径和原版默认选项。未知身份、回菜单和切场景应停止五岛行为。当前正式写入禁用。
2. 快照关联模式、运行 ID、槽、种子、难度和内容版本。进度包括当前岛、首访次序、科技、收集、时间、灯塔、奖励、清洞和结算。真实世界还需保存实际点位、对象组件、装备、玩家与任务状态；读档时禁止按新清单刷新旧世界。
3. 离线运行 `tests/slot-trace/verify.ps1`、`tests/first-slot-file-backup/Regression.csproj`、`tests/five-island-resume/Resume.csproj`。修改布局核对两条路线和极值种子；增加 DLC 核对重复键、未知引用、模板不可用、旧配置读回和双人交互。
4. 原生分级：Steam 菜单试航 `D8246291`；隔离副本 `2265D234` 两路线五档共 100 次记录头停靠；[原版衰败](decay.md)为隔离数据；[停用副本](adapters.md) `8EA00690` 读回合成组件，`92FD9F90` 读回原版商人生成器和宝箱组件。`HeadersOnly`、`WorldData` 分别只表示头和有载荷。必须加载可操作场景、交互、保存、退出、重启续玩、返航才能通过世界验收。
5. 真实功能先验证一岛生成和加载，再扩到五岛、双人及终局。退出后核对原插件与配置、十槽内容和可见性、共享字段及原版战役/挑战/DLC 行为；不得输出存档内容。只有整体哈希不足以证明隔离。

## 选档窗口连续性

从 `074B0C2E` 起，`ReadSlotMenu` 同时输出 `selectionRevision` 和 `panelBatch`。同一批次内才合并完整可见的标签；菜单实例改变或任何 `SaveDataPanel.Setup` 都分批，读取中途变化则整帧作废。新版审计不接受缺批次的旧日志。离线通过不证明原版自然列表已经实测；副本窗口仍单独检查。

## 临时完整档案与原生 I/O

`-p:ProfileDrill=true` 只用于受控 Steam 轮次。[ProfileFixture](../../tests/profile-drill/ProfileFixture.cs) 只接受 `%TEMP%/opencode/ktc-menu-trial-1217/profile-drill.txt` 中的轮次号（GUID N 格式）和启动前快照 SHA-256，可追加已核验旧备份 SHA-256。只接受五分钟内的新指令，输入取自该轮 `before/saves/Release/global-v35` 和可选的 `donor.gz`。后一模式只替换快照 `campaigns[0]` 的原始 UTF-8，十项身份须唯一，选中普通战役首项，当前岛须有修订和对象。这个测试输入只表示载入原版世界。

外部启动器核对 Steam 版本、插件/配置基线和现有文件清单，保持正式存档只读共享锁，退出后还原安装并逐槽及共享字段审计。未通过选择页验证的构建不能进行恢复轮次。`node tests/first-slot-recovery/scale.mjs --profile round-<32位小写十六进制>` 独立复核已结束的轮次，要求保存诊断与关卡共 20 个目标、十项按序配对、私有临时文件清理、正常退出、正式档案语义无变化。恢复轮次还校验旧清单、首项原始字节、双向替换，以及同批次的原版菜单心跳。

[ProfileDrill](../../tests/profile-drill/ProfileDrill.cs) 在 `MoveNext` 首次执行前替换单个迭代器的接收者；异步请求转发到独立写入端。全局 `Filer.agent` 与其目录只读。空文件名、无载荷、状态 `int.MaxValue` 的初始化调用每类只抑制一次。常规读取只走 `input`，写入只走 `output`，缺失不回退。第三个空目录供 [私有读写测试](../../tests/profile-drill/ProfileIo.cs) 检查漏拦截，跨越 8192 字节分块边界；读取后显式关闭原生流。此 interop 的 `Return<T>.value` 对值类型会二次装箱，测试只通过原生字段类型核验后的一次装箱读取。启动前临时指令、测试目录和安装步骤仅供专用构建使用。

`ABB38E9F` 选择页通过独立审计。恢复轮次的 [ProfileMenu](../../tests/profile-drill/ProfileMenu.cs) 通过原版菜单读取七个窗口，十个标签各至少一次完整落在视口内。退出时 Unity 报 `Menu.OnDisable` 空引用，整轮未通过；必须在返回游戏后重新验收。轮次号、已核对的范围和后续步骤见[实施看板](../../IMPLEMENTATION_TASKS.md)。

## 小门与三头犬停用副本

用 `-c Gate-Puzzle-Drill -p:IslandSceneDrill=true -p:BlockRestoreDrillOnly=true` 单独编译 [GatePuzzleFixture](../../tests/island-scene-drill/GatePuzzleFixture.cs)。在隔离注册表中检查普通关闭小门的生命值、队列和门状态，以及三头犬的谜题柱顺序、支付引用和未解谜状态。通过条件是两类都完成原生捕获、压缩读回、按 ID 匹配及重建，最终出现 `Inactive probe complete`。若出现 `Inactive probe blocked`，按 `stage` 定位。当前仅编译通过，未计入两条路线各 39 个已验主对象。

## 原版文件名与关卡观测

`-p:IslandSceneDrill=true -p:AutoSceneDrill=true -p:LevelObservation=true` 在菜单调用 [IslandFileTable](../../src/Adapters/IslandFileTable.cs)，只读原版已填充的 `fileProps`。核对版本、共享名和普通战役 `GetFilePropsForLand(slot, land, 0)`；槽号 0–9、岛号 0–10 正反序都须精确符合 `island-v35-c{slot}-l{land}`，表实例、版本和数量稳定。11 是文件表范围。副本写入测试在准备和提交时均须通过此检查。不能凭文件名推断 UI 映射或保存请求身份。

[专用观测](../../src/Patches/LevelObservation.cs) 增加 7 个 Postfix，保存诊断关闭时共 16 个。`save-trigger-return` 和 `island-save-return` 标记原生方法返回。仅列出普通战役文件表范围内的原生索引；其他请求只标 `scope=other`。启用保存诊断时还可见 `serialize-return` 和 `global-save-return`。这些记录不证明 UI 选择、请求身份或落盘成功。

[LevelWindow](../../src/Core/LevelWindow.cs) 比较活动关卡、地面、边界及注册表计数。`loaded-new` 后连续两帧一致才报 `StableNew`；`loaded-save` 和 `pop-ok` 两者均到达后才可能报 `StableRestore`。重复、失败及新建与读档混杂时作废。回调重入、暂停采样或几何变化不能提供连续两帧的证据。此窗口仅描述观测，不授权投放建筑。活动关卡尚需验证新建、恢复、退回和切槽的时序。

## 跨进程隔离读回

`-p:IslandSceneDrill=true -p:BlockRestoreDrillOnly=true` 下，[BlockRestoreFixture](../../tests/island-scene-drill/BlockRestoreFixture.cs) 先构造独立十槽数据，每条路线始终用同一个战役。每次压缩前后校验首项替换边界、全部已访岛的原生对象与组件、菜单投影和 `WorldData`。每岛开箱只拾取编号 1，五岛共余 14 颗。

[WorldTransfer](../../tests/island-scene-drill/WorldTransfer.cs) 仅在临时证据目录有新鲜 `world-transfer.txt` 时启用。第一进程用 `W <轮次N格式>` 以 `CreateNew` 导出第二条路线的合成数据；正常退出并完成审计后，由外部固定导出文件 SHA-256，第二进程用 `R <原轮次N格式> <大写SHA256>` 读回。两个进程使用同一专用 DLL，启动器须清理自己创建的指令文件。拒绝相同 PID、轮次或摘要错误、超限数据和不符的进度身份。不能将正式文件作为测试输入。

Steam `5404EA95`：`round-975f5662a704471e8142164ea3271b8a` → `round-00bbd00ce94649a3909dd7c80f47b994`。重启后按 `5→3→4→2→1` 重建 17 个停用主对象，拾取余下 14 颗，校验石、铁、五岛目标和终局进度读回。购买、清洞与结算由夹具给出，并未触发游戏支付或通关流程。十槽和共享字段审计通过；自然列表可见性待验。
