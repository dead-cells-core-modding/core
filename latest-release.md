# 更新说明

## Feature

- HashlinkNET.Bytecode：在读取用于生成伪代码 DLL 的启动字节码时，支持 Hashlink 字节码 v6 和 v7 格式，包括解析函数名、枚举参数名、变量作用域结束位置和构建 ID 校验，以及新增的 Guid、Prefetch 和 Asm 指令。
- HashlinkNET.Compiler：对包含异常陷阱的函数执行窥孔优化和栈存储优化，在保证异常处理器所读取的寄存器仍然活跃的前提下，降低伪代码 DLL 的编译开销。
- ModCore：新增模组菜单返回导航，提供选项区块历史记录和默认关闭处理，可返回上一级菜单。
- 诊断信息：将互操作、代理和工具链中原本空泛的异常替换为更具描述性的消息。

## Fix

- HashlinkNET.Compiler：修正 Trap、EndTrap 和 Catch 的处理，并基于控制流推导异常区域的嵌套关系，同时加入栈平衡校验和最大栈校验，使包含陷阱的函数不再产生无效 IL 或 JIT 失败。
- HashlinkSharp：使对象句柄的释放具备幂等性，并防止已释放的槽位在根扫描时被重复回收。
- ModCore 与 Steam：将 DCCM 模组开关迁移至 Steam 平台模块，并从游戏内 Steam 模组列表中隐藏 DCCM 创意工坊条目。
- SteamLauncher：仅下载包含 modinfo.json 的创意工坊项目，跳过非 DCCM 的创意工坊内容。
- HaxeProxy：将 Haxe 枚举的不等运算符改为可空，与相等运算符保持一致。
- DCCMTool：移除已过时的基于字节码映射的调试命令及其底层工具。

---

**代码签名政策**: 免费代码签名由 [SignPath.io](https://about.signpath.io) 提供，证书由 [SignPath Foundation](https://signpath.org) 颁发。

# Release Notes - 35.16.4

## Feature

- HashlinkNET.Bytecode: support Hashlink bytecode format v6 and v7 when reading the boot bytecode used for pseudocode DLL generation, including function names, enum parameter names, variable scope ends, build id validation, and the new Guid, Prefetch and Asm additions.
- HashlinkNET.Compiler: run peephole and stack-store optimizations for functions that contain exception traps, reducing pseudocode DLL compile cost while keeping registers read by exception handlers alive.
- ModCore: add mod menu back navigation with an options section history and a default close handler that returns to the previous section.
- Diagnostics: replace bare exceptions with descriptive messages across the interop, proxy, and tooling layers.

## Fix

- HashlinkNET.Compiler: correct Trap, EndTrap and Catch handling and derive exception region nesting from control flow, together with stack-neutrality and max-stack verification, so functions with traps no longer produce invalid IL or JIT failures.
- HashlinkSharp: make object handle release idempotent and prevent a freed slot from being reclaimed twice during root scanning.
- ModCore and Steam: move the DCCM mod toggles into the Steam platform module and hide the DCCM Workshop entry from the in-game Steam mod list.
- SteamLauncher: only download Workshop items that contain modinfo.json, skipping non-DCCM Workshop content.
- HaxeProxy: make the Haxe enum inequality operator nullable to match the equality operator.
- DCCMTool: remove the obsolete bytecode-mapping based debug command and its backing tooling.

---

**Code signing policy**: Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).
