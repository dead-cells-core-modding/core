# 05 · Hashlink Interop

This is the lowest layer of the framework: how managed code represents, creates, invokes, and
reclaims objects, types, and closures from the Hashlink world. Three assemblies are involved:

- `HashlinkSharp` — VM bridge (reflection model, marshaling, proxy objects, closures,
  callbacks, threads)
- `HashlinkNET.Bytecode` — parser/editor model for `hlboot.dat`
- `HaxeProxy` + generated `GameProxy` — strongly typed proxies

---

## 1. Hashlink Data Model Recap

Hashlink is Haxe's bytecode VM. Core concepts:

| HL concept | Description | C# type |
|---|---|---|
| `HL_type` | Runtime type (kind, fields, protos) | `HashlinkType` and subclasses |
| Object | Instance with fields | `HashlinkObject` / generated `dc.*` proxies |
| Dynamic value `dyn` | Boxed runtime value | `HaxeDynObj`, etc. |
| Array | `array` | `HashlinkArray` |
| Closure `fun` | Function value (with bound self) | `HashlinkClosure` |
| String | `string` | `HashlinkString` / `dc.String` |
| Virtual `virtual` | Structural type | `HashlinkVirtual` |

`TypeKind` (from `hl.h`) determines marshaling; `HashlinkMarshal` has the full mapping:

```csharp
HashlinkMarshal.PrimitiveTypes = {
    HI32→int, HI64→long, HUI16→ushort, HUI8→byte,
    HF32→float, HF64→double, HBOOL→bool,
    HBYTES/HREF/HTYPE/HABSTRACT→nint, HVOID→void
}
```

Classification helpers:

- `IsValueType`: value types (i32/f64/bool…)
- `IsRawPointer`: `HBYTES/HSTRUCT/HREF/HABSTRACT/HTYPE`
- `IsManagedPointer`: `HOBJ/HDYN/HDYNOBJ/HARRAY/HENUM/HFUN/HNULL/HVIRTUAL/HMETHOD`
- `IsPointer`: union of the two

## 2. Initialization and Type Resolution

```csharp
// Called from HashlinkVM.OnHashlinkVMReady:
HashlinkMarshal.Initialize(Context->m, HaxeProxyGeneratorModule.Instance.Code);
```

`Initialize` does three things:

1. Builds a `HashlinkModule` (reflection facade) from the native `HL_module*`.
2. Stores the `HlCode` (bytecode model).
3. `CheckPlatform()` verifies the runtime layout (bool=1, i32=4, dyn=nint.Size, and an actual
   `hl_make_dyn` layout probe). Mismatch throws `PlatformNotSupportedException`.

Common entry points (`HashlinkMarshal`):

```csharp
HashlinkFunction FindFunction("type.Name", "funcName");   // find by name
HashlinkType GetHashlinkType(HL_type*);
HashlinkObject? GetGlobal("some.Type");                   // read a global object
```

`HashlinkModule` provides `GetTypeByName`, `GetFunctionByFIndex`, `Globals`, `PreferTypes`,
`KnownTypes`, etc., and is the hub for reflection queries.

## 3. Marshaling

### 3.1 Object → managed and managed → object

```csharp
// HL → C#: wrap the pointer as a HashlinkObj or a strongly typed proxy
object? obj = HashlinkMarshal.ConvertHashlinkObject(HashlinkObjPtr.Get(ptr));
T haxe = someObj.AsHaxe<T>();      // extension: convert to a GameProxy type

// C# → HL: write a managed value into target memory
HashlinkMarshal.WriteData(targetPtr, value, hashlinkType);
HashlinkMarshal.WriteDataDyn(targetPtr, value);   // dyn version
nint dyn = HashlinkMarshal.GetDyn(value);         // returns a dyn pointer

bool ok = HashlinkMarshal.IsAllocatedHashlinkObject(ptr); // hl_is_gc_ptr
```

Core rules:

- **Value types** (i32/f64/bool) are bit-copied; `bool` is an `int` inside HL, so normalize
  with `& 1` before use.
- **Managed pointers** (obj/array/fun…) carry GC pointers; the GC must see the root. Use
  `MarkStateful()` to keep the handle alive across calls.
- **Raw pointers** (bytes/ref/struct) are passed as `nint`.

`IHashlinkMarshaler` decouples conversion logic for `IHashlinkCustomMarshaler<T>`, all going
through `HashlinkMarshal.DefaultMarshaler`.

### 3.2 Object handles and lifetime

`HashlinkObj` (`Proxy/HashlinkObj.cs`) is the managed wrapper base:

- Holds the raw `HashlinkPointer`, `NativeType`, and `Type`;
- Shares managed handles for the same HL address via `HashlinkObjManager`
  (`HashlinkObjHandle`);
- `MarkStateful()` marks the handle as stateful to prevent reclamation/movement;
- `Detach()` unlinks it; `Equals` uses `hl_dyn_compare` for value semantics;
- Every subclass constructor calls `EnsureThreadRegistered()`.

> **Do not cache a raw pointer without keeping a `HashlinkObj` reference**: the GC may move
> or reclaim it. Keep the managed object or call `MarkStateful()` for long-term holds.

## 4. Strongly Typed Proxies (GameProxy + HaxeProxy)

### 4.1 Where GameProxy comes from

`HaxeProxyGeneratorModule.OnCodeLoading`:

1. Computes the SHA384 hash of `hlboot.dat`.
2. Updates `GameProxy.dll` cache metadata (`code`, `version`, `generate_p`).
3. If the cache is invalid: generates the assembly with
   `HashlinkCompiler(code, asm, config)` and writes it.
4. `Assembly.LoadFrom(proxyCache.CachePath)`.
5. Allows `IOnConfiguringGameProxyCompiler` to adjust settings (e.g. pseudocode filter).

On a cache hit it loads directly, avoiding regeneration on every boot.

### 4.2 Binding

`HaxeProxyManager.Initialize(proxyAssembly)` (`HaxeProxy/Runtime/Internals/`):

- Reads `[HaxeProxyBinding(typeIndex, type)]` attributes on the proxy assembly and builds a
  bidirectional **HL `typeIndex` ↔ CLR `Type`** map;
- Initializes `function_is_hooked_mark` / `function_is_first_break` arrays;
- Registers an `IOnResolveHashlinkType` receiver so `HashlinkType` resolution can fall back to
  custom types;
- Supports **custom inheritance** (`InheritanceManager` / `CustomHaxeType` / `ProtoOverride`),
  letting C# classes inherit Haxe types and override protos (see `[HashlinkTIndex]`,
  `HaxeProxyBinding`).

Generated types link to the underlying `HashlinkObj` via `HaxeProxyBase`:

```
dc.en.Hero (GameProxy, generated strongly typed)
  └─ HaxeProxyBase ── holds HashlinkObj ── HashlinkPointer → HL object
```

Calling `hero.init()` resolves the corresponding `HashlinkFunction` through
`HaxeProxyHelper` and executes it via the marshaling/callback bridge.

### 4.3 By-reference parameters `Ref<T>`

Haxe `ref` parameters (out parameters) are represented on the C# side as
`HaxeProxy.Runtime.Ref<T>`. Generated code and hook delegates follow this convention
(`HookGenerator` maps `ByReferenceType` to `Ref<T>`).

## 5. Closures and Function Invocation

### 5.1 `HashlinkClosure`

`HashlinkClosure` (`Proxy/Clousre/HashlinkClosure.cs`) wraps `HL_vclosure`:

```csharp
var closure = (HashlinkClosure)HashlinkMarshal.ConvertHashlinkObject(ptr);
var action = closure.CreateDelegate<Action>();   // convert to a managed delegate
action();

object? r = closure.DynamicInvoke(arg1, arg2);   // dynamic invocation
```

- If the closure originates from a managed callback (`callback != null`), the managed
  delegate is called directly;
- Otherwise `HashlinkWrapperFactory` generates a wrapper, supporting `BindingThis`;
- `CreateDelegate(Type)` / `CreateDelegate<T>()` adapt to any compatible signature.

### 5.2 From managed delegate to HL callback

- `HlCallbackFactory.GetHlCallback(HashlinkFuncType)` generates a **native-callable stub**
  (`DynamicMethod`) that:
  - converts raw HL arguments into managed arguments
    (`GetObjectFromPtr` / `Ref` / bool normalization);
  - calls `hl_blocking(true)`, then `calli`s the managed delegate, then `hl_blocking(false)`;
  - marshals the return value back; catches managed exceptions and passes them to
    `WrapperHelper.ThrowNetException`;
- Callbacks are cached in a `ConcurrentDictionary<HashlinkFuncType, MethodInfo>` (thread
  static).

### 5.3 Exceptions across the boundary

- If a managed exception leaks into HL, it is wrapped as a `HashlinkNETExceptionObj` (backed by
  the `NETExcepetionError` type) and rethrown through HL's exception mechanism, then restored as
  the original exception on the C# side (`ExceptionDispatchInfo`).
- The native side uses a custom `longjmp` (`hl_set_custom_longjmp`) plus a trap magic number
  (`WrapperHelper`) to propagate exceptions safely between HL and C#.
- Each C#→HL call owns its context on the managed stack; the call stub receives the current
  context pointer through the per-thread `AsmHelperData.current` slot, so re-entrant calls
  cannot overwrite an outer call's saved state.

## 6. Thread Model

Hashlink's GC and `HL_thread_info` are thread-bound. `HashlinkThread`
(`HashlinkSharp/HashlinkThread.cs`) handles registration:

```csharp
HashlinkMarshal.EnsureThreadRegistered();          // common entry point
HashlinkThread.RegisterThread(stacktop);
HashlinkThread.Current;
```

Key points:

- **Every managed thread entering HL must be registered** (otherwise `hl_get_thread()` is
  null and the GC breaks).
- `HashlinkThread`'s constructor sets up TLS, allocates the `hl2cs_return_pointers` buffer, and
  registers an `IOnBeforeGCMark` listener to fix the stack top and
  clean up when the native thread dies.
- `hl_blocking(true/false)` pauses GC marking inside native callbacks.
- Main-thread constraint: `Core.MainThread` / `Core.ThrowIfNotMainThread()`.
- Background work must return to the game thread via `Game.SynchronizationContext` (see
  `Modules/Game.cs`):

```csharp
Game.SynchronizationContext.Post(_ => { /* runs on the game main loop */ }, null);
```

## 7. Code Loading Chain (`hlboot.dat` → VM)

```
file / embedded in exe
   │
   ▼
Native.InitializeGame(data)
   │  hl_code_read(data)  ← Hook_hl_code_read
   │      └─ Broadcast IOnCodeLoading(ref span)
   │           ├─ HlCode.FromBytes(span)         // HashlinkNET.Bytecode
   │           ├─ generate/load GameProxy
   │           ├─ Broadcast IOnGameProxyLoaded
   │           └─ Broadcast IOnModifyingHlCode   // may rewrite HlCode
   │                └─ data = code.ToBytes()     // re-serialize
   │  hl_module_alloc(code)  ← Hook_hl_module_alloc
   │  hl_module_init(m)
   └─ Broadcast IOnNativeVMReady
```

`IOnModifyingHlCode` modifies **bytecode**, while GameProxy was generated before the
modification. Therefore patches must keep function/type signatures identical to the original
bytecode, or the proxy and VM will mismatch (see [07-patch-system.md](07-patch-system.md)).

## 8. Native Library and Function Resolution

When the VM loads a native module, the native hooks broadcast two interceptable events
directly:

```csharp
// resolve a whole library
EventResult<nint> IOnResolveNativeLib.OnResolveNativeLib(string name);
// resolve a function within a library
EventResult<nint> IOnResolveNativeFunction.OnResolveNativeFunction(NativeFunctionInfo info);
```

Built-in handling:

- `std` / `builtin` → `libhl`;
- `std.sys_print` / `std.sys_exit` → redirect to managed logging and exit flow
  (`HashlinkVM`);
- `steam` / `gog` → platform init + `steam.hdll` / `gog.hdll`, optionally enabling Goldberg;
- `sdl` → load `SDL3.dll`, optionally Mesa d3d12;
- everything else → `<name>.hdll` under `FolderInfo.CurrentNativeRoot`.

`NativeModuleResolverModule` can also register known native functions in bulk via
`[UnmanagedCallersOnly]` static methods, and suppresses achievement/login calls under
`noModsMode`.

## 9. Debugging Tips

- Use `HashlinkMarshal.IsAllocatedHashlinkObject` to check whether a pointer is still a valid
  GC object.
- When inside a managed callback, print `HashlinkPointer`, `Type.Name`, and `TypeKind`.
- GC crashes usually mean: unregistered thread, missing `MarkStateful`, or a reclaimed raw
  pointer.
- Missing types usually mean: stale `GameProxy` cache or `HaxeProxyManager` not initialized.
- Enable `GeneratePseudocodeAssembly` to obtain a per-function pseudocode assembly for
  reading.
