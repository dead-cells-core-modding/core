# Release Notes - 35.17.2

## Feature

- HashlinkSharp: added a lock-free fast path for object handle lookup and cached closure delegate creation to reduce marshaling and invocation overhead.
- ModCore: the Delayer fix is now applied through bytecode mixins at load time and can be toggled in the core modding options menu.
- Sample: added the AnyAspectRatio sample mod, which removes stage size clamps, adjusts the view scale, and manages the game window for arbitrary aspect ratios.
- Tests: added test coverage for field access without value caches and lossless bytecode patching, along with handle lookup and field access benchmarks.

## Fix

- HashlinkSharp: reclaimed dead handle slots at the end of the GC root scan to prevent handle table slot leaks.
- ModCore: fixed object-like arguments passed to dynamic registers by mixin call closures so they are no longer incorrectly boxed.
- ModCore.Common / ModCore.Native: corrected the GC-before native event identifier typo.
- ModCore: hardened exception handling and error handler cleanup across the Hashlink VM boundary.

---

**Code signing policy**: Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).

# 更新说明

## Feature

- HashlinkSharp：为对象句柄查找新增无锁快速路径，并缓存闭包委托创建结果，降低封送与调用开销。
- ModCore：Delayer 修复改为在加载阶段通过字节码 Mixin 应用，并可在核心模组设置菜单中开关。
- Sample：新增 AnyAspectRatio 示例 Mod，支持任意宽高比下的舞台尺寸与视野缩放调整以及游戏窗口管理。
- Tests：新增无值缓存的字段访问与字节码无损补丁测试，并补充句柄查找和字段访问基准测试。

## Fix

- HashlinkSharp：在 GC 根扫描结束时回收已失效的句柄槽位，避免句柄表槽位泄漏。
- ModCore：修复 Mixin 调用闭包向动态寄存器传递对象类参数时被错误装箱的问题。
- ModCore.Common / ModCore.Native：修正 GC 前原生事件标识符的拼写错误。
- ModCore：加固 Hashlink VM 边界的异常处理与错误处理器清理逻辑。

---

**代码签名政策**: 免费代码签名由 [SignPath.io](https://about.signpath.io) 提供，证书由 [SignPath Foundation](https://signpath.org) 颁发。
