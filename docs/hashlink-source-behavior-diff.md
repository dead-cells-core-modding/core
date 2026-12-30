# Hashlink 1.14 -> 2.0 Source and Behavior Diff

## 版本判定

移动游戏 3.5.14 / 3.5.17 的 `libnative-lib.so` 内嵌的是 **Hashlink 1.14-era** 运行时，不是当前仓库的 2.0：

- 旧游戏导出缺少 `hl_array_bytes`（1.15 引入，2024-08-02）
- 旧游戏缺少 `hl_sys_timestamp_ms` / `hl_print_uncaught_exception` / `hl_sys_resolve_type`（1.16 引入）
- 旧游戏缺少 `hl_bsort_i64`、`hl_gc_safepoint`、`hl_gc_world`、`hl_gc_stacks_find`、`hl_type_data_size`、`hl_value_address` 等 1.16/2.0 API
- 游戏 3.5.14 与 3.5.17 内嵌运行时的 700 个共有 `hl_*` 符号中，除了 3 个生成表 `hl_init_hashes/roots/types` 大小不同，其余相同

对比基线：

- Old: `sources/native/3rd/hashlink` tag `1.14` = `03110f7e11fb76acf13312864b1d0bb700a6eda4` (2024-01-01), `HL_VERSION 0x010E00`
- Latest: current submodule HEAD `2c65b3183e0acb1532f59d7b2d93052397dad857` (`1.16-261-g2c65b318`, 2026-12-05), `HL_VERSION 0x020000`
- Complete raw diff: `docs/hashlink-1.14-to-latest-source.diff` (51 files, 17,212 insertions, 6,415 deletions)
- All 741 symbol entries: `docs/mobile-abi-diff.csv`
- All 411 common functions with instruction/callee-set diff: `docs/mobile-hashlink-behavior-diff.csv`

## 关键行为差异

### 1. 对象布局与类型/原型协议（最高影响）

`src/std/obj.c` 和 `src/hl.h` 的对象模型已经改变：

- `hl_get_obj_rt` 现在为对象 size 计算 `pad_size` 和 `largest_field`，并按最大字段大小对齐对象大小
- HPACKED 字段的对齐算法改变：旧版按 packed 内部第一个字段对齐，新版按 packed 最大字段对齐
- 对象实例 size 从旧版按字段顺序计算，改为按最大字段对齐后夹紧
- `hl_type` 的对象/原型字段从 `vobj_proto` 改为 `vobj_table`，并增加 `mark_bits` / 全局标记位支持
- `hl_get_obj_proto`、`hl_flush_proto` 跟随改动；`toStringFun` 最终仍来自 `__string` 方法，但方法表/绑定在 2.0 中使用新的运行时对象结构

影响：游戏 HLC 代码是 1.14 Haxe 编译器按旧字段偏移/旧对象大小编译的。2.0 运行时按新算法计算 `hl_get_obj_rt` 的字段 offset、对象 size 和 GC 标记信息。两者混用时，字段 offset 和对象 size 可以不一致，尤其是带 packed 字段、混合大小字段或运行时动态字段访问的对象；这会破坏对象内容、shader linker cache 及后续初始化。这是当前“870 shaders loaded 后 SIGABRT”和 `Shader missing from cache` 的主要嫌疑。

### 2. Haxe String / buffer / toString ABI

`src/std/buffer.c` 在 1.14 -> 2.0 的实质变化：

- `hl_buffer_str` / `hl_buffer_cstr` 的 NULL 文本从 `"NULL"` 改为 `"null"`
- float 格式化从 `%.9f` 改为 `%.9g`
- 增加 `HGUID` 处理
- 增加 `HSTRUCT` 分支：会调用 `toStringFun`，为空时输出 `@<type>`

`vstring` 的 `{ hl_type *t; uchar *bytes; int length; }` 布局本身没有变化。

关键兼容问题不是 buffer 源文本，而是 **toStringFun/type proto 在游戏旧编译器与最新 libhl 之间对结果的约定不同**：游戏的 `toString` 方法返回 Haxe String 对象，而 2.0 的 buffer helper 按 raw UTF-16 bytes 处理。实测：

- 直接调用 2.0 `hl_buffer_val` 时，`#version 100` 变成对象头数据
- 对 HOBJ/HSTRUCT 的 `toStringFun` 结果先解包成 Haxe String，再 append 到 buffer，shader source 恢复正常，启动从 GL context 失败推进到 `870 shaders loaded`

这部分已由 `ModCore.Mobile` 的 managed compatibility hook 适配，未修改 libhl 源码。

### 3. 动态类型与 cast 行为

`src/std/cast.c` 中可见的行为差异：

- `hl_make_dyn` 对 HVOID 直接返回 NULL
- HI32 使用 256 项静态整数缓存（`hl_dyni32`），不再每次分配
- HI64 / HGUID 分支扩展
- `hl_dyn_castp` 对象类型兼容比较从只比较 `hl_type*` 增加到 `t1 == t2 || t1->name == t2->name`
- `hl_dyn_compare` 修复整数减法溢出，改为显式大小比较
- 新增 `hl_value_address`

影响：动态值身份、整数装箱、类型 cast 和比较行为与 1.14 不再完全等价；依赖指针身份或旧比较结果的游戏代码/管理器可能改变路径。

### 4. GC、线程与栈扫描

`src/hl.h` / `src/gc.c` / `src/std/thread.c` 差异很大：

- `hl_thread_info` 新增 `break_rip`、`break_regs[HL_BREAK_REGS]`、`gc_ctx_seq`、`gc_ctx_pc/sp`、`gc_ctx_caller_pc/sp` 等字段
- 新增 GC slice、GC var page、stop-the-world/safepoint、remap、live object 遍历和 stack find API
- GC 标记/上下文保存路径与 1.14 不同；`hl_gc_set_remap_hook`、`hl_gc_safepoint`、`hl_gc_world`、`hl_gc_stacks_find`、`hl_gc_get_live_objects` 等在 1.14 游戏运行时中不存在
- `hl_flush_executable_memory` 等新 API 出现

影响：GC 行为和线程/栈根扫描语义不同；如果旧游戏 HLC 或 DCCM 只把部分调用重定向到最新 libhl，会出现两套 GC 状态/线程信息混用，产生对象存活/回收不一致。

### 5. Hashlink 模块、代码读取、JIT、重载

`src/module.c`（959 行 diff）、`src/code.c`（715 行）、`src/jit*.c`（新增 IR AArch64/x86 JIT 实现）、`src/reload.c`（新增约 3552 行）、`src/opcodes.h`、`src/main.c` 等变化：

- 2.0 引入新的 IR JIT 层和 AArch64 JIT 后端
- 模块初始化、类型/全局/常量初始化、函数表解析和符号解析路径变化
- 新增热重载、代码 remap、调试/profiling 接口
- 这些变化会改变 `hl_module_alloc/init`、`hl_code_read`、`hl_functions_ptrs` / 原型/flush 相关行为

对 Android 游戏 HLC 来说，游戏函数本身不经过 JIT，但 DCCM 的 metadata module 和类型/函数表由最新 libhl 初始化，因此仍受 module/code/type 协议差异影响。

### 6. 标准库行为差异

`git diff 1.14..HEAD -- src/std/` 中可见的主要变化：

- **regexp.c**: 从 8-bit PCRE2 改为 16-bit PCRE2（`pcre2_code_16`, `pcre2_compile_16` 等）
- **array.c**: 新增 `hl_array_bytes`、`hl_carray_blit`；`hl_alloc_carray` 直接使用 `rt->size`，不再额外按 `HL_WSIZE` 对齐
- **bytes.c**: 新增 `hl_bsort_i64`、`hl_bytes_get_memsize`；排序函数标记 `HL_CALLB`
- **maps.c**: HENUM 键过滤变化；增加 ObjectMap GC remap/rehash 支持
- **error.c**: 异常/未捕获异常打印与栈处理改动，新增 `hl_print_uncaught_exception`
- **sys.c**: 增加 timestamp、stat2、plugin、resolve type 等系统/插件 API
- **obj.c / types.c / fun.c / date.c / file.c / debug.c / process.c / socket.c / thread.c / ucs2.c** 均有实现变化
- **string.c** 只有 ASAN/导出约定改动，String 格式本身没有结构变化

## 源码文件级 diff 表

下表为 `git diff --numstat 1.14..HEAD -- src` 的完整文件集合，未过滤任何源码文件。每行的行为影响按文件归类。

| 文件 | 新增 | 删除 | 行为影响 |
| `src/allocator.c` | 97 | 36 | 运行时实现变化 |
| `src/allocator.h` | 1 | 1 | 运行时实现变化 |
| `src/code.c` | 123 | 592 | code_read/常量/类型初始化变化 |
| `src/data_struct.c` | 311 | 0 | 运行时实现变化 |
| `src/data_struct.h` | 82 | 0 | 运行时实现变化 |
| `src/debugger.c` | 290 | 40 | 运行时实现变化 |
| `src/gc.c` | 705 | 62 | GC/标记/线程上下文/remap/新 GC API |
| `src/hl.h` | 215 | 103 | 结构布局/版本/异常/FFI/新 API |
| `src/hl_ffi.h` | 66 | 0 | 运行时实现变化 |
| `src/hlc.h` | 34 | 15 | 运行时实现变化 |
| `src/hlc_main.c` | 64 | 51 | 运行时实现变化 |
| `src/hlmodule.h` | 75 | 15 | 运行时实现变化 |
| `src/hlsystem.h` | 21 | 0 | 运行时实现变化 |
| `src/jit.c` | 295 | 4439 | JIT/IR/后端变化 |
| `src/jit.h` | 322 | 0 | JIT/IR/后端变化 |
| `src/jit_aarch64.c` | 1883 | 0 | JIT/IR/后端变化 |
| `src/jit_aarch64_emit.c` | 426 | 0 | JIT/IR/后端变化 |
| `src/jit_aarch64_emit.h` | 192 | 0 | JIT/IR/后端变化 |
| `src/jit_dump.c` | 591 | 0 | JIT/IR/后端变化 |
| `src/jit_emit.c` | 2451 | 0 | JIT/IR/后端变化 |
| `src/jit_regs.c` | 1079 | 0 | JIT/IR/后端变化 |
| `src/jit_x86_64.c` | 2102 | 0 | JIT/IR/后端变化 |
| `src/main.c` | 129 | 37 | 运行时实现变化 |
| `src/module.c` | 627 | 332 | 模块/类型/函数表初始化变化 |
| `src/opcodes.h` | 136 | 116 | 运行时实现变化 |
| `src/profile.c` | 214 | 63 | 运行时实现变化 |
| `src/reload.c` | 3552 | 0 | 热重载/代码 remap |
| `src/std/array.c` | 21 | 6 | 标准库行为/API 变化 |
| `src/std/buffer.c` | 20 | 4 | String buffer/toString 兼容，已由 managed hook 适配 标准库行为/API 变化 |
| `src/std/bytes.c` | 18 | 2 | 标准库行为/API 变化 |
| `src/std/cast.c` | 47 | 16 | 动态装箱/cast/比较/溢出处理 标准库行为/API 变化 |
| `src/std/date.c` | 108 | 32 | 标准库行为/API 变化 |
| `src/std/debug.c` | 102 | 82 | 标准库行为/API 变化 |
| `src/std/error.c` | 125 | 46 | 标准库行为/API 变化 |
| `src/std/file.c` | 23 | 28 | 标准库行为/API 变化 |
| `src/std/fun.c` | 23 | 35 | 标准库行为/API 变化 |
| `src/std/maps.c` | 28 | 1 | 标准库行为/API 变化 |
| `src/std/maps.h` | 47 | 20 | 标准库行为/API 变化 |
| `src/std/obj.c` | 50 | 28 | 对象字段 offset/size/pad/largest_field/proto 重大变化 标准库行为/API 变化 |
| `src/std/process.c` | 50 | 12 | 标准库行为/API 变化 |
| `src/std/random.c` | 1 | 0 | 标准库行为/API 变化 |
| `src/std/regexp.c` | 12 | 13 | PCRE2 8-bit -> 16-bit 标准库行为/API 变化 |
| `src/std/socket.c` | 10 | 7 | 标准库行为/API 变化 |
| `src/std/string.c` | 3 | 1 | 标准库行为/API 变化 |
| `src/std/sys.c` | 146 | 74 | 标准库行为/API 变化 |
| `src/std/sys_android.c` | 2 | 2 | 标准库行为/API 变化 |
| `src/std/sys_ios.m` | 1 | 1 | 标准库行为/API 变化 |
| `src/std/thread.c` | 130 | 78 | 标准库行为/API 变化 |
| `src/std/track.c` | 6 | 8 | 标准库行为/API 变化 |
| `src/std/types.c` | 142 | 10 | 标准库行为/API 变化 |
| `src/std/ucs2.c` | 14 | 7 | 标准库行为/API 变化 |

## 符号级完整覆盖

- `docs/mobile-abi-diff.csv`：741 个 `hl_*` 符号全部列出，包含旧游戏/3.5.17/最新 libhl 的 size 与比较状态
- `docs/mobile-hashlink-behavior-diff.csv`：411 个共有符号全部列出，字段包括：
  - 旧/新 instruction 数
  - 旧/新 callee 集合
  - 两边独有的 callee
  - callee 集合是否变化
  - 指令 mnemonic 序列的 hash 及是否相等
- 完整源码行级 diff：`docs/hashlink-1.14-to-latest-source.diff`

因此没有遗漏符号：每个旧游戏导出、每个 libhl 导出、每个共有符号都在 CSV 中；源码层面所有 51 个变更文件都在上方文件表和完整 diff 中。需要注意：ELF symbol size 和 callee 集合是静态证据，旧游戏的部分符号是 thunk/被编译器拆分的函数，因此不能仅凭 size 相同证明行为等价；真正的语义差异应结合源码 diff 和运行验证判断。

## 对当前移动端启动的结论

1. GL context / shader 编译已通过；`870 shaders loaded in ~1.5s`
2. 之后出现 SIGABRT；在关闭全部 normal 模块时，可进入更多游戏代码但出现大量 `Shader missing from cache: shaderLinker_... - shader.Base2d(...)`
3. 最新 libhl 与游戏内嵌 1.14 运行时的最大结构差异是对象布局和 type proto/toStringFun 协议，不是 SDL/GL
4. 继续只打 `buffer`/`toString` 的局部 hook 能解除 shader 编译错误，但无法解决对象字段布局/proto 差异；需要保持最新 libhl 的同时实现对象布局/类型协议兼容，或让 DCCM 的 metadata htypes 按旧游戏字段布局重建（不能直接使用 2.0 的默认 `hl_get_obj_rt` 结果）
