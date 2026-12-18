# Release Notes - 35.17.3

## Feature

- Tests: added coverage for bindings where multiple HL function types share one C# delegate type, and for safe casts between compatible HL function types.

## Fix

- HashlinkSharp / HaxeProxy: removed the redundant preferred-type indirection, allowed multiple HL function types to share a single C# delegate type, skipped method bindings when resolving delegates, rejected conflicting proxy type bindings, and mapped pointer types to abstract types.
- ModCore.Native: added a safe-cast hook so pointer-compatible HL kinds such as bytes, type, ref, and abstract can be cast to each other when binding proxy functions.
- ModCore: bytecode modification and proxy-loaded events are now dispatched once with logging, the patched boot bytecode is cached with metadata validation, and the mod loading log now includes the mod version.
- HashlinkNET: included the HL type index in arrow function context type names so pseudocode generation no longer produces colliding context type names.

---

**Code signing policy**: Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).

# 更新说明

## Feature

- Tests：补充了多个 HL 函数类型共享同一 C# 委托类型的绑定测试，以及兼容 HL 函数类型之间安全转换的测试。

## Fix

- HashlinkSharp / HaxeProxy：移除了冗余的首选类型间接层，允许多个 HL 函数类型共享同一个 C# 委托类型，在解析委托时跳过方法绑定，拒绝冲突的代理类型绑定，并将指针类型映射到抽象类型。
- ModCore.Native：新增安全转换钩子，使 bytes、type、ref、abstract 等指针兼容的 HL 类型在绑定代理函数时可以相互转换。
- ModCore：字节码修改事件和代理加载事件现在只派发一次并写入日志，修补后的启动字节码改用带元数据校验的缓存，同时修复了 Mod 加载日志未显示版本号的问题。
- HashlinkNET：在箭头函数上下文类型名中加入 HL 类型索引，使生成伪代码时不再出现上下文类型名冲突。

---

**代码签名政策**: 免费代码签名由 [SignPath.io](https://about.signpath.io) 提供，证书由 [SignPath Foundation](https://signpath.org) 颁发。
