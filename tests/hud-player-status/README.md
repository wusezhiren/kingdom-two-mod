# 双人玩家状态核验

以 .NET 8 SDK 运行 `dotnet run --project tests/hud-player-status/PlayerStatus.csproj -c Release`。指定 `-p:GameDir="游戏安装目录"` 时用 `dotnet build` 编译原生接口版本。该版本没有可执行入口。

Steam build 27444405 中，原版 Player 预制件的 `Player` 和 `Wallet` 组件位于同一个游戏对象。适配器用 `Wallet.Coins` 和 `Wallet.Gems` 取余额，读取前后复核钱包归属和场景。当前坐骑由 `Player._steed` 和 `Steed._Rider_k__BackingField` 双向校验，数值取 `Steed._Stamina_k__BackingField`，状态指标取 `_tiredTimer`、`_puffActive` 和 `PuffThreshold`。

体力由原生 `0–1` 四舍五入显示为整数百分比。下马显示“坐骑 无”，坐骑归属无法核实时显示破折号。通过相邻采样观察到体力上升时可显示“恢复中”。疲惫倒计时按原生结束时间和当前游戏时间的差计算，优先于喘息、恢复中和低体力。

合成场景覆盖两人不同余额与体力、交叉引用、换马、下马、P2 退出重进、场景切换、缺失数据、零值和非有限浮点。实际 P2 钱包引用与体力变化仍需在隔离环境验证。
