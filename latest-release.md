# Release Notes - 35.16.3

## Feature

- Removed the unused HLC native compilation backend and the reserved Android/arm64 backend, simplifying the supported platforms to Windows x64 and Linux x64.
- Added value equality and hashing for Haxe enums and Hashlink objects so proxies compare by their underlying runtime value.
- Added raw global access support to pseudocode DLL generation.
- Optimized pseudocode DLL generation with new IR peephole and IL stack-store elimination passes, faster data-container and basic-block processing, cached compiler lookups, and longest-first parallel scheduling.

## Fix

- Aligned native interop signatures and struct layouts with the updated Hashlink runtime.
- Fixed invalid IL emitted for casts, enum access, and nullable constants during pseudocode DLL generation.
- Resolved inherited toString and special methods across base types in pseudocode class generation.
- Fixed the 64-bit dynamic get hook invoking the wrong original function.

---

**Code signing policy**: Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).

---

# 更新说明

## Feature

- 移除未使用的 HLC 原生编译后端与预留的 Android/arm64 后端，将支持的平台简化为 Windows x64 与 Linux x64。
- 为 Haxe 枚举与 Hashlink 对象新增值相等与哈希语义，使代理按底层运行时值进行比较。
- 为伪代码 DLL 生成新增原始全局变量访问支持。
- 优化伪代码 DLL 生成，新增 IR 窥孔与 IL 栈存储消除流程，加快数据容器与基本块处理，缓存编译器查找，并采用最长优先的并行调度。

## Fix

- 对齐原生互操作签名与结构体布局，以适配更新后的 Hashlink 运行时。
- 修复伪代码 DLL 生成中类型转换、枚举访问与可空常量产生的无效 IL。
- 修复伪代码类生成中跨基类解析继承的 toString 与特殊方法的问题。
- 修复 64 位动态读取钩子调用了错误的原函数的问题。

---

**代码签名政策**: 免费代码签名由 [SignPath.io](https://about.signpath.io) 提供，证书由 [SignPath Foundation](https://signpath.org) 颁发。
