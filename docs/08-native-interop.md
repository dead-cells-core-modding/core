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
    throw new PlatformNotSupportedException(...);
}
```

Platform backends (`Platforms/Windows/WindowsX64Native.cs`,
`Platforms/Linux/LinuxX64Native.cs`) implement the architecture-specific pieces:
TLS allocation/get/set, stack-base lookup, `EmitHlToCsCallbackStub`, `EmitCsToHlCallStub`, and
the `Generate_asm_*` assembly generators.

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

### 2.3 The trampoline stack (`AsmAssembler` + TinyCC)

`Native.InitializeAsm()` compiles a set of assembly snippets at startup:

```csharp
protected virtual void InitializeAsm()
{
    LoadLibrary(FolderInfo.CurrentNativeRoot.GetFilePath("libtcc"));
    assembler = new();
    *Data = new() { tls_slot_index = AllocTls() };

    // For every field named "asm_*" with a matching Generate_<name> method,
    // emit asm into the assembler and bind the resulting symbol.
    ...
    assembler.DefineGlobalSymbol("ASM_SYM_Begin");
    ... generate each asm_* ...
    assembler.DefineGlobalSymbol("ASM_SYM_End");
    assembler.Compile();
    ASM_low  = assembler.GetSymbol("ASM_SYM_Begin");
    ASM_high = assembler.GetSymbol("ASM_SYM_End");
    ...
}
```

- `AsmAssembler` is an **AT&T-syntax x86-64** builder that accumulates lines and compiles them
  through `TCCCompiler` (TinyCC) into executable memory.
- The generated symbols include `asm_empty_method`, `asm_cs_hl_store_context`,
  `asm_hl2cs_store_return_ptr`, `asm_hl2cs_throw_exception`,
  `asm_hook_break_on_trap_Entry`, and `asm_custom_longjmp`.
- `ASM_low` / `ASM_high` bound the generated code region, useful for backtrace/debug.

`TCCCompiler` is a thin `LibraryImport` wrapper around `libtcc` (`tcc_new`, `tcc_compile_string`,
`tcc_relocate`, `tcc_get_symbol`, `tcc_add_symbol`, …), output type `MEMORY`.

> Reminder: TinyCC is **only** used to build native trampolines. It does not execute game
> bytecode. This is the "single JIT execution path" rule from `AGENTS.md`.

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
- Managed exceptions are wrapped as `HashlinkNETExceptionObj` on the HL side and restored via
  `ExceptionDispatchInfo` on the C# side (see `WrapperHelper.exception.cs`).

## 4. Native Events (`IOnNativeEvent`)

The native layer emits events into managed code, declared in `ModCore.Common`:

```csharp
[Event]
public unsafe interface IOnNativeEvent
{
    public enum EventId
    {
        HL_EV_BEGORE_GC = 1, HL_EV_AFTER_GC = 2, HL_EV_VM_READY = 3,
        HL_EV_GC_CALL_FINALIZER = 4, HL_EV_GC_FREE_PAGE = 5,
        HL_EV_GC_BEFORE_MARK = 6, HL_EV_GC_AFTER_MARK = 7,
        HL_EV_ERR_NET_CAUGHT = 9, HL_EV_START_GAME = 10,
        HL_EV_RESOLVE_NATIVE = 11, HL_EV_GC_SEARCH_ROOT = 12
    }
    public record class Event(EventId EventId, nint Data);
    public void OnNativeEvent(Event ev);
}
```

Consumers:

- `HashlinkVM`: `HL_EV_VM_READY` → broadcast `IOnHashlinkVMReady`;
  `HL_EV_RESOLVE_NATIVE` → route to `IOnResolveNativeLib` / `IOnResolveNativeFunction`.
- `HashlinkThread`: `HL_EV_GC_BEFORE_MARK` → fix stack top; dead-thread cleanup.
- `Startup` / `GameStartup`: `HL_EV_START_GAME` → invoke the Haxe entry closure.

Events 11 (`RESOLVE_NATIVE`) carry `HLEV_native_resolve_event*`; 3 (`VM_READY`) carries the
`VMContext*`.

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
- GC phase events (`BEGORE_GC`, `BEFORE_MARK`, `AFTER_MARK`, `SEARCH_ROOT`, `FREE_PAGE`, …)
  let the framework observe/assist collection.
- Dead threads are removed with `modcorenative_unregister_hl_thread`.

## 7. Build Notes

- Native code is built with CMake + Ninja; presets `win-x64-{debug,release}` /
  `linux-x64-{debug,release}`; output under `bin/core/native/<platform>-<arch>/`.
- `modcorenative` links against Hashlink (`libhl`) and hosts the bridge; `libtcc` is loaded at
  runtime by `Native.InitializeAsm`.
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
