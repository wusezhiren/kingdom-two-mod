# BepInEx Cpp2IL 补丁

适用于 Windows x64 IL2CPP 版 BepInEx `6.0.0-be.793+dbc82f0`，对应 Unity `6000.3.8f1` 和 IL2CPP Metadata v39。补丁修复首次生成互操作程序集时，Cpp2IL 读取不完整属性定义引发的空引用崩溃。

1. 退出游戏，备份 `<GameDir>\BepInEx\core\` 中原有的 `Cpp2IL.Core.dll` 和 `LibCpp2IL.dll`。
2. 将本目录中的 `Cpp2IL.Core.dll` 和 `LibCpp2IL.dll` 一起复制到 `<GameDir>\BepInEx\core\`，成对覆盖原文件。
3. 通过 Steam 启动游戏。在首次生成互操作程序集的安装上，检查 `<GameDir>\BepInEx\interop\` 是否生成 DLL，并查看 `BepInEx\LogOutput.log` 确认插件加载。
