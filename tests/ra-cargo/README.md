# 拉神祭坛货物核验

旧测试岛记录没有可复用的三件货物交付测试。Steam build 27444405 的原生配置见 [祭坛资源复核](../ra-site/README.md)。两面镜子共用同一个 `PlayerCargoData`。经过携带或掉落后，无法仅凭原生引用确认镜子最初所在的位置。因此用两面镜子的当前位置排序，雕像单独记录。

| 所在位置 | `Place.Value` | 校验方式 |
| --- | --- | --- |
| 地面 | 关卡局部 x 的单精度位模式 | 核对当前场景、关卡父对象、持久化路径、唯一登记、有限坐标和原生货物数据 |
| 携带 | 本地玩家编号 1 或 2 | 核对实际玩家、场景、本地控制权、携带标志和原生货物数据 |
| 交付 | 收件器的 `PersistentId` | 核对 1、2 号镜位与 3 号雕像位、各自的 `IsPlaced`，并比对整个项目的 `IsPlaced` |

## 接入位置

开发构建已用 `BindRestored` 对照当前场景与上一份经核验的货物状态。它核对地面物件、携带人、三个收件器及对应付款对象，要求绑定时付款保护仍在。原生状态复核读取收件器的 `RetrieveData()` 以及携带者的 `Persistent_IBehaviour_RetrieveData()`，按运行时常量确认交付和资源 ID，分别比对玩家编号与变体。接口类型和资源实测见[祭坛元数据](../ra-site/README.md)。调用时序、落盘编码及恢复仍须实机核对。

每次成功绑定和完成搬运后，`TryReadConfirmed` 只接受与最后一次确认相符的现场。搬运未结束、对象替换、付款重入或核验失败时不得更新检查点。现有 v4 格式只能证明原布局，首岛尚未绑定或偏离布局时保留旧检查点。50 种恢复布局属于组件模拟，尚未开放动态货物存档和手动付款。

在 Unity 主线程、首岛可玩且保存和恢复均已结束时调用 `FiveIslandRaCargo.TryRead(active, project, Verified, out var state)`。调用方应事先通过 `FiveIslandRaSite.Bind` 校验祭坛结构，并在 `Verified` 中反复核验独立五岛会话、首槽、当前岛、埃及 DLC 和隔离保护。采样会扫描当前场景，可用于交互前后和恢复验收，避免每帧调用。

在宿主可动态归档后，接入以下流程。当前试玩只做静态验证，尚未开启手动付款。

1. 选择和投币阶段保留 `FiveIslandRaSite.Allows` 与原生判断。在原生提交拾取或交付前调用一次 `site.TryBeginMove(payment, player, expected)`。传入上一次核实的货物状态。返回假时阻止本次提交。该方法会从绑定的付款对象确定实际物件的局部横坐标或收件器编号，同时核对场景与本地玩家。不要对每枚金币重复调用。
2. 原生操作完成、地面对象注销和携带状态稳定后，调用一次 `site.TryFinishMove(out var observed)`。成功只表示本次拾取或交付与预期一致，由宿主另行验证保存结果。若操作取消、超时或结束核验失败，保留旧凭据，释放绑定后从已核实的状态重新绑定。等待或失败期间阻止其他付款和领奖。
3. 掉落没有收款对象，单独用 `before.AllowsMove(after, type, from, to)` 对照实际玩家编号和新登记的地面物件位置。新物件须由宿主重新绑定。

`AllDelivered` 仅证明三件货物已放置。日照、任务完成、原生领取条件和存档记录仍须单独验证。现有 v4 静态凭据只证明初始布局，不能证明携带或交付状态。

## 独立复核

以下命令从仓库根目录运行，使用内存场景和已安装游戏的只读资源及编译引用。

```powershell
node tests/ra-site/verify-assets.cjs
dotnet run --project tests/ra-site/RaSite.csproj -c Release
dotnet run --project tests/ra-cargo/RaCargo.csproj -c Release
dotnet build tests/ra-cargo/RaCargo.csproj -c Release "-p:GameDir=C:/Program Files (x86)/Steam/steamapps/common/Kingdom Two Crowns" -warnaserror
```

模拟覆盖 50 种合法场景组合，以及重复货物、错误收件器、同人多件、越级交付、非本地携带、会话切换、还原中、写盘中等拒绝情形。游戏内拾取、掉落、实际交付和重新读档仍需另做实机回归。
