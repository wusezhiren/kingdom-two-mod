# 沙盒测试岛进度与已知问题（2026-12-10）

本文记录当前工作区的实现进度、最近一次有效回归结果、尚未闭环的问题和复验步骤。基线提交为 `2743c3c`，本轮改动尚未提交前均以工作区为准。

## 已落地功能

- 经典战役第 1 岛固定为沙盒测试岛：地图加宽、建筑集中投放，并在建筑全部放置完成后再回填未被占用的树木。
- 默认坐骑改为狮鹫；`SandboxRemoveAllForest=true` 会移除全岛森林，便于快速扩建；`SkipStartupSplash=true` 跳过主菜单前的片头动画。
- 沙盒建筑名单包含采石场、铁矿、四类雕像、马厩、贤者屋、投石车、盾牌商店、君主切换神龛、神器切换商店等，并支持旧档补放。
- 神器与君主默认解锁；12 件神器均可加载、切换和释放技能；君主切换后连续释放技能的问题已修复。
- 本地分屏合作补丁会自动关闭合作提示框，P1/P2 均可生成并显示独立 HUD 统计。
- 新增实机自测框架：`BuildingInteractionSelfTest`、`SandboxPaySelfTest`、`SandboxFeatureSelfTest`，可通过 `SandboxPaySelfTest=true` 或 F9 触发。

## 最近一次有效回归

| 测试 | 结果 |
| --- | --- |
| `InteractionSelfTest` | `verdict=PASS`，`rows=148 active=144`，P1/P2 可选建筑各 112，可付费各 113 |
| `PaySelfTest` | `pass=102 fail=1 skip=1`（工坊油桶判定修复前的版本） |
| `FeatureSelfTest` | `verdict=PASS`，君主技能 `abilityPass=4 abilityFail=0`，神器 `artifactPass=12 artifactFail=0` |

已确认修复：升级后读取已销毁对象的空引用、`PayableUpgrade` 真实升级、`GemGuard`、Cabin、Statue、Shield、Workshop、Catapult、反神器商店的 P1/P2 付费路径、P1/P2 连续两次技能释放，以及分屏提示框导致的 `timeScale=0` 卡死。

## 本轮已改但尚未复验

- `P2:PayableWorkshopBarrel:Barrel:Left` 曾出现“扣钱但场上油桶数量不变”。判定已改为同时检查 `Catapult.queuedOilBarrels` 与 `_oilQueueIndex` 的队列签名 `CatapultQueueSignature()`，油桶结算观察窗口从 1.2 秒延长到 3 秒。代码已编译并部署，但还没有跑出有效的完整回归。
- 已给 `BuildingInteractionSelfTest` 的每行诊断增加 `crown=` 字段，用于判断 P2 建筑不可交互是否与 P2 没有皇冠有关；该诊断尚未在最新 DLL 上跑出结果。

## 已知问题

| 问题 | 当前状态 |
| --- | --- |
| P2 工坊油桶付费 | 旧结果扣钱后 `barrels 2->2 new=0`；新队列判定待完整回归确认 |
| P2 君主切换商店不可选 | `selected=False/True`、`playerSelected=True`，但 `canSelect=False`；P1 正常，P2 神器商店正常 |
| 2P 部分建筑不能交互 | 可能与 P2 皇冠状态有关；需读取最新日志中的 `crown=True/False` 后再决定同步皇冠还是调整测试范围 |
| 上一轮 run4 提前退出 | BepInEx 日志停在约 `01:11:38`，`Player.log` 未见明确崩溃异常；需重启后确认是否偶发 |
| 编译警告 | `SandboxFeatureSelfTest.cs` 仍有 4 个 nullable 警告，不影响 0 error 构建 |

## 当前环境与产物

- 最新部署 DLL：`BepInEx\plugins\KingdomThreeIslands.dll`，大小 `395264`，时间 `2026-12-10 01:10:38`。
- 测试存档备份：`%LOCALAPPDATA%Low\noio\KingdomTwoCrowns\Release\global-v35.pretest-20261210-0115.bak`。
- 当前配置 `SandboxPaySelfTest=true`，提交前或交付前应改回 `false`。
- 游戏进程当前已退出；需要重新启动最新 DLL 才能继续回归。

## 复验步骤

1. 恢复 `global-v35` 测试存档并启动游戏，进入经典战役第 1 岛。
2. 等待日志出现 `[PaySelfTest] summary`、`[FeatureSelfTest] summary`、`[InteractionSelfTest] summary`。
3. 目标结果：`PaySelfTest pass=104 fail=0`；若仍失败，检查工坊油桶行的 `catapult` 与 `queues` 诊断。
4. 检查 P2 行的 `crown=`；确认 `ChangeRulerShop.CanSelect` 在 P2 下的失败原因。
5. 收尾时停止游戏、恢复 `global-v35`、将 `SandboxPaySelfTest` 改回 `false`，重新编译并部署最终 DLL。
