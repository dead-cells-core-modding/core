# 08 · Native Interop

Below `HashlinkSharp` sits a thin C/C++ bridge (`modcorenative`) plus a managed native layer
(`ModCore.Native`). They make it possible to host libhl, install detours, propagate exceptions
across the managed/native boundary, and generate small machine-code trampolines at runtime.

Source: `sources/ModCore.Native/`, `sources/native/modcorenative/`.

---

## 1. Why a Native Bridge Is Needed

The managed runtime can P/Invoke libhl directly for simple calls, but several operations need
C-level cooperation that a pure `DllImport` cannot provide:

- Installing a **custom `longjmp`** so HL exceptions and managed exceptions can unwind across
  the boundary.
- Removing HL threads from the GC's thread list on managed-thread death.
- Accessing internal `hl_setup`, GC page tables, mark stacks, and TLS slots.
- Hooking internal `break_on_trap` behavior.

These live in `sources/native/modcorenative/modcorenative.c`:

```c
EXPORT void hl_set_custom_longjmp(void* throw_jump) {
    hl_setup.throw_jump = throw_jump;
}

EXPORT void modcorenative_unregister_hl_thread(hl_thread_info* t) {
    hl_remove_root(&t->exc_value);
    hl_remove_root(&t->exc_handler);
    // remove t from gc_threads->threads, then free(t)
}
```

On Windows it also registers a vectored exception handler (`init_veh`) that writes a minidump
on access violations / illegal instructions for diagnostics.

## 2. Managed Native Layer (`ModCore.Native`)

### 2.1 `Native` abstract base + platform backends

`Native` (partial, `Native.cs`) is an **abstract singleton** created per platform:

```csharp
public static Native Current { get; private set; } = CreateNative();

private static Native CreateNative()
{
    if (OperatingSystem.IsWindows() && x64) return new WindowsX64Native();
    if (OperatingSystem.IsLinux()   && x64) return new LinuxX64Native();
    if (OperatingSystem.IsAndroid() && arm64) return new AndroidArm64Native();
    throw new PlatformNotSupportedException(...);
}
```

Platform backends (`Platforms/Windows/WindowsX64Native.cs`,
`Platforms/Linux/LinuxX64Native.cs`, `Platforms/Android/AndroidArm64Native.cs`) implement the architecture-specific pieces:
TLS allocation/get/set, stack-base lookup, `EmitHlToCsCallbackStub`, `EmitCsToHlCallStub`, and
`InitializeAsm`, which binds the static bridge stubs and configures them.

Bridge stubs are no longer generated at runtime; they are static assembly in
`sources/native/modcorenative/`:

| Target | Source | Assembler |
|---|---|---|
| Linux x64 | `x64/stubs.asm` (`-f elf64`) | NASM |
| Windows x64 | `x64/stubs.asm` (`-f win64`) | NASM |
| Android arm64 | `arm64/stubs.S` | clang integrated assembler (NDK) |

The x64 source is shared by both platforms: NASM's `%ifidn __OUTPUT_FORMAT__, win64`
selects the MS x64 ABI paths. NASM has no AArch64 backend, so arm64 stays on GNU syntax.
`x64/config.c` and `arm64/stubs.c` define the small config structs that
`dccm_x64_configure` / `dccm_arm64_configure` fill from managed code (pthread key or
TEB TLS slot index, and the `NativeAsmData` field slots). The old runtime
`AsmAssembler` / `TCCCompiler` and its `libtcc` dependency have been removed. The
x64-only JIT hooks (`align_function`, `emit_jump_dyn`, `hl_jit_code`) and the x64
frame-layout stack walk are skipped on other backends (`InitializeJitHooks` is empty,
`SupportsX64JitFrameLayout` is false).

On Android, bionic `dlopen` returns an opaque handle, so `GetModuleBaseAddress`
ignores the handle and resolves the module base from `Process.Modules` by module
name. Android also packages the Hashlink JIT and modcorenative as
`libhljit.so` / `libmodcorenative.so` (matching the `lib*.so` names the package
manager extracts from the APK); `ContextConfig.Default.hashlinkLibraries` uses
those names there.

`Native` also exposes:

- `LoadLibrary` / `TryLoadLibrary` — load libhl, hdlls, SDL, Mesa, etc.
- `GetHlbootDataFromExe(path)` — extract embedded `hlboot.dat` from `deadcells_gl.exe`.
- `MakePageWritable` / `RestorePageProtect` — patch code pages.
- `IsBadPtr` / `IsBadReadPtr`.
- `VMContext` struct (`HL_code* code; HL_module* m; HL_vdynamic* ret; HL_vclosure c;`).

### 2.2 Native state (`Native.asm.cs`)

```csharp
public struct NativeAsmData {
    public int tls_slot_index;
    public nint phLibhl;                 // GetProcAddress hook
    public nint trap_magic_number;       // "NETE"
    public nint orig_break_on_trap;
    public nint trap_filter;
    public nint return_from_managed;
    public nint hl_throw;
    public nint capture_current_frame;
    public nint longjmp;
    public nint setjmp;
}

public struct NativeThreadLocal {
    public nint hl2cs_return_pointers;
    public nint prev_hl_error_ptr;
    public nint hl_throw_ptr;
    public HL_thread_info.EXC_STACK_ARRAY exc_stack_ptrs;
}
```

Per-thread state stored in a TLS slot is what makes re-entrant HL↔C# calls and exception
unwinding possible.

### 2.3 Bridge stubs (`InitializeAsm`)

`Native.InitializeAsm()` binds a fixed set of stubs exported by `modcorenative`:

```csharp
protected override void InitializeAsm()
{
    var lib = LoadLibrary("modcorenative");
    LoadStubSymbols(lib, "dccm_x64_");          // or "dccm_arm64_"
    *Data = new() { tls_slot_index = AllocTls() };
    configure(
        (nint)Data,
        (nint)(&Data->orig_break_on_trap),
        (nint)(&Data->trap_filter),
        (nint)(&Data->return_from_managed),
        /* pthread_getspecific / TLS key (Unix) */);
}
```

The bound fields are `asm_empty_method`, `asm_cs_hl_store_context`,
`asm_hl2cs_store_return_ptr`, `asm_hl2cs_throw_exception`,
`asm_hook_break_on_trap_Entry` and `asm_custom_longjump`. `LoadStubSymbols` sets
`ASM_low` / `ASM_high` to the stub range. `InitializeJitHooks` and
`SupportsX64JitFrameLayout` let a backend opt out of the x64-only JIT hooks and the
x64 frame-layout stack walk.

`HlToCsCallbackStubSize` and `CsToHlCallStubSize` are architecture-specific constants:
the hl2cs stub is emitted per callback, while the cs2hl stub is emitted once per thread
and reads the current call's context pointer from the thread's `AsmHelperData` slot.
Their sizes are 12 and 24 bytes on x64, and 40 and 40 bytes on arm64.

The register-store area used by the context trampolines lives in a dedicated per-call
`AsmHelperContext.context[256]` buffer, not inside `HL_trap_ctx.buf`: the full bionic
aarch64 `jmp_buf` is used by `setjmp`/`longjmp`.

On arm64 the hl2cs callback stub saves the Hashlink `x30` in a stack slot before calling the
managed target. The return-pointer buffer records the address of that slot. After the
managed callback returns, the stub reloads `x30` from the slot and executes `ret`, so
`ThrowNetException` can replace the saved value with `asm_hl2cs_throw_exception` without
touching the callback's live `x30` register.

### 2.4 Executable memory (`ExecutableMemoryManager<T>`)

For per-instance native stubs (e.g. callback trampolines), `ExecutableMemoryManager<T>` hands
out cells from executable pages allocated via `hl_alloc_executable_memory`:

- Pages are page-sized blocks split into 32-cell groups with a usage bitmap.
- `AllocCell` / `FreeCell` are lock-light (per-page lock + interlocked bits).
- Used for callback stubs where each instance needs its own small code sequence.

## 3. Exception Propagation Across Boundaries

This is the hardest part of the native layer.

```
   HL code                native trampoline            managed code
   ───────                ─────────────────            ────────────
   call ──►  [ hl2cs stub ] ──►  P/Invoke delegate  ──►  C# callback
                                                          │ throw
   HL exception ◄── [ trap magic / longjmp ] ◄─────────────┘
```

Mechanisms:

- **`hl_set_custom_longjmp`** replaces HL's throw jump so it can be driven from managed code.
- **Trap magic number** (`0x4e455445` = `"NETE"`) written into a known location; the
  `break_on_trap` hook recognizes it to distinguish a managed exception from a real HL trap.
- **`hl2cs_return_pointers`** buffer (per thread) records where to return into HL after a
  managed call throws, so the unwinder can restore the correct frame.
- Each C#→HL call keeps its own `AsmHelperContext` on the managed stack. The generated call
  stub loads the current context pointer from the per-thread `AsmHelperData.current` slot,
  so nested calls never overwrite an outer call's registers or saved stack pointer.
- Managed exceptions are wrapped as `HashlinkNETExceptionObj` on the HL side and restored via
  `ExceptionDispatchInfo` on the C# side (see `WrapperHelper.exception.cs`).

## 4. Native Events

The native layer emits dedicated event interfaces into managed code instead of a single
enum-tagged event. The interfaces are declared in `ModCore.Common` under
`Events/Interfaces/VM/`:

| Event | Trigger | Signature |
|---|---|---|
| `IOnBeforeGC` | before `hl_gc_major` | `void OnBeforeGC()` |
| `IOnAfterGC` | after `hl_gc_major` | `void OnAfterGC()` |
| `IOnBeforeGCMark` | before `gc_mark` | `void OnBeforeGCMark()` |
| `IOnAfterGCMark` | after `gc_mark` | `void OnAfterGCMark()` |
| `IOnGCSearchRoot` | during managed root scanning | `void OnGCSearchRoot(ref GCRoots roots)` |
| `IOnNativeVMReady` | after `hl_module_init` | `void OnNativeVMReady(nint context)` |
| `IOnStartGame` | after VM initialization | `void OnStartGame(nint context)` |
| `IOnResolveNativeLib` | resolving a library | `EventResult<nint> OnResolveNativeLib(string name)` |
| `IOnResolveNativeFunction` | resolving a function | `EventResult<nint> OnResolveNativeFunction(NativeFunctionInfo info)` |

`IOnNativeVMReady` and `IOnStartGame` are one-shot events; `context` is a `VMContext*`.
`IOnGCSearchRoot` exposes the `GCRoots` buffer (`roots` pointer and `nroots` count) by
reference so receivers can fill managed roots.

Consumers:

- `HashlinkVM`: `IOnNativeVMReady` → capture the VM context and broadcast
  `IOnHashlinkVMReady`; `IOnResolveNativeFunction` → handle `std.sys_print` / `std.sys_exit`.
- `HashlinkThread`: `IOnBeforeGCMark` → fix stack top; dead-thread cleanup.
- `HashlinkObjManager`: `IOnBeforeGC` / `IOnAfterGC` → enter and leave the GC lock;
  `IOnGCSearchRoot` → fill managed roots.
- `Startup` / desktop `GameStartup`: `IOnStartGame` → invoke the Haxe entry closure.
- Mobile `GameStartup`: `IOnStartGame` → invoke the HLC `hl_entry_point` after the
  runtime game-code hooks are installed.

## 5. Native Hooks Revisited

Native detours use MonoMod Core (`DetourFactory.Current.CreateNativeDetour`). During native
initialization the framework installs detours on internal libhl functions, including:

- `hl_code_read` — to raise `IOnCodeLoading` and substitute modified bytecode.
- `hl_module_alloc` — to capture the `HL_module*`.
- `hl_gc_alloc_gen` — allocation accounting / tail metadata.
- `hl_dyn_set*` / `hl_obj_set_field` — to raise `IOnHashlinkDynSet` and allow custom field
  assignment.
- `hl_dyn_compare` — enum-aware comparison.
- `hl_fatal_error` — log and `FailFast`.
- `break_on_trap` — managed-exception detection.

These are framework-level hooks; mods should not re-hook them.

## 6. GC Integration

`ModCore.Native/Native.gc.cs` and the event hooks cooperate with HL's GC:

- `HashlinkObj` handles are roots; `MarkStateful()` prevents reclamation.
- `HashlinkThread` keeps per-thread stack/return information so the GC can scan stacks.
- GC phase events (`IOnBeforeGC`, `IOnAfterGC`, `IOnBeforeGCMark`, `IOnAfterGCMark`,
  `IOnGCSearchRoot`) let the framework observe and assist collection.
- Dead threads are removed with `modcorenative_unregister_hl_thread`.

## 7. Build Notes

- Native code is built with CMake + Ninja; presets `win-x64-{debug,release}` /
  `linux-x64-{debug,release}` and `android-arm64-{debug,release}`; output under
  `bin/core/native/<platform>-<arch>/`.
- `modcorenative` links against Hashlink (`libhl`) and hosts the bridge. Its x64 stubs are
  assembled by NASM during the native build; the Android arm64 stubs are assembled by the
  NDK clang. Nothing is assembled at runtime.
- `packages` such as SDL3, Goldberg, Mesa d3d12 are copied next to the native libs.

## 8. Rules and Pitfalls

1. **Prefer managed abstractions.** Use `HashlinkSharp`/`ModCore.Native`; do not add ad-hoc
   `DllImport`s for libhl.
2. **Never bypass the trampolines for cross-boundary calls.** The `hl2cs`/`cs↔hl` stubs handle
   return pointers and exception traps; calling raw function pointers directly will corrupt
   unwinding.
3. **Respect TLS.** Per-thread data (`NativeThreadLocal`) must be set before entering HL from a
   thread.
4. **Executable memory is precious.** Use `ExecutableMemoryManager` for stubs, free cells when
   done.
5. **Platform parity.** Any change to the native backend must be implemented for both
   Windows x64 and Linux x64 (`Native.asm.cs` declares abstract generators; both backends must
   satisfy them).
6. **Do not change `longjmp`/trap semantics casually.** They underpin every managed↔HL call and
   every managed exception thrown from a callback.
