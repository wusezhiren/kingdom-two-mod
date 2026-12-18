# 首槽单文件提交与恢复

用 .NET 8 SDK 执行 `dotnet run --project tests/runtime-store/Store.csproj -c Release`。程序只使用新建的临时目录和合成数据，不接收存档路径。测试项目也可用 `-p:TargetFramework=net6.0` 构建后交给 .NET 6 运行。

## 接入条件

将 `FirstSlotRuntimeStore.cs` 和 `FirstSlotCreationStore.cs` 与现有首槽备份、策略、事务、五岛进度模型一起编译。两模块只处理普通战役 V35、当前 UI 首槽实测对应原生索引 0、十项身份可区分、首槽无外置岛文件的情形。对后槽和共享字段按原始 UTF-8 字节比较。原生菜单可见性及 Unity 对象身份仍由调用方逐槽复核。

调用方负责贯穿整个操作的独占租约，覆盖当前选档、环境、源目录、备份目录及所有其他写者。单靠 `File.Replace` 无法阻止其他进程在检查后改名或换档。无法保证互斥、映射、身份、权威派发记录或备份完整时，回调返回 `null`。不可从磁盘首项的标记反推权限。

## 创建

1. 使用 `FirstSlotOperationPlan` 和 `FirstSlotTransactionCoordinator`。原始快照冻结首项 SHA-256 与 `FirstSlotFileBackup.ObserveSides` 的摘要，单独冻结原件压缩指纹。已占用槽使用绑定到计划读取的覆盖意图，空槽使用已核实空槽的策略。
2. 由适配器调用 `FirstSlotFileBackup.PrepareBackupAsync`。同次会话在新读取凭据下调用 `Verify`，将证明加入 `FirstSlotCurrent.Facts.Backup`。新战役身份使用此次操作号、备份号、选定难度、独立代际和运行号。初始世界要求第一岛、木器时代、未达成目标，允许已有对象清单。
3. 只从经独立核验的私有原生任务获取首项和压缩输出。用 `Candidate(originalPacked, nativePacked, originalFirst, createdFirst)` 在内存拼接。冻结原件及原生派发指纹、候选压缩指纹、首项摘要和五岛进度摘要。所有摘要均为大写 SHA-256 十六进制。备份目录指向对应操作的 `<备份号>/files`。持久化外部证据后才允许派发。
4. 在适配器的提交阶段调用 `new FirstSlotCreationStore(directory, readVerified).Commit(proof, nativePacked)`。每次回调重新核实证据及租约，返回本次冻结的 `Proof`。仅在结果为 `Committed` 后用独立实例的 `Read(proof)` 重开文件获取解压字节，交给原生反序列化及逐槽可见性检查。全部通过才交付匹配的成功收据并发布续玩身份。

## 中断与逆向

- `Rejected` 表示本次未派发替换。`Unknown` 时停止后续写入，保留现场。重启后重新核实原始证据、建立本次会话的新绑定和独占租约，调用 `Recover(proof)`。只在正式文件与已验证的原件或目标一致时确认 `Uncommitted` 或 `Committed`，且只清理该操作的完整候选。不会将残留文件提升为正式文件。
- 逆向操作限于首项仍与创建时的字节完全一致。对当前最新文件另走一次独立的首槽覆盖计划和备份验证，签发新操作号和新备份号。冻结最新压缩档指纹及 `Candidate(latestPacked, originalPacked, createdFirst, originalFirst)` 的压缩指纹，构造 `Undo`。回退只从原备份提取首项，保留创建后更新的共享字段和后九槽。
- 使用新实例 `new FirstSlotCreationStore(directory, readVerified, readUndo)` 重新核实创建来源及独立逆向授权。调用 `Rollback(undo)`，成功后 `ReadRollback(undo)` 独立读回并进行原生复核。中断使用 `RecoverRollback(undo)`。切勿用整份历史备份覆盖最新共享文件。
- 日常自动保存仍使用 `FirstSlotRuntimeStore`，要求已验证的首槽身份键不变。上述创建证明在任何后续保存发生后都不能直接用于撤销当前进度。
