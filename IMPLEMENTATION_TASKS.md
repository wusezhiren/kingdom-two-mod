# 独立五岛战役实施看板

按功能查阅：[战役开发文档库](docs/campaigns/README.md)（需求编号、规则、建筑、装备、衰败、存档、验收和扩展方式）。

## 需求验收总表｜2026-12-18

### 当前限制｜暂停五岛实机回归

- 14:23 只读复核确认当前正式文件仍与同步后副本逐项一致。同步前后均可识别独立身份，但部分旧后槽身份未找到，无法解释为单纯重排。两份独立备份都保留，未启动游戏，未回写。界面可见性与进度归属待实证。
- 拉神祭坛已接入重启和返航时的重新绑定、原生收件状态与携带者核验。通过 651 项祭坛、370 项货物模拟及 36 项接口核验。旧版双轮记录两组均通过新验证器。当前 v4 仅能确认三件货物仍在原始位置，动态交付存档和手动付款未开放。详情见[货物核验](tests/ra-cargo/README.md)。

- 13:23 首轮在开场中断，原插件已还原。退出时的正式十槽与共享字段核对通过，解除锁后 Steam 下载了全局文件。再次核对未通过，尚未证实槽位可见性。已独立保留前后副本，没有回填。**暂勿使用下方历史试玩步骤**。详见[退出后云同步记录](docs/campaigns/verification.md#退出后云同步记录)。
- 已撤掉替代输入路径。当前启动器仍需正式开局预检通过，退出后增加解锁复核。离线回归及游戏接口编译通过。雷神锤自动双轮新增付款、两次可见落雷和领取后检查点核验，尚未实机跑通。拉神祭坛已增加搬运前后核验与检查点保护，手动交付、动态存取和领奖尚未开放。

### 首岛神器与续玩

- 新增雷神锤实际扣款、解谜、领取和领取后自然保存证据。已修复重启宿主挂载顺序，固定隔离样本恢复后两次可见落雷、20 秒原生冷却及再次保存通过。同版本完整双轮仍待完成，正式试玩固定版未升级。
- 全战役信息插件按用户草图改为透明无框、左右边缘箭头，补回测试岛 Q/W/E 冷却条，并增加按玩家设备切换的 LB/RB、LT/RT 两行提示。已通过界面及冷却设备独立检查，并检查本机 1920×1080 五岛截图。实体手柄、实机分屏和各 DLC 逐项验收待做。详见 [信息层说明](docs/campaigns/hud.md)。

- 固定试玩版已从独立五岛卡片开局，实机预留地砖并放置雷神锤和拉神法杖。两件未领取神器均进入自然保存并通过检查点审核。该固定版本付款仍受限，新增领取与装备修复尚在开发构建回归。
- 已修复原生重启找不到神器父节点的问题。`9C702083`、`9ECDD4BE` 隔离双轮均通过两件未领取神器的恢复与再保存。后者通过原生符文柱状态复核，但米莉娅姆绑定失败。详见[实测与验收条件](docs/campaigns/verification.md#首岛神器实测)。
- 独立试玩入口新开使用 `101F7603`。旧版续玩仍按来源轮次加载 `7B8DA7AD`。正式首槽写入保持关闭。

### 当前进度｜独立五岛卡片与隔离续玩

- **当前固定试玩版 `101F7603`** 已从五岛卡片新开、自然保存、独立进程恢复并再次保存。米莉娅姆两次施法的冰柱可见且冷却推进。两件神器均有空装备位，符文柱和雕像恢复原生交互判定，领奖仍受保护。两轮均恢复原插件，正式十槽和共享字段逐项一致。

- 双击[五岛首岛试玩.cmd](五岛首岛试玩.cmd)，等轮播停在五岛战役后手动确认难度、外观。正常退出并核验后使用[五岛续玩.cmd](五岛续玩.cmd)。正式首槽写入关闭。
- [实测记录](docs/campaigns/verification.md#独立卡片实测) 的 `94AF4902` 已验证五岛卡片确认、首槽备份、五岛配置生成、身份核验、控制、自动保存与重启。正常难度自动流程通过，五档各自的难度映射与错配拒绝已离线验证。两件神器未能落位，未完成其余四岛实玩、任务及终局验收。
- 下方 `24DBD3C1` 及更早记录使用官方经典入口，只作生成与保存实验依据。旧版不会作为当前试玩入口启动。

### 历史进度｜首岛可操作、自然保存与重启

- **可双击[五岛首岛试玩.cmd](五岛首岛试玩.cmd) 体验单人首岛**。保持 Steam 登录，先退出游戏，保持游戏在前台等自动进入。每次从头开始，请勿出海、切档或提前关闭脚本窗口。按 F6 看人数与地图。正常退出后等待插件还原及十槽核对。[试玩说明](docs/campaigns/verification.md#首岛试玩入口)
- **仅开发构建** 已接[跨岛](tests/profile-drill/ActiveTravel.cs)、[选岛和科技](tests/profile-drill/TravelHooks.cs)、[敌潮](src/Adapters/FiveIslandWaves.cs)与首次检查点冻结。统一回归通过，实际航行、回访、科技购买、怪物出场和新版重启仍待隔离实测。双击入口继续固定使用已实测的首岛版本。
- [隔离实测](docs/campaigns/verification.md#可玩首岛跨进程验证) 已从选择页进入真实首岛，原生生成 3 个营地、1 个商人、4 个箱子。单人可控制，三钻箱无需补发。自然保存后新进程从临时副本恢复，原生对象、五岛身份、玩法状态、未开三钻箱和 HUD 通过。先跨版本验证，再用同版本 `24DBD3C1` 正常难度复测。正式十槽和共享字段逐项对照无变化。两件神器因空间不足未落位。
- HUD 1.1.0 `15F5761E` 已安装。两轮均检测到人口、地图和中文字体，逐战役、分屏、实按快捷键和人口准确性仍需对照。冬季野猪保留，尚未实测过冬。
- [运行期单文件提交](src/Models/FirstSlotRuntimeStore.cs) 与[创建、回退](src/Models/FirstSlotCreationStore.cs) 已通过 100 个运行期和 50 个开档、回退合成场景。仍需生产环境的独占租约、重启认证与实际写入路由。**正式开档与写入保持关闭**。可玩实测限定为专用构建、临时目录和单个首岛，不能据此确认其他四岛、战役交互和结算。

### 上一阶段｜五岛首档隔离创建与跨进程重建

- **正式开档仍关闭**。[隔离开档](tests/profile-drill/ProfileCreation.cs) 已在游戏内核对 UI 第一槽、十个查询结果和 V35 文件表，复核私有备份后，在独立列表上调用一次原生创建。只将首项拼入临时结果。新运行 ID、八个主对象、三钻宝箱、旁车身份及重放拒绝均已验证。测试难度固定为 2，原版默认选项未变。
- [实测记录及复查命令](docs/campaigns/verification.md#隔离开档与首岛重建) 覆盖 `DD96EC84` 和 `8CFFFD15`。新游戏进程按前一版开档收据重建八个停用主对象。新版也完成独立开档、菜单返回与原版世界的自然保存。五轮退出后正式十槽和共享字段无变化，非日志差异为零，其中一次旧版菜单超时已单列。
- [世界对象校验](src/Models/FiveIslandWorldInventory.cs) 覆盖已访岛的稳定键、对象 ID、模板路径、水平位置、占地、组件、开箱和拆门记录。新增 72 项测试，五岛导出物逐岛位置漂移均被拒绝。开箱后保存及重载仍为内存模拟，拾取一颗后剩两颗，重复开箱无奖励。
- **待接入** 实际可操作关卡、完整玩家及任务状态、同一五岛会话的自然保存与重启续玩、正式首槽写入保护与中断恢复。隔离创建仍有同步停顿。两处神器点位只通过独立试排，未计入这八个主对象。

### 上一阶段｜首岛隔离场景与自然自动保存

- **五岛正式开档仍关闭**。Steam build 27444405，专用版 `62FF3DDC`。选择页 `round-5ecc9cdcf2ee4aa793d6e8f222aa2b53`（PID 19520）通过两条路线的停用副本演练。恢复 `round-949ee3e3e27a4f7eb56bf09aecf4947b`（PID 21324）通过 [独立检查](docs/campaigns/verification.md#自动保存与首槽重启) `--private-trace`。两轮均还原 DLL 与配置，正式十槽和共享字段逐项无变化，非日志差异 0。
- [首岛试排](docs/campaigns/sites.md) 原版恢复早期的地面看似稳定时，障碍物仍会移动。改为暂停后再连续采样。当前样本固定布局左侧差 31，64 个候选均装不下，最小建议左侧多 15。独立物理场景按建议向外取整，实测并放入 10 个停用原生对象，反序重建及卸载后原场景复核通过。没有改动原版地图。
- [保存观测](tests/profile-drill/ProfileSave.cs) 已在临时原版世界关联异步闭包、转发、任务和文件回读，确认全局调用先返回。整份临时输出影响九个后槽和共享字段，已拒绝。只在临时副本中拼接首项与逆向恢复通过。实际菜单返回使选档绑定失效，无法用作写入凭证。
- [五岛同岛保存](tests/first-slot-autosave/) 在 .NET 6 和 8 各通过 696 项同步检查及异步 50 组正常、23 组异常。还使用上述选择页的 Unity 导出物，模拟第 5 岛小门受伤与后槽、共享字段并发更新，验证只取首项及精确逆向恢复。仅生成内存候选。

### 已验证基线｜通用信息面板、首槽隔离与五岛试排

- [全战役人数与地图插件](docs/campaigns/hud.md)独立发布为 `KingdomCampaignHud.dll`，默认隐藏，F6 显隐、F7 收起地图、Shift+F7 翻页。11 类居民按对象去重。战役与官方 DLC 共用现场读取逻辑，含冬季野猪及战熊的不同标记。[冬季机制](docs/campaigns/balance.md#冬季野猪)保留，实际过冬和奖励待验。
- Windows Steam build 27444405，HUD `0B1E8B76`，隔离用五岛专用版 `7130A4DF`。临时开启显示的 `round-81fd6ae1a602430a846c3cd8a6d248aa`（PID 612）在原版世界完成单人绘制，日志确认人口三行、非空地图和支持中文的字体。原版返回后继续游戏、退出和 `--profile` 通过。七次滚动覆盖十槽，正式十项和共享字段无差异，测试结束时非日志差异 0。
- 同版本 `round-0515fe1f41e64d7683085d5126c88532` 确认默认隐藏，因失焦未发送按键，整轮未通过。退出还原与正式存档对照通过。离线测试含布局、32 项更新和绘制、47 项场景及玩家、11 项人口、25 项地标。实机按键、画面、人数准确性、分屏、挑战和各 DLC 逐项回归待验。
- 发布核验通过。`dist/KingdomCampaignHud.dll`、实测版、Release 和已安装文件一致，保留原插件与配置。[只读检查](tests/campaign-hud/readonly.ps1)核对 64 个游戏属性及 Unity 调用。统一回归、38 个备份场景、五档续玩与 `--campaign-tests` 通过。独立 HUD 编译零警告，常规五岛工程 `7DD04A3B` 保留一条既有 `MSB3246` 警告。
- [首槽与地形](docs/campaigns/verification.md) `round-046e115814b94858b684e103f8a4954a` 实测 UI 第 1 槽对应内部索引 0，返回使旧证据失效，重新进入同一世界后退出正常。稳定恢复后只读测量 10 个首岛模板。借用原版地图缺少边界，试排容量不足，假设左侧多 44 个局部单位才可排入并反序重建。仅适用于该测试布局，未改动地图。
- [小门与三头犬](docs/campaigns/verification.md#小门与三头犬停用副本) `--private-gates` 导出 `round-96df68ba5fee4195b4ffae6bb5e3209c`、重启 `round-ed4f785fe6e44f7a8a817764a9c82f5e`。两路线各 58 个主对象，其中 18 座小门。模拟拆除 8 座后重建 45 个对象，保留 10 座小门，余下 14 颗钻石只拾取一次。真实交互仍待验。
- 自然自动保存 `round-d5fcacb0a0404f7fbab26b0e0a674f5f` 与重启 `round-e220ad2765464966ab12e5b2b6e8a555`。移除可空参数跳板后，观察到原生保存与回调。**拒绝整份临时输出**，其余九项及共享字段均有变化。仅在临时副本拼入首项后原版世界跨进程恢复通过。正式十槽未写入。

### 本地接续点：完整档案隔离与原版菜单｜2026-12-17 16:03

- Steam build 27444405，`ProfileDrill` 专用版 `ABB38E9F`。`round-875436102f66491b8f0509405f70ffa5`（PID 11640）选择页通过：[私有 I/O](docs/campaigns/verification.md#临时完整档案与原生-io) 六路、十项身份按序配对、独立 `--profile` 审计通过。
- `round-a67c07483f67409c8bf4f89d4e9f8225`（PID 14196）只在**临时输入**中替换首项，逐槽对照为 `[0]`，共享字段无变化，`--check-startup main` 通过。载入的是旧备份中的原版世界。第 423 帧依次观察到 `cleared → pop-ok → game-loaded → loaded-save → campaign-applied`。原版选档菜单滚动 `0→2→4→6→8→9→0`，`--slot-windows` 在同一 `revision=13 / batch=11` 的七帧中覆盖十项，未确认选档。该结果验证标签和裁剪范围，尚未核实像素渲染和实际写入归属。
- **恢复轮次未整体验收**：在选档菜单中退出，`Player.log:3676` 出现 `Menu.OnDisable → SetMenuInput → ToggleMenuInputLayout` 空引用，启动器拒绝本轮。两轮均已恢复 DLL 和配置，非日志差异 0，正式十槽及共享字段逐项对照无变化。证据与外部启动器在 `%TEMP%/opencode/ktc-menu-trial-1217/`，不随项目提交。
- **下次先做**：在 [ProfileMenu](tests/profile-drill/ProfileMenu.cs) 走原版返回按钮及继续游戏流程，单独核对返回引起的选择版本变化，再退出。处理 [LevelObservation](src/Patches/LevelObservation.cs) 中 `campaign-applied` 清空同帧加载观测的问题；在核对活动首项及关卡身份后接入 `LevelTerrainReader.TrySampleActive / TryReadActive`，验证连续两帧稳定和实际地面。重新配对运行选择页与恢复轮次，要求 Unity 无异常且 `--profile` 独立审计通过。正式开档、保存和写入守卫尚未接通。
- 离线 `tests/slot-trace/verify.ps1` 全部通过，含活动地形投影、两种边界解释一致性、过期样本拒绝、停用夹具、两路线与五档难度；常规版 `8A3ADB14`、专用版 `ABB38E9F` 编译 0 错误，既有 `MSB3246` 一条。
- [首槽请求关联器](src/Core/FirstSlotRequestTrace.cs) 的 `tests/first-slot-request` 149 项离线检查通过。实机仍需取得独立的 UI 映射、调用边界、包装闭包和任务身份；匹配仅表示本地 API 正常返回。[小门与三头犬夹具](docs/campaigns/verification.md#小门与三头犬停用副本) 已编译，待实测原生捕获与重建。

### 关卡时间线与连续帧判定｜2026-12-17 15:14

- Steam build 27444405，`29EB932F` / `round-2dd7ec6612904062a5b2a71687090f59`，PID 18736。[关卡观测](docs/campaigns/verification.md#原版文件名与关卡观测) 16 个 Postfix 安装、两条隔离场景路线共 18 站、8 次返航和两次故障回滚通过，正常退出并恢复安装，非日志差异 0，逐槽 10/10 与共享字段无变化。`tests/slot-trace/verify.ps1` 全部通过，含加载与恢复正反序、重复事件、采样断帧和注册表变化。实机本轮停留在启动页，尚无活动关卡事件。

### 原生主对象扩展：科技、雕像、贤者和坐骑｜2026-12-17 14:41

- Steam build 27444405，`5498E053` / `round-85bf1f7f9b57488b9f06854c5c909471`，PID 15328。扩展停用副本主对象清单，包含两类科技的 `PayableUpgradeData.cooldown`、四类雕像的 `CRPCStamp`、六类贤者的 `CabinData` 与火贤者附加 `PersistentMultiRouterSaveData`、五类坐骑的 `SteedSpawnData`，并保留狮鹫的 `GriffinAnimHelperData`。两条路线各 39 个主对象，放置、反序原生 ID 读回、重建和返航均通过。此轮仅导出第二路线的 WorldData。[对象适配记录](docs/campaigns/adapters.md#原生-id-与-objectdata)
- 14:49 独立重启验收 `round-853c9b64f68d4d37af6859a7c9eb9ef9`，PID 18740。相同 DLL 读回前一进程的 `world-fixture.json`（SHA-256 `0E6898F6211D2FB0F9E9668B4A2175B08128354AB38F0FA625716F15920B99AA`）。`after/logs/LogOutput.log` 第 79 行确认五岛重建 34 个对象，拾取余下 14 颗，重复 0，结算为模拟事件。两轮均正常退出、安装恢复、十槽与共享字段审计通过，非日志差异 0。
- `E26C6333`、`D01D8C47` 先用于定位组件：三头犬和普通门直接构造 `ObjectData` 会抛异常，未将它们标记为已支持；本轮仅提交已通过的对象类型。实际付款、激活、任务状态和活动世界仍待验。

### 普通战役文件名表与观测安装｜2026-12-17 14:28

- Steam build 27444405，`D9DED5C2` / `round-40ee653921b34413a4cba17965def3cc`，PID 21016。原版表正反序 220 次查询，10 × 11 个普通战役名称逐个匹配；16 个只读 Postfix 安装通过。两路线 18 站、8 次返航、两次回滚通过，正常退出、原 DLL 与配置恢复，非日志差异 0，十槽及共享字段无变化。未进入活动关卡，不能据此推断加载顺序或实际写入归属。[验证范围](docs/campaigns/verification.md#原版文件名与关卡观测)
- `36923791` / `round-6a91654e2c4e4332bc31d63a6dfec7fc` 将已初始化的表换成空表，首项查询失败；已改为读取原表。常规 `7EB0E05A` 选档回归、38 个备份场景、原生副本版编译通过。

### 双路线全点位与整批回滚｜2026-12-17 14:09

- Steam build 27444405，`34A89159` / `round-ab3a095e953f44fe9df7b87872d62ad9` 先通过 58 个原版点位。排除任务白屏特效占地后，`39875FE9` / `round-876caac3e10346f5be1eb23bbfbdfcfa` 通过两路线各 68 个原版点位。`927C5C55` / `round-82131bba3087405694b9c980861430fc`（PID 19196）按建筑类型、稳定键、实测几何反序读回，18 站、8 次返航、18 次卸载、两次故障回滚均通过。[复测步骤](docs/campaigns/adapters.md#双路线全点位)。原 DLL 与配置已恢复，非日志差异 0，十个正式槽位与共享字段审计无变化。仅停用副本，离岛事件为模拟输入。
- 常规版 `074B0C2E`，`tests/slot-trace/verify.ps1` 通过：整批拒绝错配、已开箱和已毁小门返航去重、菜单重建及采样中途 Setup 隔离。面板可见性仍需原版菜单实测，正式写入未启用。

### 同一战役五岛连续读回和进程重启｜2026-12-17 13:42

- `D7F6C668` / `round-ef944778e81241aa911981d8ef80e387` 两条路线各 5 次首访、5 次返航。`5404EA95`（PID 15856 → 15980）通过[跨进程隔离读回](docs/campaigns/verification.md#跨进程隔离读回)，17 个主对象、14 颗剩余奖励、模拟科技购买和五岛结算。三轮正常退出、安装恢复、逐槽十项与共享字段无差异，非日志差异 0。正式开档与自然列表验收未完成。

### 原生注册与坐标读回｜2026-12-17 13:35

- Steam `EB07C979` / `round-72d9a8688aff493e883798abd9460b4f`（PID 18548）确认 `ObjectData(Persistent,false)` 保存直接父节点局部坐标，三种主对象均有 `CRPCStamp`；`6DD9C3D9` / `round-fe84498cc18543f5840e5dd032aa74fa`（PID 11400）统一原点、原生 ID 反查及五岛内嵌对象恢复通过，详见[适配记录](docs/campaigns/adapters.md#原生-id-与-objectdata)。两个进程已正常退出，安装还原，十槽与共享字段无差异，非日志差异 0。常规 Release `1C7E1FE8`，`tests/slot-trace/verify.ps1` 通过，包括错位营地及重复、缺失、外来 ID 拒绝。注册仅对临时表生效。

### 独立物理场景与返航｜2026-12-17 13:28

- Steam build 27444405，`4B40B8E6` / `round-d8166db6c173432fb6912cd314a723bf`，PID 6124。修复场景创建并切换到内嵌压缩读回。[复测步骤](docs/campaigns/adapters.md#独立物理场景)：5 岛 9 站、4 次恢复、9 次卸载，旧场景引用清除，十槽与共享字段无变化，非日志差异 0，原 DLL 与配置已恢复。仅验证合成触发盒、停用 Level、给定灯塔状态；未加载玩家世界。

### 五岛主子对象与原版组件读回｜2026-12-17 13:24

- Steam build 27444405，`-p:IslandSceneDrill=true -p:BlockRestoreDrillOnly=true`，`92FD9F90` / `round-c07077213fdb4207bcc357fde448944c`，PID 6852。[主对象适配](src/Adapters/PrimaryBlockReader.cs)区分地块、草、地砖、难民和玩法主对象；[子对象清单](src/Campaigns/BlockInventory.cs)核对位置、类型、路径、状态和开箱进度。五岛共 15 个难民营（每岛 3 个）、2 个商人生成器、5 个宝箱，放置 22 / 重建 22 / 模拟开箱后返航 17，十次内嵌读回通过。商人和宝箱原生 `ApplyData` 后核对实际字段及 `RetrieveData`，组件类型及边界见[适配文档](docs/campaigns/adapters.md)。测试用 `uniqueID` 并非游戏注册 ID，未触发真实开箱、生成商人或自动存档。
- 证据根 `%TEMP%/opencode/ktc-menu-trial-1217/`：`382F575C` / `round-40d5b564d3c74f3b81dc02e041b1dd73` 确认三个主组件均 `CreateObject` 且 `serializeComponents=false`；`1B5EFB93` / `round-83730ade687e4c32966919182f1104e3` 停用宝箱 `chest-apply` 抛 `Il2CppException`；`8C4C4605` / `round-8872573cd2cf4de09213ff78b58e7cf0` 补齐停用副本引用后通过。上述三轮和最终轮正常退出，DLL 与配置恢复，十槽及共享字段无变更，非日志差异 0。选档列表可见性待验。
- 常规 Release `5BBE5148`，`tests/slot-trace/verify.ps1` 完整通过，含两路线 × 五岛的漏项、路径改变、错误偏移、数量错误、商人状态回退、大小写不同的移除键拒绝；`tests/first-slot-file-backup` 38 场景、`tests/five-island-resume` 五档及 `node tests/first-slot-recovery/scale.mjs --campaign-tests` 通过。正式写入仍禁用。

### 第一岛模板副本落位与内嵌读回｜2026-12-17 13:09

- 第 06、09、10、13 项进展：Steam build 27444405，`-p:IslandSceneDrill=true -p:BlockRestoreDrillOnly=true`，`8EA00690` / `round-27a1256e16664bdf9659ba79ca4ca001`（PID 13652）。[专用夹具](tests/island-scene-drill/BlockRestoreFixture.cs)在停用父节点下放置三座难民营、商人和宝石箱，反序扫描，按[稳定键](src/Campaigns/SiteInventory.cs)核对局部坐标、实测几何、障碍与布局。隔离 `CampaignSaveData.SetIsland`、原版 JSON 与压缩、gzip 解压及 `GetIsland` 读回，首轮 5 对象/5 测试组件，模拟开箱后 4/4，各有一次修订且通过校验。销毁后重建 5 个，模拟 `1→2→1` 返回 4 个，零补放、零重复奖励。只有合成地面、停用副本和测试组件，未验实际支付、原生世界或重启续玩。
- 失败证据：`E969A842` / `round-5f18b68f77ab4b9d868b8ebc953f04f8` 独立流解码阶段 `Il2CppException`；`B424D272` / `round-0a648a8552c0495981b725134b38813b` 发现 `TrySaveToStream` 返回成功，gzip 解压后 `objects` 数量不符。改用上述内嵌路径。证据均在 `%TEMP%/opencode/ktc-menu-trial-1217/`；三轮均已恢复 `F5383CD8` 与 `0A7F1136`，非日志差异 0，逐槽 10/10 与共享字段无变化；未进入自然选档列表，可见性待验。
- 离线：`tests/slot-trace/verify.ps1` 通过，常规版 `EA5DB1C7`，0 错误、既有 MSB3246 一条；两路线 × 五岛新增键重复、跨运行、错岛、漏项、残留宝箱、占地冲突及漂移拒绝。`tests/first-slot-file-backup` 38 场景与 80 次停靠、`tests/five-island-resume` 五档及 `node tests/first-slot-recovery/scale.mjs --campaign-tests` 通过。
- **待验**：`Level.OnLevelLoaded`、`!Level.isGenerating`、`!IslandSaveData.poppingObjectsToScene`、真实地面与 `_levelEdges` 空间。阶段 0 正式写入禁用，首槽映射和后槽可见性仍需独立验收。

### 模块化与首批原版模板验证｜2026-12-17 12:16

- 常规版 `1B816FC1`：五岛预览已使用 [JSON 清单与规则](src/Campaigns/five-islands/)。`tests/slot-trace/verify.ps1` 核对 128 种子 × 两条路线 × 五岛，共 1,280 个结果与重构前一致；[两岛扩展示例](examples/two-islands/)与第三岛加药水屋的单文件覆盖、返航和配置摘要拒绝通过。首槽离线回归 38 场景、80 次进度读回、五档续玩回归通过。
- 第 06、09、13 项：[只读模板适配](docs/campaigns/adapters.md)。Steam build 27444405，初轮 `4BBE3BE4` / `round-49582b8f2de74b8693ed9b479bf0a29d` 无法取得有效难民营占地，拒绝整批。复用 `e132dac` 的几何测量并去掉模板回写和猜测宽度，`1C9835CD` / `round-aa1a2d08b1c54211b196aaada7c8a00f` 完成 3 种真实模板、5 个合成地形锚点、返航重复计划 0。两轮原 DLL 与配置均已恢复，十槽及共享字段审计无变化，非日志差异 0。
- 第 03、07 项：[原版衰败](docs/campaigns/decay.md)隔离计算 21 组通过。待真实岛屿加载、支付、返航保船和世界续玩实测。阶段 0 入口和首槽条件仍按下文执行。

### 本地接续点｜2026-12-17 02:43 后

- **已验收（隔离副本）**：`2265D234` 两轮 Steam 配对均通过；写入轮 `round-f9d669dcdc764df38b58749528c0e6a1`、重启轮 `round-e1e8d73af2f84992a07ece4591483348`。五档 × 两条路线逐站运行原版 `SetIsland`、压缩、解码和进度读回，共 100 次停靠；事务提交及拒绝重放、后九槽稳定、正式存档逐槽及共享字段审计通过，非日志差异 0，安装文件恢复。**这些对象只有岛屿记录头（`worldPayload=headersOnly`），不是可玩的世界，也不是游戏内保存/加载/续玩验收。**
- **已验收（菜单试航）**：常规 Release `D8246291`、Steam build 27444405，`round-814cdb7ec0354a998523f0d5d096637d`（PID 21260）。默认关闭 F8 预览时，从五岛难度页确认艰难进入不存档试航；第 2 岛手动停靠、返航第 1 岛、退出后重进、自动前进、改选正常难度和最小化失焦清理均通过。恢复后 UI 第 1 槽归档仍为原启动样本；十槽与数组外审计无变化，非日志差异 0，DLL `F5383CD8` 与配置 `0A7F1136` 已恢复。只证明菜单内存演示及其清理。
- **原生边界已定位（静态）**：Steam build 27444405 interop 中 `Level.GenerateCurrentConfig(int)`、`Level.LoadBlocksAndGenerate(LevelConfig,int)`、`Level.GenerateInternal(LevelConfig,int)`、`IslandSaveData.SerializeObjects(Nullable<int>)`、`TrySaveToStream(out byte[])`、`CreateFromStream(Stream)`、`_TryLoad(campaign,land,challenge,return)`、`TryPopObjectsToScene()` 可见。尚未验证生成配置如何由五岛身份选择；`SerializeObjects` 会追踪当前 campaign/loaded index 并调用原生 `IslandSaveData.Save(campaign,land,challenge)`，不应对普通运行中的游戏直接调用。
- **测试岛复用基线**：`origin/feat/test-island1-sandbox` 的 `e132dac`，见 `git show e132dac:PROGRESS.md` 和 `git show e132dac:TEST_ISLAND_PLAN.md`。经典第 1 岛 400 宽旧档，15:33 轮探测 148 项，实付 101 通过、0 失败、1 跳过，P2 两侧油桶实买；15:56 轮双人神器商店切换成功，君主技能 4 项、神器自测计 12 项通过。君主商店偶发不可选、Loki 目标死亡取消异常、新档 800 宽度仍待验证。迁移优先参考 `ClassicBlockInjector`、`SandboxShopPatches`、`RulerPatches`、`ArtifactPatches`、`SandboxCoopHarness` 及三组自测；按五岛身份启用，不能沿用经典岛号开关、全解锁或自动付费。
- **已移植（隔离构建）**：`src/Models/FiveIslandBackfill.cs` 沿用测试岛的占地扫描，按逻辑顺序从营地向外排布；明确区分待放、现存、已移除，拒绝缺状态和重叠兜底。`tests/native-slot-drill/NativeBackfill.cs` 读取地面、关卡宽度与边界，需由隔离夹具提供场景、坐标空间、障碍物和点位状态。仅编译通过，尚未在 Unity 调用或投放。`tests/slot-trace/verify.ps1` 通过（含两路线 × 五岛模拟选址、坐标换算、补放与返航）；.NET 6 首槽回归 38 场景、80 次离线停靠通过。常规 Release 仍为 `D8246291`。
- **下次从这里开始**：沿用测试岛原版生成后补放的流程。隔离场景中对照 `Level.OnLevelLoaded`、`!Level.isGenerating`、地面就绪和读档对象恢复顺序；核实 `_levelEdges` 的坐标空间，采集实际模板尺寸、场景占地和持久点位身份。先验证一岛能操作、保存非空对象与组件、重载后不重复投放，再扩到五岛。不要在生成期强塞地块或改森林计数（旧分支有 `AddScatteredObjects`、`SetupPlayerIDs` 越界记录）。首槽映射、真实备份及守卫、自然选档列表和后槽可见性、持久化续玩均未证实，正式写入保持禁用。

逐项实现 → 对照判据验收 → 阶段自测 → 修复并重跑 → 最终验收。每项记录命令或实机证据；只有实机判据满足才勾选。离线模型可先验证，部署依赖仍按下文阶段执行。

| 编号 | 需求与通过条件 | 当前证据 / 状态 |
| --- | --- | --- |
| 01 | 独立轮播、五档选择及返回；保留原版入口 | 菜单入口、难度确认后的不存档试航、返回与失焦清理已在 build 27444405 常规版实测；这不是战役开档，原版选档列表交互仍待验 |
| 02 | 首槽映射、备份、写入、重启续玩与恢复；后槽内容和可见性逐槽核对 | 实测首槽索引 0、十槽标签可见范围、返回失效和正常退出，原版私有副本定向恢复通过。正式五岛开档与保存归属待验 |
| 03 | 两条首访路线，4/5 岛门槛；取消、失败、返航不推进 | 离线规则、菜单手动返航和 100 次原生记录头航程往返已验；真实船只航行、取消/失败与世界读回未验 |
| 04 | 石器、铁器按第 2/4 座分配，可返航补购并保存 | 双路线实测停用采石场和铁矿、升级目标与返航位置；实际建设、付款及落盘待验 |
| 05 | 五岛主洞清完才结算一次，允许先清 5 岛 | 合成进度模型及 100 次记录头路线验证通过；无原生主洞目标检测或实机结算 |
| 06 | 各岛资源固定，点位新档随机、同档稳定，逐岛调长度和动线 | 双路线各 68 个点位停用落位通过，活动原版地形试排拒绝容量不足。独立五岛实际落位及动线待验 |
| 07 | 选岛地图锁定、火把、灯塔、每个收集图标独立同步 | T10c 进度、预览和副本恢复通过，待原版选岛界面接入 |
| 08 | 君主、坐骑、神器分别验证解锁、切换、技能、补做任务 | 2 岛猫车、火蜥蜴配置及预览通过；2.1～2.3 待实机接入 |
| 09 | 营地、商人、雕像、贤者、药水屋、强化塔和狂战士逐岛核对 | 已核对停用模板的营地、商人、雕像、贤者及药水屋商品；商人状态读回通过，实际生成、付费及升级待验 |
| 10 | 各岛额外钻石 3/3/4/4/5 仅发一次，其他经济与基线一致 | 停用副本重启拾取余下 14 颗无重复，双人并发离线通过。待核对原生掉落、冬季野猪、森林条件和经济 |
| 11 | 五档普通怪按首访倍率；第 3 座起混编；核对血月、反扑和性能 | 1680 个模拟波次预算与 Steam 示例显示通过，待实际怪种、出场与性能对照 |
| 12 | 本地双人输入、交易、分屏与全战役人数及地图插件 | [独立插件](docs/campaigns/hud.md)单人 Steam 绘制和离线快捷键、分屏通过。待实机核对按键、双人交易、技能和各 DLC |
| 13 | 阶段自测，复测部署候选并归档 | 首槽备份 38 场景、原版世界隔离恢复、两路线停用小门与跨进程重建通过，阶段 0 未结束 |
| 14 | 最终验收：同一候选版本，两条路线各跑新档→五岛→返航→重启续玩→结算，复查双人及原版逐槽对照 | 待 01～13 通过 |

### 2026-12-17｜菜单试航与原生航线读回边界

- 菜单内存试航已从五岛难度页确认键接入。常规 Release `D8246291F264A46C5097C8748BEA3F7109AB0C4BFD617443AAECE0A6DECADDC8` 在 Steam build 27444405 实测：艰难难度进入、手动 `1→2→1`、退出重开、自动前进至 3 岛、切回正常难度、最小化后关闭试航并返回轮播通过；默认 F8 诊断关闭。证据 `%TEMP%/opencode/ktc-menu-trial-1217/round-814cdb7ec0354a998523f0d5d096637d/`。这是 UI 内存演示，无原生航行、付款、保存或可玩岛屿加载。
- 同轮测试前后存档压缩文件 SHA-256 相同；原始文档检查返回 `writeAllowed=false`，两侧均为 10 项。逐槽审计 `changedIndices=[]`、数组外无变化；非日志差异 0。进程正常退出后安装 DLL `F5383CD8`、配置 `0A7F1136` 均还原。首次最小化脚本把控制台误认主窗口、测试中止；经 Unity 窗口身份核对后正常关闭并恢复。修正窗口识别后整轮复测通过。
- 专用构建 `2265D234` 在独立合成战役上按原版 `CampaignSaveData.SetIsland` 写首访岛记录，并逐站验证序列化、压缩、解压、重建和五岛进度标记。两路线 × 五档 × 每条十站 = 100 次停靠；菜单投影、科技、返航、开放门槛和最终结算标志通过，Steam 两轮均通过，证据位于 `%TEMP%/opencode/ktc-native-slots-1216/round-f9d669dcdc764df38b58749528c0e6a1/` 与 `round-e1e8d73af2f84992a07ece4591483348/`。本项仅生成 headers；所有岛屿 `savedWithRevisions/objects` 仍无可加载世界载荷。
- build 27444405 Interop 静态核对到 `Level.GenerateCurrentConfig(int)`、`LoadBlocksAndGenerate(LevelConfig,int)`、`GenerateInternal(LevelConfig,int)` 与岛屿保存／恢复入口；历史 build 27314101 的 native dump 显示 `Game` 在成功载入普通档后，对非 `isNew` 的 `CurrentIsland` 调用 `SetCurrentLand`，再调用 `TryPopObjectsToScene`。当前尚未证明新模式如何选配置、创建 scene 对象并安全保存；以上入口未被本轮调用。
- `tests/slot-trace/verify.ps1` 完整通过（输入、航线、地图、钻石、波次和注册回调检查；Release 0 错误、既有 MSB3246 一条）。`tests/first-slot-file-backup` 38 个场景通过（仅有 net6 生命周期提示）。Native 专用构建成功，0 错误、既有 MSB3246 一条。原版加载游戏地图、岛屿对象生成、玩法注入、真实开档/续玩及最终通关仍未实现或未验收。

### 2026-12-16｜原生序列化与首项定向替换

- `2CC466AC`，`round-cd1387602b9b4d00ad30bce82576bfc7`（PID 17604）→ `round-b7d058be389249f3abaa404ac97ba5b6`（PID 21444）。私有原生副本首次通过 `FirstSlotTransactionCoordinator`：协调器生成备份号，第二次核对后用该编号编码进度，任务读回后确认 `Committed`，同计划重放 `Rejected`。重启核对归档清单、回执、进度和两轮滚动均通过。正式逐槽与共享字段审计通过、非日志差异 0，安装版和配置恢复。会话仍是专用构建的模拟来源。

- `4052D503`，`round-fb9e22d75d444b0ebe7e15b358d44f78`（PID 8368）→ `round-75e1d5ea888d41ef9b0052909cffa935`（PID 3304）。两轮原版轮播切换 Hard → Normal → Hard 后旧确认作废，重新确认后副本写入、回执及重启原生读回均为 3。类型化面板校验、两组九窗口、`--restart-pair` 和 F9 清理通过；两轮非日志差异 0，正式十槽与共享字段审计通过，DLL 和配置复原。

- `464F090B`，`round-37cb82a475414e6292174b585862b368`（PID 20020）写入临时副本 → `round-cc0fcba32c3d4925bb41c9712b134a89`（PID 6616）重启后只读。第二个 Steam 进程使用前轮回执、原件与归档核对合成首项，原生查询十项，从 2 岛恢复、拒绝重发钻石，内存航行至 4 岛验证铁器和开放 5 岛。固定第 5 档。`scale.mjs --restart-pair` 独立对照 DLL、两个 PID、清单编号、进度摘要和九组隔离窗口，正例通过，同轮及错配轮次均拒绝。两次正式 10/10 和共享字段未变，非日志差异 0，安装版与配置复原。两次菜单副本均读取正式内存列表，不能据此断言替换后原版主场景的显示或续玩通过。
- `FirstSlotFileBackup.ObserveSides` 按目录实测目标岛文件，核对 11 个岛位和临时文件。`tests/first-slot-file-backup` 38 场景及 `scale.mjs --campaign-tests` 通过，包括新增 7 例：拒绝首槽旧岛、越界名和残留临时文件；第十槽独立岛文件保留。当前仅支持岛屿全部内嵌的覆盖演练。
- 中止记录：`63d15640`（PID 15316，`A8738603`）第三次 F8 后进程退出，Windows 记录 coreclr.dll 访问冲突，未定位到具体调用。撤下新增原生文件表查询，目录与文件名运行时核验仍待做。`3001e9ce`（PID 16864）确认页收到原生切页事件，预览清理 6→0，中止；随后增加 4 秒菜单和输入稳定检查。两轮均恢复原 DLL 和配置，非日志差异 0，逐槽审计通过。

- `round-f1d399c1e1e640be85420dc9b75c4cfc`，PID 13608，`781356D8`。临时测试目录的首槽备份通过 `FirstSlotFileBackup` 重开核验。使用同一操作号和备份号的合成五岛首项经私有 `DotNetAgent` 保存后读回。独立 `scale.mjs --native-copy` 按备份号重开归档，核实备份与启动原件相同，按操作号重开结果，验证 1→3→1→2、石器和钻石记录，双向定向替换和恢复通过。正式档案十项和共享字段未变，非日志差异 0。测试用私有实例不参与游戏自动存档。
- `--copy-windows` 对 `b7a090ab` 的初版检查因首次动画到达与快速返回的坐标相差 5 个画布单位而失败。两次快速返回横坐标都是 401，首尾可见和裁切集合一致。改为核对九次选中目标、方向、首尾完整与裁切集合、两次快速返回的坐标及同一选择版本。`b7a090ab` 复查和 `f1d399c1` 实测通过，局部窗口覆盖全部十项。F9 清理 6→0。原版主场景 `--slot-windows` 判据独立保留。

- `round-21961ed77ae049f983140deb74c98453`，PID 19116，`B5F810EE`。取得原生画布参考分辨率 460×260，隔离菜单事件后 Unity 异常消失。十项标签分别通过局部视口检查，首次与末次位置 394 和 401，边缘标签裁切不同。新增 `--copy-windows` 检查拒绝这轮，保留 `--slot-windows` 独立验收原版主场景。
- `round-7ca83830e1cc4761b11bd9f02f51a0fb`，PID 2716，`67FE67AE`。新建独立 `Filer.DotNetAgent`，仅向本轮临时目录的 `disk-<操作 ID>` 写入副本。原生任务返回 `0x48`，读回逐字节匹配、身份和剩余钻石编号正确，临时文件已清除，游戏使用的 agent 未改变。`node tests/first-slot-recovery/scale.mjs --native-copy round-7ca83830e1cc4761b11bd9f02f51a0fb` 独立进程验证操作号、进度、十项仅第 0 项变化、数组外未变、定向恢复及拒绝重放。副本首项是合成测试战役。正式档案 10/10 未变。并行读回占用主线程导致滚动采样超时，整轮未通过。

- Steam build 27314101，证据在 `%TEMP%/opencode/ktc-native-slots-1216/` 各轮的 `events.txt`、`after/logs/LogOutput.log` 和 `global-audit-after.json`。专用构建参数 `-p:NativeSlotDrill=true`，只对脱离已加载对象的副本操作。常规 Release 构建 `6517957A` 经 `tests/slot-trace/verify.ps1` 检查不含该测试代码。
- `round-0b270620ff8a4e43884b217833ebc74f`，PID 19848，`0205A8F3`。以十个合成战役和独立挑战项验证 `TryGetCampaign(i, 0)`、`JsonUtility`、`Util.CompressData` 和解压读回。只改首项标记，原生读回 10/10，后九项和共享字段逐字节一致。
- `0965f810`、`7bc83f3a`、`556ee972` 三轮均测到整档重编码后，后九项有一项字节变化，数组外字节一致。此差异来自内存副本，未判断语义变化，禁止直接提交整档重编码结果。菜单副本依次发现滚动列表未初始化、窗口校验中断、按钮选中空引用。`556ee972` 的 `UpdateSlots()` 已自动生成十个面板，标签、列表索引、面板索引、Setup 参数 10/10 相符，十项同屏，未证明滚动。
- `C183C7E7` 合成普通战役 5/5 通过原生序列化、压缩和读回。仅在合成对象测试 `customChallengeSettingsString` 载荷能否保留身份与五岛进度，尚未证实该字段在真实游戏中的兼容性。`tests/first-slot-file-backup` 通过 40 次停靠与异常身份、错槽、错误岛号等拒绝用例、38 个备份场景，`scale.mjs --campaign-tests` 跨进程回归通过。
- `tests/slot-trace/verify.ps1` 纳入 73 项波次观察检查。`WaveObservation` 显式区分普通、精英、高扩散与未知类别，未知主波阻止普通怪计数。真实怪种分类来源和实际出场仍待验证。
- `round-ec4878f26bee4790ab4573e7ba6e427b`，PID 20368，`0F7F2EB9`。启动前快照解压后 39,636,587 字节。十项原生查询都与当前内存投影唯一同序。`nativeExact=False`，整档重新序列化与原始文档的字节有差异。将变动的第 0 项定向拼回原始文档，再经游戏压缩、解压、原生读回，十项对应且复编码稳定。只核实副本格式及读写顺序，尚未验证游戏保存请求或落盘。两轮均恢复安装版，非日志差异 0，10 个战役及数组外字段均无变化。

### 2026-12-16｜双侧波次预算与 Steam 键盘试航

- `powershell -NoProfile -File tests/slot-trace/verify.ps1` 通过。Release `E6649383D3B7A0B8B2E994681EEA87082508118243E7DD85BC475D5C31EDAF1D`，0 错误，既有 MSB3246 一条。1680 个模拟波次覆盖五组规则、两条路线、返航和重载、普通夜、血月与反扑；另测同余数轮换、极大值、教程、非战斗及错误归属。`WaveObservation.Main` 未细分普通怪与精英，不能直接代入预算。
- Steam build 27314101，1920×1080，PID 7120：诊断配置 `EnableEntryPreview=true` 时，在启动选择页按三次 F8。Q/E 选岛，F8 确认，F9 退出；未手动选岛时 F8 仍前进一站。手柄 LB/RB 选岛、LT 确认仅模拟通过。共享键盘且无手柄时只给试航光标使用，不记给任一玩家。正式游戏技能键位不变。
- `1→2→1→3→4→5` 六张截图中，普通怪示例基线左 12 右 8，总数依次为 24、27、24、30、33、36。返航回 1 岛仍为 2/5，3 岛首次显示混编并开放 4 岛，4 岛出现铁器点并开放 5 岛，最后五处火把均点亮。F9 退出清理 6→0。证据 `%TEMP%/opencode/ktc-waves-1216/round-f88963fb1b644b09b5f98c3a87cf965a/route-review.png`、`events.txt`、`global-audit-after.json`。只验证启动页预览，未开档。
- 同目录前四轮：`fb5b4f0a` 脚本索引误拒；`1967df84` 观察到两个 ID 同时等待设备，失焦清理 6→0，最小化后核实原窗口并手动正常退出及恢复；`93c3cbba` 绘制异常，改用叠加 GUI.Box；`c663fbd3` 按 W 触发原版切页通知关闭预览，试航确认改为 F8 后复测通过。五轮均有前后快照，10/10 条目无变化、数组外无变化、非日志差异 0。已核实安装目录恢复轮播版 `F5383CD8`、配置 `0A7F1136`，游戏进程 0。

### 2026-12-16｜手动试航与双人确认（早期离线记录）

- 早期 Release 构建 `415E7109F71592D67AE524BCDD43C92B84F20D85134CB3AEF151F6547E292C4B`，`powershell -NoProfile -File tests/slot-trace/verify.ps1` 通过，0 错误、1 条 MSB3246。试航复测以本页上方 E6649383 为准。
- 键盘和两只模拟手柄通过 `1→3→1→2→4→5`。覆盖选择未确认、4/5 提前登岛被拒、长按 LT 60 帧、同时按键、错帧代确认及断开重连。只有最后移动光标的玩家可以确认，设备分配改变后需重新选岛。
- 实机待核：启动页实际分配的 Rewired ID、手柄输入与原版菜单冲突、不同分辨率下的提示和地图显示；首槽写入映射仍待实证。

### 2026-12-16｜保存读回验收

- `VerifyReplacement` 在临时副本签发回执前核对目标条目变化、其余条目与共享字段、预期摘要、战役身份及进度有效性。测试约定 UI 第 1 槽对应数组首项，不作为实机映射证据。
- 复测顺序：设置 `$env:DOTNET="$HOME/.dotnet-sdk-8/dotnet.exe"`，运行 `& $env:DOTNET run --project tests/first-slot-file-backup -c Release --roll-forward Major --no-restore`，通过后执行 `node tests/first-slot-recovery/scale.mjs --campaign-tests`。38 个备份场景、拼接校验、五档跨进程读回及 `skip-write` 均通过。模拟写入返回却未更新目标时，原件及解压后的各槽保持一致，不生成成功回执和续玩身份，拒绝重发及续玩。
- 常规 `tests/slot-trace/verify.ps1` 已纳入双人输入、航行、地图与宝石箱回归。首槽副本测试仍按上一条独立执行。

### 2026-12-16｜选岛信息、双人开箱与本轮构建验收

- SDK 8.0.428 `run --project tests/five-island-voyage -c Release --no-restore`：464 项航行规则、640 张逻辑地图、F8 路线循环通过。新增按岛校验图标集合，区分可选、登岛和灯塔；只解锁猫车时火蜥蜴仍未解锁，灯塔损坏不清空收集记录。F8 以文字和颜色演示，离开二岛时的猫车和灯塔状态为示例输入。
- 五岛首次开箱合计 19 颗，返航读档不重发。100 轮双人并发模拟通过：同箱一次发放、同颗唯一拾取、不同颗均保留；拒绝跨战役、越界和未开箱已有拾取的记录。仅验证共享进度引用上的状态更新，原生掉落、钱包及丢失／寄存仍待实机。
- `run --project tests/first-slot-file-backup -c Release --roll-forward Major --no-restore` 38 个场景及拼接校验通过。`node tests/first-slot-recovery/scale.mjs --campaign-tests` 五档临时副本跨进程读回通过：二岛猫车、灯塔、开箱及拾取编号 1 后剩余编号 0、2 均正确。
- `tests/slot-trace/verify.ps1` 构建 SHA256 `C622202A35CEE9F823D04DC41C0BEBD12088C32324D6A1D711AD52F7EA18F33B`，0 错误、1 条 MSB3246；47 项配对检查、入口、保存观察和注册回归通过。本轮未部署，未写游戏存档。下一项实机依赖仍是 T06d-3d，最终验收未通过。

### 2026-12-16｜手柄输入与预览

- SDK 8.0.428 `run --project tests/five-island-controls -c Release` 25 项通过。含两路模拟 Rewired 设备、键盘切换、120 帧长按、LT 抖动、重连及手柄归属冲突。F8 预览按 Rewired ID 显示按键提示、三项输入次数和奔跑状态。
- `tests/slot-trace/verify.ps1` 通过：47 项配对检查、入口与卸载回归、保存观察及编译产物检查。构建 `810EBEE6`，0 错误、1 条 MSB3246。真实手柄与技能仍待验。

### 2026-12-16｜航线、布局、第二岛猫车自测

- 使用 `$HOME/.dotnet-sdk-8/dotnet.exe`（8.0.428）。`run --project tests/five-island-voyage -c Release --no-restore`：464 项规则检查、128 种子 × 5 岛布局、F8 两条路线预览循环通过。68 个逻辑点位均观察到跨种子变化。两种首访顺序下，第二岛都显示猫车和火蜥蜴，坐标一致。本机 `SteedType` 确认有 `CatCart`、`Lizard`。
- `run --project tests/first-slot-file-backup -c Release --roll-forward Major --no-restore`：38 个场景及拼接校验通过。设置 `$env:DOTNET="$HOME/.dotnet-sdk-8/dotnet.exe"` 后执行 `node tests/first-slot-recovery/scale.mjs --campaign-tests`：五档临时副本均通过；新进程读回 `1→3→1→2` 的石器购买与归属、混编判定、五岛布局摘要。进度 v2 拒绝缺少首访序号的 v1 测试档。
- `build KingdomThreeIslands.csproj -c Release -p:GameDir="<游戏目录>" --no-restore`：0 错误、1 条 MSB3246 警告。F8 为内存路线预览，未部署本轮构建。实机待验：首槽映射、原生落位、猫车独立解锁与冲刺、坐骑换乘、重启续玩、实际波次及完整结算。本轮未操作真实游戏存档。

## 用户澄清：测试范围与正式玩法分开

- “只覆盖第一个存档”是对开发实测的限制，不是要求正式版强制占用第 1 槽。正式版需求是保留原版选档体验，不影响其他存档。
- 当前项目存储硬约束仍限 UI 第 1 槽；正式版多槽写入尚未放行。测试仅可在首槽映射、身份、备份及写入守卫核实后覆盖 UI 第 1 槽，绝不改动后槽。该澄清不是其他槽位的写入授权。

## 最新进度｜2026-12-16

阶段 0 进行中。Steam build 27314101；安装版为轮播预览 `F5383CD8`，最新试航构建 `E6649383` 仅临测。早期已实测五档悬停高亮和返回重开、启动选择器 → 原版正常难度 → ↑ 返回、F8 三步预览失焦清理。`F3BB5E88` 临测已排除常驻网络管理器导致的误拒（T08b-6）。13 项注册通过，但原版跳过保存也能返回 `0x48`（T08c-7–9）。

下一步：核实本机不触发开档的原版选档路径，对照列表滚动与快速切回（T06d-3d），再验证 UI 第 1 槽真实写入映射与请求归属。每轮单独建立备份和同步基线。入口选择 → 备份 → 模拟首存 → 独立进程读回 → 定向恢复仅在临时副本通过（T07b-19、T08a-3）。开档仍禁用，游戏内首存和重启续玩待验。

## 历史暂停记录｜2026-12-15

**已恢复。T06d-3c 首页可见遮挡对照通过，下一项为原版存档列表可见性。** 下列为暂停时的现场记录。仍处阶段 0，独立五岛战役还不能正式开档。

- 暂停现场：后台任务已停止，游戏进程 0。最后的无入口画面对照只做了准备，未启动游戏、未修改部署。已核对安装 DLL `492853A2`、配置 `5CAA7693`，显示入口开启，快捷键和 F8 预览关闭。
- 游戏当前安装：`492853A2` 为文字展示版，没有悬停交互。工作区 `bin/Release/net6.0/KingdomThreeIslands.dll` 为 `EB8022E8` 悬停实测版，未常驻安装。最新源码另含只读面板统计，隔离构建 `E2C3C702`，两项复核修正通过，尚未实机验证。三者不可混用。
- 已实测（1920×1080）：五岛入口无需 F8，停留 700 ms 展开；五档中文齐全，正常→艰难→正常→返回通过。失焦收起、恢复不自动重开、再悬停打开通过。切入原版正常难度页后面板消失。证据见 T06d-2、T06d-3a/b。
- 存档：上述成功轮次 10 个战役条目及数组外语义无变化，非日志差异 0。未创建或覆盖战役。只允许 UI 第 1 槽；读取侧证据不能授权写入，真实写入适配器仍禁用。后槽实际可见性未验。
- 恢复顺序：① 从 T06d-3c 继续，用同分辨率无入口首页对照右上区域是否遮挡其他控件；`%TEMP%/ktc-cover-mjqiaJS2/` 仅有准备材料，不是实测证据。② 在原版自然显示列表时验证滚动与后槽可见性，不从难度页盲目确认。③ 验证首槽写入映射、请求归属、备份与定向恢复，再接独立战役身份、难度、开局与续玩。④ 五岛航行与波次模型仅离线验证；实际玩法迁移、双人和 HUD 回归未完成。


## 顺序执行清单（按下文各阶段详细要求验收）

逐项执行，失败先修复再复测；未验证不得勾选。离线回归使用 Git Bash + .NET 8：`bash tests/first-slot/run.sh`。测试使用当前源码副本和合成数据，不启动游戏。阻塞项不得通过假定映射或使用用户存档绕过。

- [x] T01 固化并复跑首槽离线测试：写入策略 35/35、事务套件正常退出、原生结果 65,552 次判定、全局文档 61/61。仅证明离线行为。
- [x] T02 编译当前插件：SDK 8.0.428，Release net6.0，0 错误、1 条已有 MSB3246；未部署。
- [x] T03a 复核归档 phase0-slot-ui.log：SHA-256 与下文记录一致，Save Slot 1 的 listIndex、panelSlotIndex、sameInstanceSetupArg 均为 0。仅 UI 层证据，不授予写入权限。
- [x] T03b-1 复核 `slot-follow-UAo7FI`：当前游戏输入 5/5、证据清单 12/12 哈希匹配。新增 `UiPanelObservation` 与 `SlotMapping` 对照测试，前者被拒绝。策略 36/36、事务 74/74、结果判定 65,552 次、全局比较 61/61 通过；Release 0 错误、1 条 MSB3246。仅离线验证，未部署。
- [x] T03b-2a 九目标诊断实机启动：2026-12-14 Steam Action 3，PID 15280，部署 DLL SHA-256 `b0668c18a21bac8f35ab8b144fe0e03027b8adb27f8fdbc2f9bf5854bada851d`。9 个目标各 1 个 Postfix，other=0；仅到 loader，正常关闭后 gameCount=0，日志未见 Error/Fatal/Exception。`%TEMP%/ktc-nine-4VOC3vK3/` 的 saves 与 check-KxchOB/after 排除两份 Unity 日志逐文件一致，global-audit 返回长度 10/10、changedIndices=[]、outsideChanged=false。仅为启动验证，不证明菜单事件、可见性或持久化映射。
- [x] T03b-2b 读取侧：已有实机 Save Slot 1 → Setup(0)；当前构建静态链 Setup → ResetUI(false) → TryGetCampaign(_slotIndex, 0) → GetCampaign → 有效下标 campaigns[0]。普通分支超出范围或元素 null 返回无对象。UpdateSlots 第一轮跳过空项，第二轮重新按面板序号 Setup，不能假定两轮序号相同。证据 `%TEMP%/T03b-2b-m1MyMZ/native.txt` 105–213、807–810、889–1106、1420–1432，输入 5 项、归档 11 项哈希核对通过。
- [x] T03b-2c-1 分层结果静态核对：槽面板 LoadCampaign=2 → 菜单 MainResult.LoadCampaign=3；Game.Result 的 3 是 RestartCampaign，6 才是 LoadCampaign。Director 的普通创建要求 _currentChallenge==0，并以共享索引调用 CreateNewCampaign(index,0)。ForceLoadSlot 也可改写共享索引；面板状态 0 既可能是返回，也可能是选择当前战役，不能视作索引清空。证据 `%TEMP%/T03write-Y2SItE/`，归档 13 项、输入 5 项哈希核对通过。
- [x] T03b-2c-2 原版结果转换（静态）：菜单 LoadCampaign(3) → Game.LoadCampaign(6)，Director 清挑战并切换当前索引；菜单 RestartCampaign(1) → Game.RestartCampaign(3)，普通分支直接创建。证据 `%TEMP%/T03result-keVwUw/native.txt` 6958–7028、32905–33126；输入 5 项、归档 13 项、复算清单 3 项哈希核对通过。不得将加载强制改接重开。
- [x] T03b-2c-3a 静态分支核对：`%TEMP%/T03result-keVwUw/native.txt` 28412–28495 处查询返回假后重读当前战役及挑战再创建；30931–30946、31189–31194、31358–31481 处是加载失败响应为 2、缓存挑战为 0 后的恢复创建。后者不是普通空槽入口。切槽可能扩容，查询失败不能区分越界与有效空位。
- [x] T03b-2c-3b 离线空槽守卫：普通创建要求独立空槽证据、外部已证范围、原生索引、上下文、非空请求 ID 匹配且挑战为 0。`bash tests/first-slot/run.sh` 复跑通过：策略 77、事务 90、原生结果判定 65,552、全局文档 61、备份覆盖 61。合成测试中错误请求未调用备份或提交。
- [x] T03b-2c-3c-1 首槽面板只读采样已编译：标签为 Save Slot 1 且 Setup 参数、面板索引、菜单列表位置一致时，从 `_loaded.campaigns` 读取 `firstPanelElement`。`outside-list` 表示该位置不在当前列表，`null-reference` 表示范围内空引用，`present` 仅表示存在对象，读数不可靠时为 `unknown`。均不授权写入。`tests/slot-trace/verify.ps1` 通过，9 个回调，Release SHA-256 `D13C6B0D586F5CA7F81299336F96AAA87A7598C822F255C0A452E4314B7B4B3A`，已部署。
- [x] T03b-2c-3c-1a 2026-12-14 Steam Action 5（PID 13444），仅 loader 无输入。9 个目标各 1 个 Postfix、其他补丁记录 0，预览默认关闭，日志无 Error/Fatal/Exception。正常退出后游戏进程 0，非日志文件一致，global-audit 10/10，`changedIndices=[]`、`outsideChanged=false`。证据 `%TEMP%/ktc-panel-AoaxpfxO/check-YCQrEg/closed.log` 与 `after/`。未进入存档面板，`firstPanelElement` 样本 0 条，不证明第 1 槽为空或其他槽可见。
- [x] T03b-2c-3c-1b 2026-12-14 启动界面按键回归（PID 10000）。首次空格后的截图是同进程 BepInEx 控制台，不计为游戏输入。改按 PID、启动时间、UnityWndClass、前台句柄和窗口尺寸校验；游戏窗口一次空格后识别到“正常 / 点击选择”，一次 Esc 后仍显示相同提示。未继续确认。日志中 13 条 Switch 无法归属到本次按键，没有 firstPanelElement 样本。正常退出后进程 0，非日志文件一致，global-audit 两侧各 10 项、changedIndices=[]、outsideChanged=false。证据 `%TEMP%/ktc-ui-s8JPmDiD/check-UIbB9p/closed.log`、`after/`。难度界面采样预算已耗尽，不能用按键后的 OCR 认定输入前默认值。
- [x] T03b-2c-3c-1c 离线采样回归：`tests/slot-trace/verify.ps1` 复跑通过，同一入参从 unknown 变为有效值不再被一秒限流吞掉；难度页缺席 450 次仍能获取首个有效样本。已有切槽回调标记后才允许主线程读取列表结构，每会话最多 30 次，每次最多 128 项。Release `A3AD38B3DBACDC57276AE2CAB0357CD6A121B800BF0FDA6C7C69560CD5ED9D89`，9 个回调，0 错误、1 条既有 MSB3246。
- [x] T03b-2c-3c-1d 2026-12-14 PID 7776，部署 `A3AD38B3`，启动无输入。切槽回调后一次稳定读取：长度 10、非空范围 0..9、无内洞、无重复引用；不归属到特定切槽操作，不证明磁盘空槽或写入权限。正常退出，非日志文件一致，global-audit 10/10、变化索引空、数组外未变化。证据 `%TEMP%/ktc-structure-cAiUE0bt/check-iXxFGh/closed.log`。
- [x] T03b-2c-3c-1e 2026-12-14 PID 13284，部署 `095E79DC`。47 项配对测试通过；Steam 新进程无输入实测，启动前只读副本与内存普通列表各 10 项，投影无重复、无空项、同位置匹配 10 项，`uniqueSameOrder=true`。正常退出后进程 0，global-audit 变化索引空、数组外未变化。证据 `%TEMP%/KTI-evidence-30fa94dac0/events.txt`。仅证明本次读取投影同序，不证明空位编码、写入保序或后槽 UI 可见性。
- [ ] T03b-2c-3c-2 游戏内核实普通空槽证据的来源、有效范围及当前请求身份。离线策略不证明真实槽位为空，不适用于覆盖已有存档。
- [x] T03b-2c-4a 离线事务回归：备份和提交前分别核验当前选择，缺少会话来源不派发；同一内存会话内，切槽切回、取消后换协调器均不能复用旧计划。`bash tests/first-slot/run.sh` 复跑通过：策略 77、事务 196、原生结果 65,552 次、全局文档 61、备份覆盖 61。仅模拟来源，不证明真实槽位状态或跨进程防重放。
- [ ] T03b-2c-4b 同次请求与持久化：验证从选槽至实际保存的身份连续性，取消、重入、共享索引被覆盖或目标不明时拒绝写入。`%TEMP%/T03write-Y2SItE/api.txt:211–214` 中 OnCurrentCampaignSwitch 为无参数 Action，不包含槽号或请求标识，不能单独据此确认归属。
  - 2026-12-16 排除游戏回调委托作为请求号。`%TEMP%/T03result-keVwUw/native.txt:4775–4829,39330–39335`：从静态存储 +8 取委托，非空即复用，空时创建并写回，汇合后传给 `GlobalSaveData.SaveAsync`。本机 v39 元数据复核 `0xCA9FCF0` 为 `0x06001B55 <_Run>b__124_8`，interop `Game/__c::__9__124_8` 是静态 Action。即使回调对象相同也不能区分两次请求。另见 T08c-7：跳过保存与经 Filer 返回均可出现相同标志。
- [x] T04a Windows Sandbox 已启用（InstallState=1，HypervisorPresent=True）。断网启动实测 `up=0 defaultRoutes=0`；配置禁用剪贴板，仅映射空的结果目录。记录：`%TEMP%/ktc-wsb-6e9d73acd0824a1bbe015d987343011c/result/status.txt`。取代下文旧环境预检结论。
- [x] T04b-1 本机启动前备份：2026-12-14 `%TEMP%/ktc-local-uNO2tQ4O`，存档和插件逐文件对照无差异。Release 重建 0 错误、1 条 MSB3246，部署诊断 DLL SHA-256 `5cef1eaf6d6f43344a61c22bec6089d49ce1cffc22ed89048f52e5e763339a0f`。11:34:52 发起 Steam 701160，11:36:30 仍在 CheckShaderDepotManifest，尚无游戏进程，非日志文件对照无差异。
- [x] T04b-2 本机诊断加载与退出样本：2026-12-14 Steam Action 2 于 11:49:28 完成。PID 5264，3 个探针各 1 个 Postfix，后端 DotNetAgent，loader 持续响应。正常关闭窗口后进程退出，非日志文件与运行中副本一致，closed.log 未见 Error/Fatal/Exception。证据 `%TEMP%/ktc-local-uNO2tQ4O/run-u9WAB3/`。
- [x] T04b-3a 备份离线对照：Node 24.16.0 `node --permission tests/global-audit/audit.mjs --self-test` 通过。仅授权读取 `%TEMP%/ktc-local-uNO2tQ4O/{saves,run-u9WAB3/live}/Release/global-v35` 复跑，两份 campaigns 长度均为 10，零基索引 0、8 不同，其余 8 项语义相同；数组外也有差异。原 16 MiB 字符上限比较器不适用此样本。现存 global 与运行中副本逐字节一致。
- [ ] T04b-3b 核实游戏内可见性和 UI 映射。样本间有 Steam 云冲突及下载记录，差异成因未定；不按索引推断 UI 槽号，不回滚，不授权写入。后续实测须单独建立同步后的对照基线。
- [x] T05a 原版中文难度映射：和平 Peaceful=0、容易 Easy=1、正常 Normal=2、艰难 Hard=3、诅咒 VeryHard=4。复核 `%TEMP%/kingdom-preview-active-20261213-111529/mod-after.log` 和 `%TEMP%/kingdom-preview-startup-f509/launch-check/LogOutput.log` 第 27–31 行，五档枚举值、选择器 ID、标签均一致，和本版本本地化顺序相符。下文早期未采到切换事件的记录仅为历史状态。此证据不证明新版 9 个探针已加载。
- [x] T05b-1 2026-12-14 本机 loader 无输入，Steam Action 4、PID 932、9 个目标各 1 Postfix，DLL SHA-256 `aab54f18480894ede7144c11092a412268c659297f4d8d90620c32c098d44d24`。证据 `%TEMP%/ktc-t05b-4jHbIAOY/check-GNMuFK/closed.log`。正常关闭后无游戏进程，日志未见 Error/Fatal/Exception，非日志文件一致；global-audit 10/10、变化索引空、数组外无变化。

  | 原版配置字段 | 正常 2 | 艰难 3 | 诅咒 4 |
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

- [x] T05b-2a 2026-12-14 Steam Action 7，PID 5500，构建 `2575678114F985F40F3444605A0CCF4DE84CB5DC67417D3218661434DAF3F65B`。启动选择器发送一次空格，未再发送难度选择输入；首个可见样本 Normal (2)，画面 OCR 为正常。正常退出，非日志文件一致，global-audit 10/10、变化索引空、数组外未变化。证据 `%TEMP%/ktc-screen-pY62VBIh/` 下 `sent`、`entered.txt`、`check-qbqFhG/closed.log`。本次不证明超过 300 秒后仍可采样。
- [x] T05b-2b 2026-12-14 PID 704，BepInEx 报告 0 plugins to load。启动选择器仅发一次空格，约 451 ms 后首张难度页 OCR 为“正常”，与 T05b-2a 相同。未确认开档；退出后原 DLL 恢复且哈希一致，global-audit 10/10、变化索引空、数组外未变化。证据 `%TEMP%/ktc-control-c2mAArFY/` 下 `events.txt`、`post1.txt`、`after/logs/LogOutput.log`、`audit.json`。仅验证该启动路径。
- [x] T05b-3 2026-12-16 PID 13592、12120、3668 各有一条 `T05b difficulty rules`，与 T05b-1 的 `closed.log` 逐字符一致。仅核对正常、艰难、诅咒的配置；没有进岛或采集实际波次。
- [x] T05c-1 `tests/wave-observation` SDK 8 Release 主工作区复跑 59 项通过。外层计划、嵌套计划及投递均要求显式数量；缺失时不发布汇总，显式零有效。离线区分生成、投递、登记、峰值及触发证据；未接入游戏，不能替代诅咒实测。
- [ ] T05c 原版诅咒波次按相同天数、岛屿和事件类型分别记录蓝图计划、实际出场、同时在场峰值和触发次数；不得用蓝图计划替代实测出场数。
- [x] T06a 诊断预览默认关闭：仅显式 `Diagnostics.EnableEntryPreview=true` 创建快捷键组件。`tests/slot-trace/verify.ps1` 的未配置、显式关闭、显式开启和卸载回归通过。新构建 `120895C6` 未单独部署，后续 `D13C6B0D` 已实机确认预览默认关闭；不等于正式入口已实现。
- [ ] T06 验证独立入口、身份、取消及返回，原版路径不得继承模组会话。
- [x] T07a 离线清单检查已复跑：`unset DOTNET; bash tests/first-slot/run.sh` 自动选择 SDK 8.0.428，策略 36、事务 74、保存结果 65,552 次判定、全局比较 61、备份覆盖 61 项均通过。测试只使用合成数据，未接入运行时，不产生写入许可。
- [x] T07b-1 `node tests/first-slot-recovery/test.mjs` 复跑通过。合成样本恢复前后仅数组索引 1 变化、数组外不变；与备份时相比，索引 0、2 以及挑战和共享字段的后续变化均保留。索引 1 仅为合成测试目标，不代表 UI 首槽映射。实机规模隔离副本只做格式校验。
- [x] T07b-2 已占用首槽的离线覆盖保护：分开空槽创建与已有槽覆盖；提交前核对本次备份收据、独立重读的证明、确认时与提交前的内容和侧文件摘要。`bash tests/first-slot/run.sh` 复跑：策略 79/79、事务 239、原生结果 65,552 次、全局比较 61、备份覆盖 61 全部通过。仅合成来源，不证明原生写入目标或实际备份成功。
- [x] T07b-3 离线回归：`node tests/first-slot-recovery/test.mjs` 四组通过。恢复句柄绑定操作、备份和原件，`linkCommit()` 一次性锁定结果摘要；同槽跨操作、未关联提交、同输入成功后重放均拒绝。限进程内合成样本，未认证外部提交来源。
- [x] T07b-4 离线回归：`bash tests/first-slot/run.sh` 五组通过，事务共 251 项。提交收据的备份编号错误或缺失、内容或侧文件摘要不符、原件缺失均返回 CommitOutcomeUnknown，拒绝重放。独立重读模拟备份字节时，损坏样本提交 0 次，正确样本可提交。尚未验证真实适配器和落盘数据。
- [x] T07b-5 `node tests/first-slot-recovery/scale.mjs 0` 复跑通过。以 `%TEMP%/KTI-evidence-30fa94dac0/before/` 归档的隔离副本做内存演练，模拟提交后 10 项中仅测试索引 0 变化，数组外不变。恢复后解压全文逐字节一致，独立审计无差异，重复恢复被拒绝，临时目录已清理。未测试岛屿侧文件、游戏写回或 UI 可见性。
- [x] T07b-6 `bash tests/first-slot/run.sh` 复跑：备份覆盖 114 项通过。普通空槽路径要求独立岛屿上限与目标域枚举，同时漏报一座岛和两条记录、残留 `global-v35-temp` 均拒绝。该模型不负责从完整目录中识别目标域，也不验证上限来源。
- [x] T07b-7 离线校验：`EvaluateOverwrite` 先执行备份前策略，再核对请求、映射、原件及侧文件清单摘要。普通空槽入口拒绝覆盖。`bash tests/first-slot/run.sh` 复跑五组通过，备份覆盖 133 项。尚未验证真实目录枚举、原件摘要来源和实际写入后的后槽可见性。
- [x] T07b-8 本机构建静态证据 `%TEMP%/T07b-wE3zjM/`，输入 5/5、归档 13/13 校验通过。`proof.txt:54–56,412–425,670–699`：普通文件名表 campaign 0..9、land 0..10；11 是文件名范围而非可玩岛数。`:1941–2132` 内嵌岛有修订记录时优先使用，否则可能读取独立文件；`:1707–1772,2766–2939` 内嵌重置与文件删除分离。不能假设每次保存双写或重置时清除旧文件。
- [x] T07b-9 `tests/first-slot-recovery/scale.mjs` 增加原始文档超过 16 Mi UTF-16 码元的硬性门槛，`node tests/first-slot-recovery/scale.mjs 0` 复跑通过。该门槛证明规模，不认证归档来源。
- [x] T06b 启动选择器预览绑定实例及子页，取消、离场和重入身份回归通过。主工作区 `tests/slot-trace/verify.ps1` 通过，配对 47 项，受保护回调 9 个。构建 `1CE74A86` 未部署；不是正式开档入口。
- [x] T06c-1 离线：选择器、子页和面板共同绑定预览；收到原版转换通知时立即清空身份。`tests/slot-trace/verify.ps1` 通过，构建 `DA8D28D0`。模拟连续两次拆钩异常，未销毁或替换原组件，第三次卸载清除 6 个临时补丁。
- [x] T06c-2a 2026-12-15 01:49 PID 4896 临时部署 `DA8D28D0`。`%TEMP%/ktc-resume-iVGcgdV3/` 记录三次 F8 后仅内存预览，F9 取消，再 F8 打开并 F9 取消。两次会话清空，正常退出，原配置及 `095E79DC` 还原。非日志文件一致，global-audit 10/10 无变化，数组外无变化。
- [x] T06c-2b 2026-12-15 临时部署 `99ED8AFC`，实测 F9 取消（`%TEMP%/ktc-active-wcvqeIyk/`）和从入口按一次空格切到原版正常难度页（`%TEMP%/ktc-page-iLH25viT/`）。两次日志均为打开 6 个预览前缀、关闭 0、停止 0。前者取消后 OCR 未再次确认选择页，停止后续输入。两轮配置和插件已恢复，非日志存档无差异，global-audit 10/10 未变化，数组外未变化。
- [x] T06c-2c 2026-12-15 02:05 临时部署 `CAAE463E`，`%TEMP%/ktc-transition-SfvU4SNz/`。F8 打开入口，按一次空格到原版正常难度页。日志依次记录 `open` 6、`native transition` 0、`stop` 0，确认该路径收到匹配的原版前缀通知。正常退出，进程 0，配置和插件已恢复。非日志存档一致，global-audit 10/10 未变，数组外未变。
- [x] T06c-2d `41E07222` 离线验证通过。关闭前保存原因，测试覆盖原版通知后立即停止、F9 取消、轮询发现上下文变化和再次停止。未部署该构建。
- [x] T06c-2d-1 `544C25D1` 保留拆钩重试所需的日志引用，`tests/slot-trace/verify.ps1` 通过。未部署，真实异常重试日志尚未验证。
- [x] T06c-2d-2 `2529F814`：预览拆钩失败时保留首次关闭原因，成功后解除保留。`tests/slot-trace/verify.ps1` 通过，取消、上下文变化、原版通知各注入两次失败，第三次成功后仍保留原原因，再次停止不继承。仅离线测试，未部署。
- [x] T06d-1 2026-12-15 构建 `492853A2`：修复 IL2CPP `GUI.DrawTexture` 抛出 NotSupportedException，改用带背景的 `GUI.Label`。启动首页默认显示文字卡片；快捷键及 F8 预览默认关闭。实机无输入日志确认 `launcher repaint completed; hotkeys=False`，正常退出并还原原 DLL 和配置。非日志文件差异 0，global-audit 10/10 及数组外均无变化。证据 `%TEMP%/ktc-draw-uzoJDgBz/round-17ea1e0d184641e1a0553433f0c5dbb3/`。
- [x] T06d-1a 游戏退出时已安装 `492853A2`，安装后复核 DLL 哈希及配置：入口显示，快捷键、F8 预览关闭。原 DLL `095E79DC` 和原配置已校验备份至 `%TEMP%/ktc-launcher-install-gO5v9Ku7/`。仅展示，不可开档。
- [x] T06d-2a `EB8022E8` 离线测试通过：700 ms 悬停、五档选择、返回、失焦及上下文重置。开档禁用。
- [x] T06d-2 2026-12-15 15:13 PID 9440，`EB8022E8` 在 1920×1080 首页通过中文卡片、五档文字及悬停打开→艰难→正常→返回验证。五档分区 OCR、选中高亮与日志一致，全程开档禁用，未点击或发键。退出后还原 `492853A2` 及原配置，非日志差异 0，global-audit 10/10 及数组外均未变化。证据 `%TEMP%/ktc-check-uNtSK192/round-4a0feeb9add247c78de9a2242e775f7b/`。
- [x] T06d-3a `EB8022E8` 两轮失焦实测：展开后最小化并恢复，面板收起、原位停留未重开；第二轮移开再进入才重新展开。失焦前均为正常，未证非默认难度重置。1920×1080 已采样画面未遮挡原版「点击选择」。两轮还原原 DLL 和配置，非日志差异 0，逐槽及槽外审计无变化。证据 `%TEMP%/ktc-focus-uv89XK24/`，PID 5784、10108。
- [x] T06d-3b 2026-12-15 PID 9752，`EB8022E8` 展开五岛面板后，连续两帧通过原阈值 115/3000，仅一次空格进入原版「正常 / 点击选择」，原面板区域未识别到五岛文字，日志 `home → Open → hide`。未确认难度、未开档。原 DLL 和配置已恢复，非日志差异 0，global-audit 10/10 及槽外均无变化。证据 `%TEMP%/ktc-short-0zgy00AP/round-43e99f9eaba7411796dab92fed685267/`。此前 PID 10108 在发键前停止，不计切页样本。
- [x] T06d-3c-1 只读面板统计离线回归：`%TEMP%/ktc-owner-yly5nx/` 隔离构建 `E2C3C702`，已核对补丁及测试源码与主树一致。`visibilityPassedIndices` 仅表示通过检查，不代表画面可见；父菜单缺失或不匹配归未知，读取失败单列。覆盖滚动、部分可见、空项、异常、截断和共享预算。4096 字符仅限单次 `DescribePanels` 结果。未部署，不证明槽位占用或写入映射。
- [x] T06d-3c 2026-12-15 PID 3144：`492853A2` 临时关闭入口，1920×1080 启动选择页 `(1480,24,416,233)` 全部 96,928 个像素纯黑，覆盖收起及展开区域。与 `EB8022E8` 历史画面对照，该帧未见原版可见控件被遮挡。非同版本严格 A/B，不排除透明热区或其他分辨率差异。原配置与 DLL 已复核，非日志差异 0，10 个条目及槽外语义无变化。证据 `%TEMP%/ktc-off-RMyxm0RA/round-f6e7ca1e80a54addbf3b03ff16f4c84a/off.png`。
- [ ] T06d-3d 常驻前对照原版存档列表的实际可见性及滚动结果。不可凭面板实例或内存对象存在推断可见、占用或写入许可。
  - 暂停路径核对：`%TEMP%/opencode/ktc-local-menu-route-1216/native.txt:57–60,97–150,197–205,454–463`，`CheckForPause` 和 `ShowMenuIfInGame` 都有通向实例方法 `Game.TryShowMenu` 的分支；该方法 `get_state()==Loading (0)` 直接退出。5 项输入及 5 项归档已复核。PID 3668 在 `ShowingSplash` 时 `MenuProbeSnapshot.ReadGame` 记录 `game=unavailable`（`Managers._Inst` 或其 `game` 不可用），这与 `Loading` 是两种不同情况。当前没有经这条路径到达选档的证据，不推断其他入口不可用。
  - 2026-12-16 本机 PID 13592，`2443CA29`，1920×1080，`%TEMP%/opencode/ktc-local-choice-1216/`。鼠标悬停展开：正常 → 诅咒 → 和平 → 容易 → 艰难 → 正常 → 返回 → 重新展开正常 → 返回。`events.txt` 10 步、面板高亮和首页 OCR 相符，全程 `start=disabled`。本轮和 T08b-6 两轮均仅见未激活的原版选档菜单；PID 13592、3668 的 `--slot-windows` 返回 1，`runs=0`。未验证后槽可见性。
  - 2026-12-16 `415D16DF`（未部署）：`selectionRevision` 仅作分段；读取中途变化整帧作废，不跨段补齐。`tests/slot-trace/verify.ps1` 通过，含注册的 `Setup → ReadSlotMenu → --slot-windows` 模拟滚动、第 5 面板读取中返回、128 条操作日志耗尽后返回重开及恢复采样。未采到的中断仍无法排除。
  - 启动路径：`%TEMP%/T03result-keVwUw/native.txt:28925–29231` 在 ShowingSplash 后取当前战役并调用 `get_isNew`，假时跳过一段流程至 `0x2172712`。`%TEMP%/opencode/ktc-start-branch-1216/native.txt:1439–1458` 的比较为实例 +0x110 的 double 与 0 相等；同文件 1345 处 Loader 调用 `ShowBiomeSelect`，2289–2296 处触屏返回只置标记。首页 ↑ 未找到直达选档的依据。12 月 13 日无输入样本进入 `main / RunningGame / Playing`；12 月 16 日 PID 19300 停在 `loader / ShowingSplash`。仅主场景样本包含匹配的内嵌当前岛，两份均未见同名独立当前岛文件。样本差异不证明加载的充分条件。
  - `node --permission --allow-fs-read=<副本> tests/global-audit/audit.mjs --check-startup main|selector <副本>` 只匹配上述普通战役结构，含活动索引、挑战、`playTimeDays` 和 `_islands`。自测及两份启动前归档的双向交叉检查通过（同类 0、异类 1，均 `writeAllowed=false`）。不得据此切换当前战役或向正式目录回填样本。
  - 2026-12-16 离线日志对照：运行 `dotnet run --project tests/slot-trace/SlotTrace.Tests.csproj -c Release -- --slot-windows <单轮日志路径>`。输出行号、完整候选、裁切及缺失的列表索引。返回 0 要求同段有首尾两个不同的局部窗口，且局部窗口合计覆盖 10 项、映射一致；1 为证据不足，2 为读取或解析异常。仅表示采样覆盖，仍须对照截图和输入。编译版 `DescribePanels` 合成正反向滚动、空帧、整屏淡入、中途返回、重复心跳、重复索引及错配测试通过；12 月 13 日旧 `phase0-slot-ui.log` 缺少裁切字段，实跑返回 1。启动页截图只见生态选择，尚未确认不经过开档的选档路径。
  - 2026-12-16 离线 `282B2190`：槽号外框需完整落在屏幕和视口的交集内。部分相交仅列 `clippedIndices`，不取文字或槽号映射；外侧贴边无交集，坐标无效归未知。`tests/slot-trace/verify.ps1` 完整通过，含模拟滚动三帧、四边裁切、异常坐标、4096 字符限制与编译产物检查，既有 MSB3246 一条。未部署；外框检查不证明文字实际渲染。
  - 2026-12-16 `60A3E7FF` 修复原版返回、加载、新建、重开即使没有切槽也应废弃旧难度及预览；注册回调离线复现 `OnBackButtonClick retained difficulty (observe=False)`，修复后四操作 × 保存观测开关 × 三页预览均通过。PID 19300 实机仅回归 F8 三步、失焦、6→0 前缀和 OCR 首页收起。已退出、恢复 DLL 和配置，非日志差异 0、10→10 无变化、数组外无变化。证据 `%TEMP%/opencode/ktc-1216-menu/round-52fcec31feb44b9ebb23e926fa00e644/`。
  - 2026-12-16 Steam build 27314101，证据根 `%TEMP%/opencode/ktc-1216-menu/`。PID 1616 在 OCR 超时后、PID 7608 在 Steam 启动消耗首页等待时间后停止，均未发键。将发键前的画面复核与 OCR 分开，进程确认后独立计时。PID 6580 `round-d8ccff5e2a6947c0ae19856e63210e69`，Release `3BD5957A`，1920×1080：两帧 OCR 及即时像素对照通过；悬停展开后一次空格进入正常难度页，一次 ↑ 回到收起的五岛入口。日志 `home → Open → hide → home`，未确认难度，未进岛，`SaveSlotsMenu` 未激活。三轮恢复原 DLL `492853A2` 及配置 `5CAA7693`，非日志差异 0，10 项及数组外语义无变化。
  - 2026-12-15 `%TEMP%/ktc-check-vKFJabaY/`：`round-bc4e85ba0a3d4d838e42b5fed2e116fa` 在读取游戏正在写入的日志时失败。验证脚本改为共享只读快照后，`round-b05af930785149f78a9729267805abe7` 通过进程与窗口身份检查，仅取得日志，未验证画面及悬停。两轮非日志差异 0，逐槽审计 10/10 和数组外均未变化。已核对游戏进程 0，部署恢复为 `492853A2` 展示版。
- [x] T06c-2e-1 2026-12-16 F8 失焦实测。PID 18280 复现 `Preview shortcut blocked`。调整 Rewired 读取：按含系统玩家的 ID 表逐个枚举映射，允许单个玩家没有键盘映射，总数为零、名单不一致、冲突或异常时拒绝。增加确认页独立日志。`tests/slot-trace/verify.ps1` 通过。Steam build 27314101，PID 17108，1920×1080，Release `A35FC8E3`，证据 `%TEMP%/opencode/ktc-1216-menu/round-d92111edb2374d129cff70be6fef78bb/`。三次 F8 依次核对入口、确认和内存预览，最小化失焦后本插件预览前缀 6→0；恢复窗口，OCR 与日志确认入口收起、正常难度，未开档。已恢复 `492853A2` 和配置 `5CAA7693`。
  - 同批 PID 18688、7472、18580、18280、12176 未完成失焦步骤。PID 12176 在 90 秒超时后才启动，核实 Steam 父进程、窗口及菜单后正常退出并还原；脚本路径错误导致逐槽审计未执行，已用完整路径对该轮 before/after 补跑。以上 5 轮、成功的 F8 轮及 T06d-3d 的 3 轮均已核对 `nonlog.txt` 和 `global-audit-after.json`。
- [ ] T06c-2e 快速 A→B→A 和其他离场路径仍未实测，缺少通知记录不能证明所有离场都有通知。
  - 2026-12-16 补测复现 `Preview survived switch-back`。F8 预览现在绑定选择版本，切槽切回或原版通知关闭后拒绝同帧推进，失焦清理会话与临时钩子。`tests/slot-trace/verify.ps1` 完整通过，含三个预览阶段、六类通知和拆钩失败重试。Release `3BD5957A`，1 条既有 MSB3246。正常速度的 UI 往返不能替代快速切槽实测。
  - 2026-12-14 21:04 Steam Action 11 在 `KickingOtherSession` 等待确认，150 秒超时，未发送按键，复查游戏进程 0。已还原配置及 `095E79DC`，非日志存档无差异，global-audit 10/10 同一、数组外未变。证据 `%TEMP%/ktc-retry-SnXxDfEb/`。本次未进入预览，不计通过。此前备份路径变量冲突造成的 13 份额外副本已逐项校验并迁回 `%TEMP%/ktc-preview-EIMXGsaQ/relocated/`，原件复核无变化。
- [x] T07b-10 `node --test tests/first-slot-recovery/islands.mjs` 复跑 22/22。合成目录中模拟普通 c0 的 11 个文件位置，恢复原有、缺失及新增文件，保留后槽、挑战、demo 后续变化，不写共享 global。仅单写者、进程内演练；未验证并发替换、崩溃重启或游戏内加载来源。
- [x] T07b-11 JS 与 C# 使用相同固定合成侧文件摘要向量，覆盖 l10 与 l2 排序及临时文件缺失。`bash tests/first-slot/run.sh` 五组通过，覆盖检查 135 项。挑战及 demo 命名模板不代表真实 DLC 隔离已验证。
- [x] T07b-12 `SelectV35Targets` 离线混合目录筛选：原目录排除符合已知命名的其他普通槽、挑战与 demo，备份目录不做过滤。`bash tests/first-slot/run.sh` 五组通过，备份覆盖 154 项。尚未认证真实目录枚举、文件归属或 DLC 隔离。
- [x] T07b-13 `src/Models/FirstSlotFileBackup.cs` 已合入主工作树。`dotnet run -c Release --project tests/first-slot-file-backup` 在主树通过 27 个合成场景。覆盖独立目录备份、清单及文件重新读取、损坏和变化拒绝。仅验证文件备份阶段，未接入游戏；`CommitAsync` 拒绝提交。真实首槽映射、备份恢复及重启续玩均未因此通过。
- [x] T07b-14 主树 `dotnet run -c Release --project tests/first-slot-file-backup` 通过 33 个合成场景，含协调器与真实文件备份组件联测。目录冲突、缺失 global、摘要不符、复验前备份损坏均为 0 次提交。完整复验后仅派发一次，备份适配器不支持写入，结果为 `CommitOutcomeUnknown`，不是开档成功。五种情况重放均拒绝。模拟会话宏仅用于测试项目。
- [x] T07b-15 2026-12-16 本机完整 Release 副本含 `steam_autocloud.vdf` 与历史 pretest 备份，原筛选在合成样本 `ordinary` 复现误拒。仅在来源目录排除精确名称及已观察的时间格式，仍计入整目录校验；清单改变、备份目录混入、异常后缀和未知文件均拒绝。`tests/first-slot/run.sh` 五组通过（覆盖 168），文件备份 38 个场景通过。
- [x] T07b-16 2026-12-16 `dotnet run --project tests/first-slot-file-backup -c Release --roll-forward Major` 后执行 `node tests/first-slot-recovery/scale.mjs 0 round-d8ccff5e2a6947c0ae19856e63210e69`。从启动前归档复制到随机临时目录，C# 独立备份、复验，JS 读取备份进行模拟提交和定向拼接恢复。仅测试索引 0 变化，其他 9 项及槽外无变化；恢复后解压字节一致，重复恢复拒绝，临时目录清理。原 `scale.mjs 0`、`test.mjs`、`islands.mjs` 22 项亦通过。只覆盖无独立首槽岛文件的副本，映射与请求由测试提供。
- [x] T07b-17 2026-12-16 `FirstSlotSpliceVerifier` 离线校验解压 UTF-8，限制每份 64 MiB、128 层、500 万值节点；验证目标前后 SHA256、条目数和目标之外全部字节。原小文档比较器限制保留。重新运行 T07b-16 的 C# 项目（38 个文件场景及拼接用例），再运行 `node tests/first-slot-recovery/scale.mjs 0 round-d92111edb2374d129cff70be6fef78bb`。大副本模拟提交和恢复双向检查通过，恢复后解压字节一致，拒绝重放。独立合成样本中恢复首项保留备份后产生的后槽及共享字段变化；整档回滚、单独回退后槽或共享字段均被拒绝。校验器仅接入离线演练，测试索引不证明 UI 写入映射。
- [x] T07b-18 2026-12-16 `%TEMP%/kingdom-two-mod-flow-20261213-025600-24aa2f6b/` 启动前备份 9 个文件、6 个目录与清单相符。`node tests/first-slot-recovery/scale.mjs 0 main-1213` 在随机副本上通过：校验固定清单与 Release 7 个文件，测试首项含内嵌岛；另一项当前战役在替换前、模拟替换后、恢复后均匹配 main 样本。仅数组首项变化，定向恢复后整个解压文档逐字节一致，重放被拒。未实机加载该副本，未认定测试索引即 UI 写入位置。
- [x] T07b-19 2026-12-16 Release 构建 `tests/first-slot-file-backup/Regression.csproj`，38 个场景及拼接校验通过。`node tests/first-slot-recovery/scale.mjs 0 main-1213` 在随机副本上经协调器创建备份并复验，测试适配器另建 `staged`，落盘后复核首项摘要和目标外全部字节。新进程从副本读取五岛进度，随后用备份定向恢复。10 项仅测试首项发生变化，数组外一致，恢复后解压字节一致，拒绝重放。另一项当前战役在三个时点均匹配 main。`node --test tests/first-slot-recovery/test.mjs tests/first-slot-recovery/islands.mjs` 23/23。测试映射仅用于副本，`FiveIslandProgressDocument` 非原版格式，未将测试写入适配器接入插件。
- [ ] T07b 隔离样本验证首槽备份、恢复及后槽内容和可见性对照，异常时禁止整文件回滚。
- [x] T08a `src/Models/FiveIslandResumeIdentity.cs` 已合入主工作树。`dotnet run -c Release --project tests/five-island-resume` 五档合成场景均通过：独立测试进程读回难度和身份，替档、损坏或身份不符时拒绝。外部身份及提交证明由测试提供，不代表游戏重启续玩已通过。
- [x] T08a-1 主树 `dotnet run -c Release --project tests/five-island-resume --no-restore` 五档合成回归通过。文件替换成功后释放租约异常不再误报失败；同一已认证记录重复发布不改写文件。覆盖跨进程重复发布、替档后拒绝旧请求、事务编号错配及文件损坏。尚未验证真实游戏身份、首次保存或重启续玩。
- [x] T08a-2 `tests/five-island-resume/Program.cs` 增加 3 个独立旧标识冲突用例，分别仅保留旧 Generation、OperationId 或 BackupId。`dotnet run -c Release --project tests/five-island-resume --no-restore` 五档全部通过，拒绝后文件字节不变。
- [x] T08a-3 2026-12-16 `node tests/first-slot-recovery/scale.mjs --campaign-tests` 通过。五档均由 `FiveIslandEntryFlow` 模拟按键选择，冻结本次选择，备份后改选再选回均拒绝派发。新进程从磁盘读取身份、难度及首岛进度，父进程独立保留首项摘要，每次读取另行固定当次整档摘要。合成后槽和共享字段推进后，旧观察拒绝，新观察续玩成功；迁移到后槽、替档、跳岛、难度错配、错误摘要和旁车截断均拒绝。写出后丢回执为未知，同会话拒绝再提交，不发布旁车，新进程拒绝续玩。`tests/slot-trace/verify.ps1`、`tests/first-slot/run.sh`、`tests/five-island-resume` 通过；诊断 Release `2443CA292980AE849F1304594D4723272835F34CA1A467F3B190D09412F02399`，0 错误，既有 MSB3246。只更新入口选择生命周期，未部署，安装目录 DLL 复核 `492853A2`。
- [x] T08c-1 保存观测 v2 已合入。主树源码独立构建 `%TEMP%/ktc-v2-aNkqmtq4/verify.log`，DLL `93117F04`，未部署。默认关闭（9 个目标），显式开启且完整绑定才增加 3 个 Postfix。离线验证通过：16 位域穷举仅精确 `0x48` 分类为本地成功；观测共限 128 条；换槽、重入、身份变化、未知路径及卸载回归通过。
- [x] T08c-2 `src/Core/ProbeSampling.cs` 的 Target 定时观察在读取前限频，每次安装最多 30 轮，间隔至少 1 秒；未知、重复或异常样本消耗预算，切槽不重置，难度及进场事件不消耗该预算。`tests/slot-trace/Program.cs.txt` 模拟时钟覆盖 999/1000 ms、未知样本、切回与耗尽后独立事件。隔离完整回归 `%TEMP%/ktc-tick-UcA0FN7f/verify.log` 通过，DLL `B9C9AE52`，未部署。
- [x] T08c-3 注册回滚联测已合入。`%TEMP%/ktc-reg-qVtlNN05/verify.log` 使用本机游戏编译引用构建 `675640D2`，完整离线回归通过。生产 Load/Install/VerifyOwner/Unload 控制流配合模拟 Harmony 注册，覆盖默认 9 项、开启 12 项及第 10–12 次注册前后抛错、会话未发布、清理和重试。不是游戏内故障注入；该构建未部署。
- [x] T08c-4 2026-12-15 无输入临测 `B9C9AE52`（PID 10516），临时启用保存观测。运行和退出日志均为 12 个目标各 1 个 Postfix，其他注册 0、错误 0、保存观测事件 0。只验证注册，未验证回调命中。已核对恢复后的 DLL `492853A2` 与配置 `5CAA7693`；非日志差异 0，战役数组 10→10、变化索引为空、数组外无变化。证据 `%TEMP%/ktc-watch-eJiOJE9p/` 下 `events.txt`、`nonlog.csv` 和 `global-audit-after.json`。
- [x] T08c-5 2026-12-16 `87527BD9`，`Created → Serialized → SaveReturned` 仅在三个采样点根、列表、版本、十项对象身份及岛号相同、创建接收者及返回值匹配时记 `candidatePath=sameSnapshots`。切槽切回、取消、重入（含输出日志时嵌套序列化）、重复、提前回调、对象替换、读取异常及非安装线程采样均不能建立关联。注册回调离线回归通过。采样间变化仍可能不可见；`request=unknown firstSave=unknown`，T03b-2c-4b 未通过。
- [x] T08c-6 2026-12-16 无输入临测 `87527BD9`，PID 7256。运行及退出均 12 个目标各 1 个 Postfix，其他注册 0、错误 0、保存事件 0。仅验证注册。DLL `492853A2` 与配置 `5CAA7693` 已恢复，非日志差异 0、10→10 无变化、数组外无变化。证据 `%TEMP%/opencode/ktc-save-path-1216/`。
- [x] T08c-7 2026-12-16 复核未变更分支：`%TEMP%/slot-follow-UAo7FI/native.txt:464–506` 哈希相等时记录跳过保存，并向闭包 +0x18 的原回调直接传 `0x48`。另一条路径在 570–590 将 +0x30 包装器传给 Filer。`%TEMP%/opencode/ktc-save-closure-1216/native.txt:39–49` 显示包装器 `0x060040CB` 转发原标志给 +0x18，故游戏回调的 Postfix 可能先出现。缺少包装器记录也不能证明跳过。`FirstSlotNativeSaveResultClassifier` 现要求显式结果来源，仅已确认的 DotNetAgent 任务精确 `0x48` 可判本地 API 正常返回。`tests/first-slot/run.sh` 五组通过，额外拒绝游戏回调、包装器和两类未知来源；来源枚举不认证请求。
- [x] T08c-8 2026-12-16 Release `9CD2BB4C` 将 `GameCallback` 与 `GlobalCallbackWrapper` 分开记录，只显示 `saveSuccessFlag` / `saveFailureFlag` / `unknown`，不按顺序配对。`tests/slot-trace/verify.ps1` 完整通过：9/13 项注册、10–13 项前后故障回滚、真实 interop 包装器签名、两组 65,536 种标志、回调零读游戏对象、共享 128 条限制、早到/重复回调及三点快照失效。0 错误、1 条既有 MSB3246；`request=unknown firstSave=unknown`。
- [x] T08c-9 2026-12-16 Steam build 27314101，PID 13108，`9CD2BB4C` 无输入临测。启动前独立基线匹配 selector 样本；日志仅到 `loader / ShowSaveWarningScreen`。运行及退出均 13 个目标各 1 个 Postfix，其他注册 0、错误 0、保存事件 0。仅验证注册。正常退出，复核进程 0、已恢复 DLL `492853A2` 及配置 `5CAA7693`，非日志差异 0、10→10 无变化、数组外无变化。证据 `%TEMP%/opencode/ktc-wrapper-live-1216/`。
- [ ] T08c 正常新档首存候选：Game `_Run` 先 `IslandSaveData.SerializeObjects(null)`，再 `GlobalSaveData.SaveAsync(callback)`。须实测调用命中并证明本次请求与首槽、首岛、回调和重启读回一致。仅凭成功位或观测顺序不能证明首次持久化。
- [x] T08b-1 原版 `CampaignSaveData.get_current`（RVA 0x1F26200）可优先返回网络替身，普通索引 -1 且挑战为 0 时回退到普通首项，`GlobalSaveData.get_loaded`（0x1F545E0）还可能懒创建根。只读 `ReadTarget` 前后均拒绝非空网络实例，`ReadSaveContext` 同步保护挑战分支，不主动调用上述 getter。独立构建 `%TEMP%/ktc-localguard-UoaVDMiu/verify.log`、`9B40C7B9` 通过本地、回退、网络变化、挑战与完整离线回归。该保守策略可能丢弃无替身的单机样本；未部署。`SetCurrentBiome` 有多个调用来源，事后接收者不能证明后续直接写入难度的对象。
- [x] T08b-1a 直接调用默认路径 `ReadTarget(receiver)`，本地对照返回候选，网络实例仅首读出现时拒绝且 `_loaded` 读取次数不增加。`%TEMP%/ktc-entryguard-UWKyco3i/verify.log` 完整回归通过。仅在 `%TEMP%/ktc-mutant-uL1LJIoJ/` 去掉入口检查、保留末尾复核，`mutant.log` 按预期报 `Target network entry guard`。本轮只修改测试，未部署。
- [x] T08b-2 `ReadStableTarget` 正反两次读取普通列表 10 项，拒绝首项与后槽共用原生对象、非空零指针、异常和不稳定样本。后槽允许为空，跨观察按位置比较，替换记作结构变化。`%TEMP%/ktc-rows-uLs7pj0n/verify.log` 全套回归通过，构建 `E88531D1` 未部署。仅比较引用，不证明对象内容未变、期间未切回或写入安全。
- [x] T08b-3 已有切槽及创建战役 Postfix 更新选择版本，启动首页下次刷新时版本变化会取消悬停、收起选择并恢复正常难度。`%TEMP%/ktc-selection-gkV2vWKx/verify.log` 构建 `A10FFA01`，覆盖同界面切槽切回及创建后取消旧难度，完整离线回归通过。版本只用于失效，不证明请求归属或允许写档。未部署。
- [x] T08b-4 `ApplyToScene` 接收者与首项难度同一快照双读，仅记录 `applyDifficulty=stable/unknown`，移除独立原值日志。`%TEMP%/ktc-apply-Q6FrgMi0/verify.log` 构建 `106DB04F`，五档、不同接收者、读取变化及脱敏回归通过，保留 MSB3246 警告。未部署，稳定不等于与本次选择一致或已保存。
- [x] T08b-5 五岛新建请求 `SelectedDifficulty` 限 0–4，与操作 ID 一同冻结。备份前后独立复核、覆盖确认、备份证明及续玩记录发布（含幂等重发）核对难度。SDK 8 离线回归通过，策略 82、事务 257、覆盖 158、文件备份 35 场景及五档跨进程续玩测试。两个 net6 测试项目用 `DOTNET_ROLL_FORWARD=Major` 执行 DLL。尚未接入生产请求，未证实进场与选择一致。
- [x] T08b-6 2026-12-16 本机 PID 12120 `0779C6E4`，启动时三条观察均为 `readBlock=NetworkInstance`。替代 T08b-1 的非空即拒策略：仅直接读取 `_inst`、`_clientCampaignStub`、`_clientGlobalStub`。无管理器或稳定且两替身均空才允许观察，零指针、替身、读异常或前后身份不一致均不关联。管理器身份纳入三点快照比较，不输出地址。`tests/slot-trace/verify.ps1` 通过，含真实 interop 字段访问、挑战、管理器变化、替身及回调失效。
  - PID 3668 `F3BB5E88`，无输入复测 `Tick baseline → Tick same → Difficulty same → Tick same`，只表示采样时首项候选一致，`current=unknown request=unknown writeAllowed=false`。不能证明期间无变化、离线状态或实际写入目标。证据 `%TEMP%/opencode/ktc-local-read-1216/` 和 `ktc-local-stub-1216/`。这两轮及 `ktc-local-choice-1216/` 均 13 个目标各 1 个 Postfix，其他注册、错误、保存事件均为 0；正常退出，恢复原 DLL `492853A2` 及配置 `5CAA7693`。三份 `nonlog.csv` 无差异，`global-audit-after.json` 均 10→10、无变化索引、数组外无变化。
- [ ] T08b 原版 `MoveScreenVertical` 在最终确认前已有修改当前战役的分支；`FinishBiomeSelectRoutine` 在异步加载前后重新取 `CampaignSaveData.current`。须在进入有副作用的路径前绑定目标并在恢复后复核。待验证正常首存的全局及岛屿数据、持久身份来源及续玩失败不转入删除或重建。
- [ ] T08 接通真实首槽适配器，验证开档、失败、取消、结果未知不重试和重启读档；复查后槽。阶段 0 验收后再推进正式战役。
- [ ] T09 正式接入新游戏入口与首槽续玩，验证原版、挑战、DLC 互不影响。
- [x] T10a 离线规则测试：`~/.dotnet-sdk-8/dotnet.exe run --project tests/five-island-voyage/Voyage.csproj -c Release` 复跑 125 项合成检查通过。新增拒绝首访跳岛、以到达后进度授权出航、访问历史有空洞或超过解锁进度的快照。包含 5→1→5 返航、快照重载、取消与失败，抵达第 5 岛不自动结算。首访顺序是保守约束，原版解锁时机仍待实测。航线与全战役完成信号来自测试输入；尚未接入插件。
- [x] T10a-2 离线航行、进度文档、恢复与续玩校验通过，见上方自测记录。T10a 仅作历史记录。完整首访顺序为 1→2→3→4→5 或 1→3→2→4→5。1～3 自由往返，全到过才开放 4，登过 4 才开放 5。取消、失败、返航、重载不增加首访次数；拒绝重复首访和提前登 4/5 的记录。
- [ ] T10b 实机核验 1→3（石器）→1→2（开放 4）→4（铁器、开放 5）→1→5 及 2 号岛先取得石器的路线；确认 1→4、1→3→4、1→2→3→5 均不可直接首访。跨重启核对科技归属、已购状态与难度。清完五座不同岛主洞仅结算一次，覆盖先清 5 再返航收尾。
- [ ] T10c 选岛小地图：逐岛核对航线锁定、登岛火把、实际灯塔状态及雕像、贤者、坐骑灰色／彩色图标。覆盖已开放未登岛、取消出航、同岛仅解锁部分内容、返航、重启续玩。
- [ ] T10d 按战役种子和岛号生成随机布局。对照多个新档的五岛资源清单与坐标：同岛同配置的资源种类、数量一致，各类刷新点位置随种子变化。选图后记录布局，核对取消重选、返航、换代和重启读档均不移位，已领取奖励不重发。
- [ ] T11 按阶段 2 逐项迁移特色玩法，每项单独做获取、使用、切岛、重载回归。
- [ ] T12 验证一次性钻石在返航及读档后不重复发放。
- [ ] T13 五档各对照自身原版波次，按首访顺序乘 1.20/1.35/1.50/1.65/1.80，返航保持该岛倍率，零生成不加怪。
- [ ] T13a 首访第 3～5 座不同岛混编。验证 1→2→3 从 3 号岛开始、1→3→1→2 从 2 号岛开始；两条路线均覆盖 4、5 岛、返航及重启读档，前两座岛始终不混编。
- [ ] T14 双人加入退出、技能、HUD、后槽及原版隔离总回归。

> 执行依据：[新战役方案](NEW_CAMPAIGN_PLAN.md)、[开发规范](DEVELOPMENT.md)。用户已全面授权分阶段实施、部署、自测与修复；方案旧稿的待确认不再是实施门禁，不另设授权关卡。
> 原始 Git 基线：`main` / `7765d00`。`NEW_CAMPAIGN_PLAN.md`、`ORIGINAL_GAME_LOGIC.md` 为未跟踪资料，原样保留。
> 当前只推进阶段 0。旧插件玩法暂停；阶段 0 诊断构建不是可玩的新战役，也不是对已安装 DLL 状态的确认。

## 任务规则与状态

- 每小步只做一件事，原则上改 1～3 个文件；先精准提取少量目标 Interop 签名，不全量扫描。签名证明接口，不证明原生行为。
- 每个编码小步跑 `dotnet build KingdomThreeIslands.csproj -c Release --no-restore`（0 错误），做静态检查并提交 reviewer 核查。
- 英文日志、中文注释、不硬编码本机路径；保持 MVP（View 纯渲染、Presenter 桥接、Model 管规则、Patch 薄转发），不做无关格式化。
- 状态用「待做／进行中／阻塞／通过」；分别记录构建、review 和实机（通过／失败／未验证）。编译、静态核对和 Hook 日志均不能替代实机。
- 阶段依赖：`0（必要时含 0B）→ 1a → 1b → 2 → 3 → 4 → 5`。每阶段收尾统一部署、自测、修复、回归，不为每个小函数启动游戏。

## 存储硬约束：只允许覆盖 UI 第 1 槽

- 用户要求「只能覆盖第一个存档，后面的都不要动」。五岛战役身份和内容独立，存储只用 UI 第 1 槽（专用，备份后可覆盖），不要求独立命名空间。原版战役、挑战、DLC 的内容、入口和默认选项保留。
- 实证 UI 槽位与内部索引的映射，不猜 0／1；映射或身份不明时守卫拒绝写入。模组不得创建、替换、删除或改变 UI 第 2 槽及以后保存内容；sidecar 也只可绑定首槽，不得标记或修改后槽。禁止修改全局 save 版本或路径而影响后槽可见性。
- 共享 global 文件回写可能改变整文件 hash；按槽前后对照内容／对象语义及可见性。不以全局 hash 变化判定其他槽被改，也不以 hash 不变证明字段行为；只报告对照结果，不输出存档内容。
- 当前诊断不覆盖首档；开档实现、首槽备份和守卫到位后才测试覆盖。用户已授权，无需再确认。

## 每阶段部署 → 自测 → 修复 → 回归

1. **部署**：小步静态与 review 清关后，关闭游戏；备份现用 DLL 与存档，记录备份和部署 DLL 的 hash、存档前后 hash，不输出存档内容。核对 Release 产物，部署到隔离环境的 `BepInEx/plugins/`。
2. **自测**：先确认测试存档根、档槽与云同步安全；除已备份且受守卫保护的 UI 第 1 槽外，不得触及用户原档；用同版本无模组及安装版的隔离对照。环境安全时可自动操作；没有人工点击不是判通过的理由，没有实机证据就标未验证。
3. **修复**：发现缺陷留在同一任务，记录复现、预期与实际，修后重跑 Release／静态检查，由同一 reviewer 复核；不转给下一阶段掩盖缺陷。
4. **回归**：重新部署修复 DLL，复跑缺陷路径、阶段样本与原版隔离用例。发现归属不明或额外写档立即停止，仅在能保证后续槽内容及可见性不变时恢复首槽并重跑对照；共享 global 文件不得直接整文件回滚，无法安全恢复首槽时停止回滚并记录阻塞。区分游戏存档与同根 Unity 运行日志；仅日志变化不算存档损坏，原版自身正常保存也不要求字节不变。
5. **归档**：记录 DLL 版本/hash、游戏版本、测试档代号/种子、岛/日序、难度、玩家数、复现与证据；波次补事件与侧向。阶段收尾凭证据更新状态，仅加载成功不算阶段通过。

## 阶段 0｜安全诊断与可行性（进行中，实机部分验证；整体未通过）

- 2026-12-14 10:29：实际源码 comparer 61、classifier 65,552、事务 74 通过；Release 0 错误、1 MSB3246，CodeView 和 42 份源码哈希匹配，已备份并部署 DLL `198a4b0f63b71334b489d5070f1f19e7011c6c7855636c78fb43ea00c7fb790f`。Steam Action 13 等待 `syncfailed` 用户响应，无游戏进程，加载和 F8/F9 六步均未验；截至等待时 9 文件、6 目录清单不变。证据 `%TEMP%/ktc-accept-EGCOsO/`。

| 任务 | 依赖 | 完成判据 | 当前状态 |
| --- | --- | --- | --- |
| 0.1 安全启动 | 原始基线 | 停用旧经典整包 Patch 及宿主玩法入口；无地图、敌袭、经济、HUD 输入等玩法注入，不触碰全局 `Wallet.InfiniteMoney` | 修复版 Release build 与 review 通过；启动隔离实机通过 |
| 0.2 只读探针 | 0.1 安全启动 | `ApplyToScene` 和菜单难度只装 Postfix；按本插件 owner 白名单逐目标核对、精确计数并记录；日志限流且无存档内容，异常时撤销本 owner 残留并恢复缓存，不影响原版或其他 owner | review 通过；实机安装及 `ApplyToScene` 采样通过；菜单切换、异常路径、卸载未验证 |
| 0.3 入口、存档和难度元数据 | 已定位的 Interop；运行证据依赖 0.2、0.4 | 核对菜单/加载、战役身份、配置、保存路由与退出；在运行中核对底层难度与基线；独立入口与首槽映射、存储守卫须实证 | 进行中；UI 面板槽位映射、面板到四个原生菜单操作的索引传递已证；独立入口、菜单结果到创建入参的完整数据流、持久化目标、写入守卫、中文难度映射及原版诅咒波次基线未证实 |
| 0.4 诊断部署与主菜单自测 | 0.1/0.2 修复并过 review，0.3 静态核对，安全环境 | 验证加载、白名单挂载、菜单浏览和默认项不变；缺陷修复后重新部署回归 | 已构建、备份并部署；启动与正常退出通过；主菜单画面未确认，浏览和默认项未验证 |

- 0.1 原阻塞已修复：生命周期日志异常隔离、缓存恢复、owner 精确计数均经同一 reviewer 复核通过；安装／卸载计数取证日志亦已复核通过，实机卸载和异常注入仍未验证。
- 0.3 静态枚举：`Peaceful=0 / Easy=1 / Normal=2 / Hard=3 / VeryHard=4`；单次 `VeryHard=4` 采样不证明中文「诅咒」映射或波次基线。
- 0.3 三探针复测（`%TEMP%/kingdom-two-mod-phase03-20261213-015939-9e68a419/LogOutput.after.log`）：owner 共 3 个目标，`ApplyToScene`、`ChangeSelectedDifficulty`、`SaveDataPanel.Setup` 各 1 个 Postfix，其他记录为 0；采样分别为 1（`VeryHard=4`）、0、0，未证实槽位映射或中文「诅咒」映射。
- 本轮部署 DLL SHA-256：`A12218D4E13EDF6F87C6E152B19B2BDD0EDEA0A0D27643DD6EC21C15993F4FBB`。Steam 一次请求 30 秒内启动，`CloseMainWindow` 后约 7 秒正常退出；无键鼠输入、未主动开读档、未写档槽。前后 9 个文件、6 个目录集合不变，仅 `Player.log`、`Player-prev.log` 更新，其余 7 文件 hash 不变；这不是后槽写入守卫的实机证据。
- 首槽纯判定子任务完成：[`FirstSlotWritePolicy`](src/Models/FirstSlotWritePolicy.cs) 为纯 C#，以不可变 `Facts` 判定，默认拒绝；校验证据用途 `EvidencePurpose` 与同一上下文，`SourceId` 仅供追溯，不验证证据真伪。
- TEMP 测试直接链接实际源码，边界用例 35/35 通过；工程 TEMP Release 构建 0 错误、1 条 Dobby 警告；P1 修复后 reviewer `01a825af` 复审 OK。无调用方，未接入运行时或 Patch，未部署、未读写存档；真实写入仍未开放，运行时写入守卫、首槽持久化映射与共享 global 后槽保护均未实证。
- 首槽纯 C# 事务子任务完成：[`FirstSlotOperationPlan`](src/Models/FirstSlotOperationPlan.cs)、[`FirstSlotSaveAdapter`](src/Models/FirstSlotSaveAdapter.cs)、[`FirstSlotTransactionCoordinator`](src/Models/FirstSlotTransactionCoordinator.cs) 无运行时调用方，默认适配器为 `Unavailable`。已受理操作 ID 仅在实例内去重；无内部 CTS 或取消通知，取消只限制后续派发，已派发阶段须等适配器任务终结。提交派发后无匹配成功收据则返回 `CommitOutcomeUnknown`，不提供回滚。
- reviewer `ef614862` 复审三份源码 OK；TEMP 修正 Barrier 同步后，重新链接实际源码构建，连续 20 轮均通过 74/74。未部署、未读写存档；真实原生写入守卫、持久化存储、首槽备份与后槽内容及可见性保护仍未完成，阶段 0 未出线。
- 前轮五探针部署：`%TEMP%/kingdom-two-mod-phase0-ui-20261213-021944-7c1be12d/LogOutput.after.log` 确认 owner 5 个目标各 1 个 Postfix、其他记录 0；Chainloader 完成，无旧 runtime 或 failure。安装通过，正常退出用时 0.98 秒；额外观察 60 秒后仍仅 `ApplyToScene` 采样 1 次，其余四项均为 0，UI 观测未验收。
- 部署 DLL SHA-256：`E6B461BB849859A5CAED23F15BD6970DA6B3E35A3EA3C8B79DE2333C50AA5290`。前后 9 个文件、6 个目录集合不变，仅 `Player.log`、`Player-prev.log` 更新，其他 7 个文件 hash 不变。
- 既有 2 项 P1 与 P2 修复（cache／alpha／canvas、finally close）已由 `4e6cab64` 复审通过，不重复修复。不启用旧 Host 的独立只读观察器涉及 3 个文件，P1 修复后由 `b6935fb1` 复审通过，已部署并验证运行。
- 前轮观察器证据 `%TEMP%/kingdom-two-mod-observer-20261213-023742-e7779c12/LogOutput.after.log`：3 个目标各 1 个 Postfix、其他 0；观察器挂载 1 次、心跳 5 次、场景 `loader`→`main`。`Menu`／`SaveSlotsMenu` 各发现并检查 1 个实例，激活数和读取失败数均为 0，槽列表未激活。`ApplyToScene` 采样 1 次，其余两项为 0；无查询错误、旧 runtime 或 failure 记录。
- 部署 DLL SHA-256：`E6B5C542E066E28DD77D26CAA6DDCD7DF4F0EB00FA868CEA7C4D25945734E42B`。正常退出 0.96 秒；9 个文件、6 个目录的集合不变，仅两份 Player 日志变化，其余 7 个文件 hash 不变；未读取槽内容。
- 最新流程实测 `%TEMP%/kingdom-two-mod-flow-20261213-025600-24aa2f6b/LogOutput.after.log`：本插件 3 个目标各 1 个 Postfix、其他 0；12 次心跳记录 `Preload → ShowSaveWarningScreen → ShowingSplash → LoadingMainScene → BuildingLevel → RunningGame`。稳定状态 `Playing`，`playable=true`、`introComponent=true`、`inputDeviceIdentified=false`、`continueButtonPressed=false`、`timeScaleZero=false`，`Menu`／`SaveSlotsMenu` 均未激活。`ManualLogSource` 注册警告已消，`engagement=unknown (TypeLoadException)` 仍在，不能据此判定无提示。
- 前轮部署 DLL SHA-256：`6E4F43AA0028A8C5EF1EFE3F6A2CD2E5A5C2236BB60A4C7CA67996252110AE13`。无输入，正常关闭用时 1.11 秒；9 个文件、6 个目录无增删，7 个存档文件 hash 不变，仅两份 Player 日志变化。
- 本轮 UI 面板层实证：用户亲自打开并确认存档列表已显示；主 agent 未发送键鼠或菜单输入、未关闭游戏。主会话定向核对 `BepInEx/LogOutput.log` 第 30、62 行：Setup 快照与可见性检查通过的同实例候选配对 `Save Slot 1` → 原始 `Setup` 参数 `0`、`_slotIndex=0`（`panelSlotIndex`）、`listIndex=0`；`Save Slot 2` 至 `Save Slot 10` 分别对应三项索引 `1` 至 `9`。不是从 `listIndex=0` 反推首槽，日志本身也不证明最终渲染。
- 本轮证据：`%TEMP%/kingdom-two-evidence-20261213-102426-585-999fc7f9/phase0-slot-ui.log`（owner 校验、槽号 Setup 快照、含 `sameInstanceSetupArg` 的完整 heartbeat）；SHA-256 `6C049303E72500973463205BC3745ACEEEF842B4F3747A97327B269C9EFB7D91`。同目录 `manifest.txt` 记录源日志末次写入 `2026-12-13T10:24:21.5966851+08:00` 及 `2026-12-13T10:24:26.5854421+08:00` 只读进程查询（`KingdomTwoCrowns`，PID `1180`，仍在运行）。本轮未做日志变化或存档 hash 前后对照，未读取存档正文。
- 原生证据归档：`%TEMP%/kingdom-native-y5CtAB/`，含重跑脚本、完整输入 SHA-256、Interop token→RVA 及原始指令片段，见 `README.md`、`interop.txt`、`native.txt`。`Setup` 在 `0x20DD8A2` 写 `this+0xE0`；Interop `_slotIndex` getter 按字段名解析运行时偏移，未硬编码 `0xE0`，同实例日志交叉确认。面板从该位置取索引并原样传给 `LoadCampaign`、`StartNewCampaign`、`RestartCampaign`、`DeleteCampaign`（调用 RVA 分别为 `0x20DE395`、`0x20DBA75`、`0x20DB780`、`0x20DB7EE`）。
- 原生存储证据：`%TEMP%/slot-native-mhNuOz/`、`%TEMP%/slot-follow-UAo7FI/`（`3382e8ad` 独立复核 DLL 输入及 PE 证据通过）。普通非 demo 分支 `campaignIndex=0, land=0, challengeId=0` 形成逻辑名 `island-v35-c0-l0`；Global 静态 `filename` 与实例 `data` 已证传入 `Filer.SaveAsync`（调用 RVA `0x1F73EAE`）。不等于提交成功；物理路径、完成回执、后槽内容及可见性保护、首槽备份和原生写入守卫仍未证实，阶段 0 未完成。
- 保存回调：`%TEMP%/filer-wU3HR5/`（`3382e8ad` 已复核输入、PE 与枚举）。`Filer.SaveAsync` 正常路径取得 `IAgent.SaveFileToDiskAsync` 的 Task 结果后原样传给 callback。`SaveLoadResult` 是位标志（十六进制：Pending=01、Save=08、Success=40、Failure=80、Cancelled=2000），不能按非零判成功；返回取消标志不同于 Task 异常或取消，后两者不保证回调。后端实际提交仍未证实，默认适配器保持 `Unavailable`。
- `Menu.SaveSlotsPanelResult` 显式布局为 `ResultState@0 / CampaignIndex@4`；`StartNewCampaign` 写状态 2（`LoadCampaign`）和索引后调用 `HideOne`，本身不是创建。独立复核 `75a94dff` 确认核心连接（见归档 `README-followup.md` / `native-followup.txt`）：`Menu.__ShowMainPanel_d__262.MoveNext` 在 `0x1CE8575` 读取结果的 `CampaignIndex`，在 `0x1CE859E` 写入共享存储 `[[[image+0xCA8BA80]+0xB8]+0x14]`；Director 创建（`0x2177BAD`）与切换当前战役（`0x2177E12`）均从同一地址表达式读取索引。创建路径以 `GlobalSaveData.loaded+0x3C` 的零判定控制进入创建，传 `challengeId=0`，走按同一索引扩展列表的普通战役分支。尚未完整追通菜单状态 2 到 Director selector 的映射，也未证明同次操作的时序、中途无其他写入、共享存储对应的原生字段名、所选槽文件是否存在的判定，以及落盘、自动保存、删除目标或后槽安全。真实写入保持禁用。
- 0B 已通过源码边界断言并完成实机 startup selector 六步预览测试，但阶段 0 仍未出线；本次 F8/F9 仅证明内存预览，不证明真实开档、存读档、持久化目标、首槽写入守卫或后槽保护。原版菜单路径仍未实测。
- 0B 前版实机历史：首轮停在 LANDS→Normal→原版 Start 页，未按原版 Start；当时 F8 未能进入新版预览。随后 Steam 一次启动请求卡在「正在启动／正在同步云」；对独立等待窗口仅做截图/OCR并关闭等待窗口，再发一次 URI，仍未生成游戏 PID。该历史阻塞已由之后运行中的游戏解除，不再作为当前未验收结论。
- 最新 startup 预览实测 `%TEMP%/kingdom-preview-startup-f509/run-1215/`，游戏 PID `10100`，真实前台 `UnityWndClass` HWND `1639898`；部署 DLL SHA-256 `F509C377BB9D0EE44538D3CEE7D068F6593723D29A3A4C35DE84E74544702AF4`，入口源码 SHA-256 `ED22F681AE3302A993438B0CA40DE503BD96BE9DFD7725F4D56F9845C54BE9DC`。owner 核验：`targets=3`，`CampaignSaveData.ApplyToScene`、`BiomeSelect.ChangeSelectedDifficulty`、`SaveDataPanel.Setup` 各 1 个 Postfix，`other patch records=0`；入口 startup selector 挂载日志通过，六步无 preview failure。
- 六步键盘与日志证据（`actions.log` 精确时间）：12:18:48.548 F8 `scan=66` → `f8-open.log` `Five-island preview opened.`；12:19:02.384 F8 → `f8-confirm-screen.ocr.json` 识别「仅以第 1 槽为目标」及「F8 准备五岛战役／F9 取消」；12:19:35.897 F8 → `f8-prepare.log` 明确 `Five-island in-memory preview prepared; no campaign started.`；12:19:47.614 F9 → `f9-cancel.log` `Five-island preview canceled; session cleared.`；12:19:59.434 F8 → `f8-reopen.log` 再次 `Five-island preview opened.`；12:20:18.148 F9 → `f9-final.log` 再次 `Five-island preview canceled; session cleared.`。每次 SendInput down/up 均为 `1/1`、x64 `cbSize=40`、100 ms 按住；每步均核对 Unity 窗口前台，窗口 OCR 在准备页识别「准备完成：仅内存预览」「5 座岛屿 · 第 1 槽」。中文 OCR 关键字可辨，不代表完整美术验收。
- 同目录 `save-before.sha256.json` 与 `save-live.sha256.json`：9 个文件，7 个 Release 路径及 hash 无差异，其他非日志文件无差异，只有 `Player.log` 一项变化（`Compare-Object` 显示该路径前后两条记录，非两份日志变化）；本轮未关闭游戏，尚无退出后对照。结束进程检查 PID `10100` 仍响应，停留启动选择页，preview 已取消。
- 2026-12-13 19:06 只读 backend 部署：复核 loader 预览取消，PID 10100 正常 WM_CLOSE 退出；`%TEMP%/ktc-backend-20261213-190441/` 已新备份旧 DLL/PDB、日志、完整存档树，PDB 40 项及 CodeView 通过，部署 DLL SHA-256 `9E845DA33DA9B77A7305DF85E8C0F1A34753BF31B685B7E79CBD5D7A64BF883A`、PDB `FDB2514A2D04C7438E9ABF30F4C7787664EFDF9DEED3CD55696A4758E0716C78`。单次 Steam 701160 请求遇 `SynchronizingCloud syncfailed` 安全停，未启动新进程，backend 未观测；部署前与阻塞停点 9 文件（含 Release 7）及 6 目录无增删、文件 hash 无变化，非新版运行退出验证。阶段 0 未完成，native writer 未接。
- 2026-12-13 20:04 续测：Steam 既有 Action 12 在用户处理提示后完成，未再发 URI。部署 DLL/PDB SHA-256 分别为 `9e845da33da9b77a7305df85e8c0f1a34753bf31b685b7e79cbd5d7a64bf883a` / `fdb2514a2d04c7438e9abf30f4c7787664efdf9deed3cd55696a4758e0716c78`。`%TEMP%/ktc-backend-20261213-190441/run-20261213-200347/LogOutput.closed.log` 第 16 行 owner 3 目标各 1 Postfix、other 0，第 18 行 observer attached，第 25 行原生 backend 为 `DotNetAgent`；未见 Error/Fatal/Exception，既有 Il2CppInterop 警告 1 条。PID 11732 在 `loader` 从 UnityWndClass HWND 2163590 正常 WM_CLOSE 退出，最终 gameCount=0。运行中→退出后 9 文件、6 目录及 7 Release 文件无增删、非日志哈希不变（运行中 `Player.log` 被锁，未获得哈希）；对 190441 备份的对照跨度含用户处理 Steam 提示，仅两份 Player 日志哈希变化。仅确认 backend 身份，不证明持久化或槽位保护；阶段 0 未完成，native writer 未接。
- `DotNetAgent` 保存静态证据：`%TEMP%/dotnet-save-ipjBVL/`（`86768762` 定向复核通过，原 2 项 P2 均已关闭）。已补齐分块上限 `0x2000` 的原始 metadata 与 helper 字节映射；本轮原生调查收口。精确 `0x48` 只表示本地 Close、Copy 覆盖、Delete 临时文件均正常返回，非原子提交或云完成；Copy 或后续 Delete 失败时目标仍可能已改变，`0x288` 不是未写入证明。
- [`FirstSlotNativeSaveResultClassifier`](src/Models/FirstSlotNativeSaveResultClassifier.cs) 无运行时调用方；SDK 8 Release 构建 0 错误、1 条既有 `MSB3246`。`%TEMP%/firstslot-native-result/Tests.csproj` 直接编译实际源码，16 个具名用例和全 65,536 个 16 位输入均通过，仅精确 `0x48` 有本地成功证明；`86768762` 独立复跑 65,552 次判定通过，源码与 PDB 核验通过。未来真实适配器须独立核验操作身份与完成，缺回调则结果未知、不重试。真实 writer 保持 `Unavailable`；原生首槽备份、后槽保护及隔离写入环境未验，阶段 0 仍未出线。
- [`FirstSlotGlobalDocumentComparer`](src/Models/FirstSlotGlobalDocumentComparer.cs) 仅离线比较两份已解码 Global JSON，完整校验后只排除顶层 `campaigns[0]`；结果不是 UI 槽位映射、完整持久化相等或写权限证明。`%TEMP%/firstslot-global-doc-ce8ik3/Tests.csproj` 显式编译实际源码，61 个合成用例通过；SDK 8 Release 构建 0 错误、1 条既有 `MSB3246`，测试和主产物的 PDB 源码校验通过。未接运行时、未读真实存档、未部署；`7afd1db2` 独立静态复核通过，主线程使用 SDK 8 明确路径复跑 61 项全部通过。`%TEMP%/slot-schema-SpjPfL/` 的 `Global.get_loaded` → `UnityJsonUtility.ToJson` → hash 变化时调用 `Util.CompressData(string)` 静态证据及归档表述经 `ddd65ebe` 复核通过，两项 P2 均已关闭；48 个字段仅为持久化候选，不是完整 schema 证明。阶段 0 未出线，真实 writer 仍为 `Unavailable`。
- 隔离写入环境预检（非提权、只读）：Windows 10 Pro 22H2 x64（`19045.6466`），固件虚拟化与 SLAT 均为 `True`，`HypervisorPresent=False`。定向 `Win32_OptionalFeature` 查询确认 `Containers-DisposableClientVM`、`Microsoft-Hyper-V-All`、`Microsoft-Hyper-V-Hypervisor`、`Microsoft-Hyper-V-Services`、`VirtualMachinePlatform` 均为 `InstallState=2`（已禁用，不再是 unknown）。硬件支持不等于环境可用：须由管理员启用 Windows Sandbox 功能（可能需重启），再实测 Sandbox 启动与隔离边界，并验证同一游戏 build 能经官方 Steam 启动链在全程断网的来宾内通过授权并运行。真实 writer 仍为 `Unavailable`，阶段 0 未完成。
- 0B 仍限内存展示，未开战役；原版菜单路径、真实开档、持久化映射、存读档与后槽保护未验。阶段 0 仍进行中、未出线；真实存储保持未接入，证据不足默认拒绝。
- 0.4 已备份原 DLL、日志与存档；部署 DLL SHA-256：`7B1D73F71FC632AABF58048C379C54C7E89ED157EC167D07D37106BB773FEEE8`。证据目录：`%TEMP%/kingdom-two-mod-phase0-20261213-010504-4c215794/`。
- `LogOutput.delayed-post-close.log`：本插件 owner 命中 2 个目标，各仅 1 个 Postfix，其他补丁记录为 0；诊断模式、Chainloader 完成，`ApplyToScene` 采样 1 次（`VeryHard=4`）；旧 runtime/host 与 failure 记录均为 0。
- `Steam-console-delayed-launch.log`：同一启动请求在 `CheckShaderDepotManifest` 等待 61 秒后继续，01:07:29 启动 PID 15908；是延迟，不是启动故障。`CloseMainWindow` 后 1.08 秒正常退出，未强杀、无键鼠输入、未主动开读档。
- `game-window.png` 已保存，但当前无可用图像查看，OCR 无界面标签，不认定主菜单画面。仍禁止进入用户旧档、覆盖默认入口或未经隔离创建新档。
- 启动前与退出后清单：9 个文件、6 个子目录的集合不变；仅 `Player.log`、`Player-prev.log` 更新，其他 7 个文件 hash 不变。诊断源码无新增存档读写；本次仅证明该启动退出样本未见存档变更，不证明保存路由。

### 阶段 0 出线与可选 0B 前置原型

- 阶段 0 必须同时证明：独立入口可建立独立身份和会话、可安全返回；核实首槽映射并证明仅首槽可开读档、后槽内容及可见性不变；原版入口及默认项保持不变。
- 核实同版本原版普通战役「诅咒」的实际 ID、规则与波次基线，并证明候选新战役使用同一底层规则，开档、读档、切岛均一致；明确航行保存、终局的验证路径。
- 若 0.4 只验证了诊断加载，阶段 0 仍未通过；必要时拆 0B 独立原型，先做入口/身份、再做首槽映射、备份及守卫并在隔离环境验证开读和回退、最后做难度及基线实证，单独走部署闭环再决定出线。
- 优先在「新游戏」加入独立选项。若原生注册不可行，只评估明确标记且存储仅限首槽的模组入口，记录对「从新游戏进入」的差距；证据不足标阻塞，不回退到经典覆盖。

## 阶段 1a｜独立入口、身份、存储（待做）

| 小步 | 依赖 | 完成判据 | 状态 |
| --- | --- | --- | --- |
| 1a.1 接独立入口 | 0 出线 | 可单独选择并创建；默认新游戏、原版战役、挑战及 DLC 入口保留 | 待做 |
| 1a.2 接身份与生命周期 | 1a.1 | 身份不靠生态或上次会话猜测；加载失败、回菜单、换档、切场景时默认不介入，清除绑定、缓存、异步残留 | 待做 |
| 1a.3 接保存路由 | 1a.2 | 备份与守卫生效后仅首槽可覆盖和续玩；新开、重启、删除、失败、换代、卸载均保护后槽内容及可见性 | 待做 |

- 阶段收尾：部署纯骨架，不迁移玩法；新战役仅在备份后的首槽开读；验证原版战役／挑战／DLC 入口及预置的隔离原版测试档，证实原版零玩法注入，后槽逐槽对照通过。

## 阶段 1b｜五岛航行、存读档、终局（待做）

| 小步 | 依赖 | 完成判据 | 状态 |
| --- | --- | --- | --- |
| 1b.1 五岛定义与进度 | 1a 通过 | 审计旧三岛截断、岛表兜底及缓存键；岛 4/5 不折回岛 3，越界显式报错 | 待做 |
| 1b.2 航线、科技和存读档 | 1b.1 | 两种首访顺序、4/5 号岛门槛、选岛小地图、5→1→5；各岛重启后种子、首访、科技与岛状态正确 | 待做 |
| 1b.3 全战役结算 | 1b.2 | 核对五岛主洞清除记录；最后清任一岛均可结算，重复读档不再结算 | 待做 |

- 阶段收尾：部署验证首次到岛 4/5 与返航保存点、换档及终局；五岛或结算不过，不用特色玩法替代。

## 阶段 2｜特色玩法逐项迁移（待做）

| 小步 | 依赖 | 完成判据 | 状态 |
| --- | --- | --- | --- |
| 2.1 君主 Q | 1b 通过 | Miriam、Gebel、Alfred、Zangetsu 的开局/解救与原版付费切换可用；Q 实际效果、取消和冷却正确 | 待做 |
| 2.2 坐骑 W | 1b 通过 | 特色坐骑点位可达，原生能力有效；2 岛猫车替换雄鹿，验证冲刺、与火蜥蜴独立解锁、换乘、返航及续玩；上下马、换马不串槽或残留 | 待实机 |
| 2.3 神器 E | 1b 通过 | 逐一验证计划第 3 节六件神器，每人一件、付费切换；原任务可返航补做，不阻塞出航；特效、取消、冷却及 Q/E 隔离正确 | 待做 |
| 2.4 狂战士 | 1b 通过 | 石科技及 5 级主城满足时药水屋可落位，原生支付、工匠转职可复现 | 待做 |
| 2.5 火贤者 | 2.4 | 贤者改塔、支付、药水强化与升降级可复现，库存和单位状态读档正确 | 待做 |
| 2.6 地图内容 | 2.1～2.5 | 多种子核对各岛资源清单、左右小门数和随机点位，检查间距、可达性与任务动线；按解锁点占地和两端往返耗时逐岛调整加长幅度。验证 5 岛号角贤者、各岛部分解锁和小地图同步 | 待做 |

- 阶段收尾：逐项覆盖点位/动线、支付、换装、返航、读档及原版隔离；不把旧定制价格当原生价格，无可靠路径的内容标阻塞。

## 阶段 3｜一次性钻石（待做）

| 小步 | 依赖 | 完成判据 | 状态 |
| --- | --- | --- | --- |
| 3.1 单点原型 | 2 通过 | 一份固定奖励按战役/岛/点位归属；未开、开后未拾、已拾三种状态可恢复 | 待做 |
| 3.2 扩至五岛 | 3.1 | 按固定岛号验证 +3、+3、+4、+4、+5，共 +19；同岛重载、返航、换代及双人同时交互不重复发放 | 待做 |

- 阶段收尾：原版对照金币产量、物价、招募、钱包容量与消费不变；无补钱包、可循环钻石或 F10 全局开关。

## 阶段 4｜按所选难度基线和首访顺序增加数量（待做）

| 小步 | 依赖 | 完成判据 | 状态 |
| --- | --- | --- | --- |
| 4.1 普通夜对照 | 3 通过且有阶段 0 基线 | 同版本、种子、岛、日期、难度，并对齐天气、进度、侧向、玩家数；分别记录蓝图、实际出场、峰值、触发次数 | 待做 |
| 4.2 普通夜增量 | 4.1 | 可比波次实到人数超出基线；不改 HP、其他单体属性和调度，不填零生成窗口 | 待做 |
| 4.3 血月增量 | 4.2 | 双侧增量可核，保留周期与触发次数，不重复扩量 | 待做 |
| 4.4 拆门反扑 | 4.3 | 当日、次日、读档均无额外重复调度；不吞掉原版合法事件 | 待做 |
| 4.5 峰值与性能 | 4.2～4.4 | 双侧与子怪计入预算，测池容量/回收、帧时间与双人峰值；只调新增量，不压低诅咒基线 | 待做 |

- 阶段收尾：部署覆盖普通夜、血月、反扑与单体属性对照；不可比样本明确标注，性能与数量冲突未解则不通过。跨生态混编另列后置，不算数量证明。

## 阶段 5｜本地双人、HUD 与隔离总回归（通用 HUD 已独立发布）

| 小步 | 依赖 | 完成判据 | 状态 |
| --- | --- | --- | --- |
| 5.1 P2 生命周期与归属 | 4 通过 | 无神器/有神器档分别测加入、交易、换马、离开重加和双人读档；分别核验两人 LB/LT/RB 对应君主/坐骑/神器、RT 奔跑，键盘 Q/W/E 和设备提示切换；无串键和重复施放，钱包、外观、能力独立 | 待实机 |
| 5.2 HUD 分屏 | 5.1 | 两人遥测独立，上下分屏及短窄窗口无串位；F6 切整体 HUD，F7 独立切 POI；退出双人恢复单人布局 | 通用人数与地图分屏模拟通过，手柄实测与五岛技能界面待做 |
| 5.3 总隔离与回归 | 5.2 | 首槽新战役与预置原版测试档交替读回；原版经典／其他战役／挑战／DLC 无玩法注入、额外写档、输入和冷却干预，后槽逐槽对照通过 | 待做 |

- 阶段收尾：部署最终候选，回归独立开档、五岛终局、特色玩法、经济、数量难度、双人与原版模式；未验证项不得记为交付通过。
