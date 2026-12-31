# Hashlink 1.14 -> 2.0 Source and Behavior Diff

## Version determination

The `libnative-lib.so` shipped with mobile game 3.5.14 / 3.5.17 embeds a **Hashlink 1.14-era** runtime, not the current repository's 2.0:

- The old game does not export `hl_array_bytes` (introduced in 1.15, 2024-08-02)
- The old game does not export `hl_sys_timestamp_ms` / `hl_print_uncaught_exception` / `hl_sys_resolve_type` (introduced in 1.16)
- The old game does not export 1.16/2.0 APIs such as `hl_bsort_i64`, `hl_gc_safepoint`, `hl_gc_world`, `hl_gc_stacks_find`, `hl_type_data_size`, and `hl_value_address`
- Of the 700 shared `hl_*` symbols in embedded runtimes of game 3.5.14 and 3.5.17, all are identical except the generated tables `hl_init_hashes/roots/types`, which differ in size

Comparison baseline:

- Old: `sources/native/3rd/hashlink` tag `1.14` = `03110f7e11fb76acf13312864b1d0bb700a6eda4` (2024-01-01), `HL_VERSION 0x010E00`
- Latest: current submodule HEAD `2c65b3183e0acb1532f59d7b2d93052397dad857` (`1.16-261-g2c65b318`, 2026-12-05), `HL_VERSION 0x020000`
- Complete raw diff: `docs/hashlink-1.14-to-latest-source.diff` (51 files, 17,212 insertions, 6,415 deletions)
- All 741 symbol entries: `docs/mobile-abi-diff.csv`
- All 411 common functions with instruction/callee-set diff: `docs/mobile-hashlink-behavior-diff.csv`

## Key behavior differences

### 1. Object layout and type/proto protocol (highest impact)

The object model in `src/std/obj.c` and `src/hl.h` has changed:

- `hl_get_obj_rt` now computes `pad_size` and `largest_field` for the object size, and aligns the object size to the largest field
- HPACKED field alignment changed: the old runtime aligned to the first field inside the packed block, while the new runtime aligns to the largest field in the packed block
- Object instance size changed from old per-field-order calculation to aligning to the maximum field and clamping
- The `hl_type` object/proto field changed from `vobj_proto` to `vobj_table`, with `mark_bits` / global mark-bit support added
- `hl_get_obj_proto` and `hl_flush_proto` follow these changes; `toStringFun` still ultimately comes from the `__string` method, but method tables/bindings use the new runtime object structure in 2.0

Impact: the game HLC code was compiled by the 1.14 Haxe compiler using old field offsets and old object sizes. The 2.0 runtime calculates `hl_get_obj_rt` field offsets, object size, and GC mark information with the new algorithm. When both are used together, field offsets and object sizes can disagree, especially for objects with packed fields, mixed-size fields, or runtime dynamic field access. This can corrupt object contents, the shader linker cache, and subsequent initialization. This is the main suspect for the current `SIGABRT` after `870 shaders loaded` and `Shader missing from cache`.

### 2. Haxe String / buffer / toString ABI

The substantive changes in `src/std/buffer.c` from 1.14 to 2.0 are:

- The NULL text of `hl_buffer_str` / `hl_buffer_cstr` changed from `"NULL"` to `"null"`
- Float formatting changed from `%.9f` to `%.9g`
- `HGUID` handling was added
- An `HSTRUCT` branch was added: it calls `toStringFun`, and outputs `@<type>` when the result is empty

The `vstring` layout `{ hl_type *t; uchar *bytes; int length; }` itself is unchanged.

The key compatibility issue is not the buffer's source text but that **toStringFun/type proto conventions differ between the game's old compiler and the latest libhl**: the game's `toString` method returns a Haxe String object, while the 2.0 buffer helper treats the result as raw UTF-16 bytes. Observed behavior:

- Calling 2.0 `hl_buffer_val` directly turns `#version 100` into object-header data
- Unwrapping the `toStringFun` result for HOBJ/HSTRUCT as a Haxe String before appending to the buffer restores shader source, and startup advances from the GL context failure to `870 shaders loaded`

`ModCore.Mobile` adapts this through managed compatibility hooks without modifying libhl source.

### 3. Dynamic type and cast behavior

Visible behavior differences in `src/std/cast.c`:

- `hl_make_dyn` returns NULL directly for HVOID
- HI32 uses a 256-entry static integer cache (`hl_dyni32`) instead of allocating each time
- HI64 / HGUID branches were extended
- `hl_dyn_castp` object-type compatibility expanded from comparing only `hl_type*` to `t1 == t2 || t1->name == t2->name`
- `hl_dyn_compare` fixes integer subtraction overflow by using explicit magnitude comparison
- `hl_value_address` was added

Impact: dynamic-value identity, integer boxing, type casts, and comparison behavior are no longer fully equivalent to 1.14; game code or managers that depend on pointer identity or old comparison results may change paths.

### 4. GC, threads, and stack scanning

`src/hl.h` / `src/gc.c` / `src/std/thread.c` differ substantially:

- `hl_thread_info` gained fields such as `break_rip`, `break_regs[HL_BREAK_REGS]`, `gc_ctx_seq`, `gc_ctx_pc/sp`, and `gc_ctx_caller_pc/sp`
- New APIs include GC slices, GC var pages, stop-the-world/safepoints, remap, live-object traversal, and stack-find APIs
- GC marking/context-save paths differ from 1.14; `hl_gc_set_remap_hook`, `hl_gc_safepoint`, `hl_gc_world`, `hl_gc_stacks_find`, and `hl_gc_get_live_objects` do not exist in the 1.14 game runtime
- New APIs such as `hl_flush_executable_memory` appeared

Impact: GC behavior and thread/stack-root scanning semantics differ. If old game HLC code or DCCM redirects only some calls to the latest libhl, two sets of GC state/thread information are mixed, causing inconsistent object liveness/reclamation.

### 5. Hashlink module, code reading, JIT, and reload

Changes in `src/module.c` (959-line diff), `src/code.c` (715 lines), `src/jit*.c` (new IR JIT implementation for AArch64/x86), `src/reload.c` (about 3552 new lines), `src/opcodes.h`, `src/main.c`, and others:

- 2.0 introduces a new IR JIT layer and an AArch64 JIT backend
- Module initialization, type/global/constant initialization, function-table parsing, and symbol-resolution paths changed
- Hot reload, code remap, and debugging/profiling interfaces were added
- These changes alter `hl_module_alloc/init`, `hl_code_read`, `hl_functions_ptrs`, and proto/flush behavior

For Android HLC game code, game functions themselves do not go through JIT, but DCCM's metadata module, types, and function table are initialized by the latest libhl, so they are still affected by module/code/type protocol differences.

### 6. Standard library behavior

Major changes visible in `git diff 1.14..HEAD -- src/std/`:

- **regexp.c**: switched from 8-bit PCRE2 to 16-bit PCRE2 (`pcre2_code_16`, `pcre2_compile_16`, etc.)
- **array.c**: added `hl_array_bytes` and `hl_carray_blit`; `hl_alloc_carray` uses `rt->size` directly and no longer adds extra `HL_WSIZE` alignment
- **bytes.c**: added `hl_bsort_i64` and `hl_bytes_get_memsize`; sorting functions marked `HL_CALLB`
- **maps.c**: HENUM key filtering changed; ObjectMap GC remap/rehash support added
- **error.c**: exception/uncaught-exception printing and stack handling changed; `hl_print_uncaught_exception` added
- **sys.c**: timestamp, stat2, plugin, resolve type, and other system/plugin APIs added
- **obj.c / types.c / fun.c / date.c / file.c / debug.c / process.c / socket.c / thread.c / ucs2.c** all have implementation changes
- **string.c** only has ASAN/export-convention changes; the String format itself has no structural change

## Source file-level diff table

The table below is the complete file set from `git diff --numstat 1.14..HEAD -- src`, with no source files filtered out. Behavior impact is grouped by file.

| File | Added | Deleted | Behavior impact |
| `src/allocator.c` | 97 | 36 | Runtime implementation changes |
| `src/allocator.h` | 1 | 1 | Runtime implementation changes |
| `src/code.c` | 123 | 592 | code_read/constant/type initialization changes |
| `src/data_struct.c` | 311 | 0 | Runtime implementation changes |
| `src/data_struct.h` | 82 | 0 | Runtime implementation changes |
| `src/debugger.c` | 290 | 40 | Runtime implementation changes |
| `src/gc.c` | 705 | 62 | GC/marking/thread context/remap/new GC APIs |
| `src/hl.h` | 215 | 103 | struct layout/version/exceptions/FFI/new APIs |
| `src/hl_ffi.h` | 66 | 0 | Runtime implementation changes |
| `src/hlc.h` | 34 | 15 | Runtime implementation changes |
| `src/hlc_main.c` | 64 | 51 | Runtime implementation changes |
| `src/hlmodule.h` | 75 | 15 | Runtime implementation changes |
| `src/hlsystem.h` | 21 | 0 | Runtime implementation changes |
| `src/jit.c` | 295 | 4439 | JIT/IR/backend changes |
| `src/jit.h` | 322 | 0 | JIT/IR/backend changes |
| `src/jit_aarch64.c` | 1883 | 0 | JIT/IR/backend changes |
| `src/jit_aarch64_emit.c` | 426 | 0 | JIT/IR/backend changes |
| `src/jit_aarch64_emit.h` | 192 | 0 | JIT/IR/backend changes |
| `src/jit_dump.c` | 591 | 0 | JIT/IR/backend changes |
| `src/jit_emit.c` | 2451 | 0 | JIT/IR/backend changes |
| `src/jit_regs.c` | 1079 | 0 | JIT/IR/backend changes |
| `src/jit_x86_64.c` | 2102 | 0 | JIT/IR/backend changes |
| `src/main.c` | 129 | 37 | Runtime implementation changes |
| `src/module.c` | 627 | 332 | Module/type/function-table initialization changes |
| `src/opcodes.h` | 136 | 116 | Runtime implementation changes |
| `src/profile.c` | 214 | 63 | Runtime implementation changes |
| `src/reload.c` | 3552 | 0 | Hot reload/code remap |
| `src/std/array.c` | 21 | 6 | Standard library behavior/API changes |
| `src/std/buffer.c` | 20 | 4 | String buffer/toString compatibility, already adapted by managed hooks; standard library behavior/API changes |
| `src/std/bytes.c` | 18 | 2 | Standard library behavior/API changes |
| `src/std/cast.c` | 47 | 16 | Dynamic boxing/cast/comparison/overflow handling and standard library behavior/API changes |
| `src/std/date.c` | 108 | 32 | Standard library behavior/API changes |
| `src/std/debug.c` | 102 | 82 | Standard library behavior/API changes |
| `src/std/error.c` | 125 | 46 | Standard library behavior/API changes |
| `src/std/file.c` | 23 | 28 | Standard library behavior/API changes |
| `src/std/fun.c` | 23 | 35 | Standard library behavior/API changes |
| `src/std/maps.c` | 28 | 1 | Standard library behavior/API changes |
| `src/std/maps.h` | 47 | 20 | Standard library behavior/API changes |
| `src/std/obj.c` | 50 | 28 | Major object field offset/size/pad/largest_field/proto changes; standard library behavior/API changes |
| `src/std/process.c` | 50 | 12 | Standard library behavior/API changes |
| `src/std/random.c` | 1 | 0 | Standard library behavior/API changes |
| `src/std/regexp.c` | 12 | 13 | PCRE2 8-bit -> 16-bit; standard library behavior/API changes |
| `src/std/socket.c` | 10 | 7 | Standard library behavior/API changes |
| `src/std/string.c` | 3 | 1 | Standard library behavior/API changes |
| `src/std/sys.c` | 146 | 74 | Standard library behavior/API changes |
| `src/std/sys_android.c` | 2 | 2 | Standard library behavior/API changes |
| `src/std/sys_ios.m` | 1 | 1 | Standard library behavior/API changes |
| `src/std/thread.c` | 130 | 78 | Standard library behavior/API changes |
| `src/std/track.c` | 6 | 8 | Standard library behavior/API changes |
| `src/std/types.c` | 142 | 10 | Standard library behavior/API changes |
| `src/std/ucs2.c` | 14 | 7 | Standard library behavior/API changes |

## Complete symbol-level coverage

- `docs/mobile-abi-diff.csv`: all 741 `hl_*` symbols listed, with sizes and comparison status for the old game/3.5.17/latest libhl
- `docs/mobile-hashlink-behavior-diff.csv`: all 411 common symbols listed, with fields including:
  - old/new instruction counts
  - old/new callee sets
  - callees unique to either side
  - whether callee sets changed
  - hashes of instruction mnemonic sequences and whether they match
- Complete source line-level diff: `docs/hashlink-1.14-to-latest-source.diff`

Therefore no symbols are omitted: every old game export, every libhl export, and every common symbol is in the CSV; all 51 changed source files are in the table above and in the complete diff. Note that ELF symbol size and callee sets are static evidence; some symbols in the old game are thunks/functions split by the compiler, so equal size alone does not prove behavioral equivalence. Semantic differences should be judged using the source diff and runtime verification together.

## Conclusions for current mobile startup

1. GL context / shader compilation now passes; `870 shaders loaded in ~1.5s`
2. After that, SIGABRT occurs; with all normal modules disabled, more game code runs but many `Shader missing from cache: shaderLinker_... - shader.Base2d(...)` messages appear
3. The biggest structural difference between the latest libhl and the game's embedded 1.14 runtime is object layout and the type proto/toStringFun protocol, not SDL/GL
4. Narrowly hooking `buffer`/`toString` fixes shader compilation errors but does not fix object field layout/proto differences; keeping the latest libhl requires either object-layout/type-protocol compatibility or rebuilding DCCM's metadata htypes according to the old game's field layout (do not directly use 2.0's default `hl_get_obj_rt` results)
