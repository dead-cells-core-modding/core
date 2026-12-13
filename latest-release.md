# Release Notes - 35.17.1

## Feature

- Bytecode mixins: add HlMixin with inject, overwrite and patch attributes, supporting head, tail, return, call, field and allocation injection points plus argument and local capture.
- Bytecode editing: add a high-level editable instruction model and binary writer so Hashlink bytecode can be parsed, modified and re-serialized.
- GameProxy pipeline events: allow mods to inject cache metadata, configure the proxy compiler, run after the proxy is loaded, and modify parsed bytecode before the VM starts.
- Pseudocode generation: allow mods to request pseudocode for specific functions and validate generated bodies against an opcode hash before switching to the C# version.
- Mod loading: replace the legacy plugin system with the default mod loader, add a mod info postprocessing event, and merge the default mod loader into ModCore.
- Game lifecycle: split the monolithic game module into dedicated modules for boot, CDB, save, splash, achievements and misc behavior.
- Debugging: dump modified hlboot bytecode to the cache directory for inspection.
- Error reports: redact user, domain and machine names and fall back to a text editor when automatic opening fails.
- Build: migrate build automation from NUKE to Cake Frosting.
- Docs: add core developer documentation covering architecture, modules, events, interop, hooks, patching and framework comparison.

## Fix

- Pseudocode patching: skip the patcher when the C# code version is unavailable and allow patching when the head guard overlaps exception handlers.
- Build: build the MDK before the core assemblies and fix the TinyCC output path.

---

**Code signing policy**: Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).

# 更新说明

## Feature

- 字节码 Mixin：新增 HlMixin，支持注入、覆盖和补丁属性，可在方法头部、尾部、返回、调用、字段访问和对象分配处插入，并支持捕获参数和局部变量。
- 字节码编辑：新增高层可编辑指令模型和二进制写入器，支持解析、修改并重新序列化 Hashlink 字节码。
- GameProxy 生成流程事件：允许模组注入缓存元数据、配置代理编译器、在代理加载后执行，并在虚拟机启动前修改已解析的字节码。
- 伪代码生成：允许模组为指定函数请求伪代码，并在切换为 C# 实现前通过操作码哈希校验生成结果。
- 模组加载：用默认模组加载器取代旧的插件系统，新增模组信息后处理事件，并将默认模组加载器并入 ModCore。
- 游戏生命周期：将单一的游戏模块拆分为启动、CDB、存档、启动画面、成就和杂项等独立模块。
- 调试：将修改后的 hlboot 字节码导出到缓存目录以便检查。
- 错误报告：隐匿用户名、域名和计算机名，并在自动打开失败时回退到文本编辑器。
- 构建：将构建自动化从 NUKE 迁移到 Cake Frosting。
- 文档：新增核心开发者文档，涵盖架构、模块、事件、互操作、钩子、补丁和框架对比。

## Fix

- 伪代码补丁：在 C# 代码版本不可用时跳过补丁器，并允许在头部守卫与异常处理区域重叠时进行补丁。
- 构建：先构建 MDK 再构建核心程序集，并修正 TinyCC 的输出路径。

---

**代码签名政策**: 免费代码签名由 [SignPath.io](https://about.signpath.io) 提供，证书由 [SignPath Foundation](https://signpath.org) 颁发。
