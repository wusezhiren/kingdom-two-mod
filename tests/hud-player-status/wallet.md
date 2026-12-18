# 钱包读数核对

HUD 1.3.0 的埃及分屏实机画面中，两个玩家的金币和宝石都显示了同一个异常的大数。旧测试岛使用的是 `Wallet.Coins` 和 `Wallet.Gems`。新版改回这两个具体类型的 getter，绕开会返回错误读数的 `CurrencyMap<int>` 泛型字段包装。

在本机 Steam build 27444405 的原生代码中，`Wallet.Coins` 和 `Wallet.Gems` 分别用金币与宝石的枚举值调用同一个 `Wallet.GetCurrency`，返回 `Int32`。原生 `Player.coins` 和 `Player.gems` 也分别转发到这两个钱包 getter。适配器在读取前后检查玩家和钱包是否仍在当前场景，以及钱包是否仍属于该玩家。钱包缺失、归属冲突或读取失败时显示破折号。
