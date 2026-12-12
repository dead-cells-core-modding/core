# 07 · Patch System

"Hooking" intercepts a function at runtime. "Patching" (in this document) means **rewriting
the game's bytecode before the VM executes it**, or integrating with IL-level patching
libraries. DCCM provides three related capabilities:

1. **Bytecode mixins** (`HlMixin`) — declarative, Minecraft-style injection/overwrite.
2. **Low-level bytecode editing** (`HlFunctionPatcher` + `HlCursor`).
3. **Harmony/MonoMod integration** (`HashlinkFunctionPatcher`, see also [06](06-hook-system.md)).

Source: `ModCore/Mixin/`, `HashlinkNET.Bytecode/Editing/`.

---

## 1. Where Patching Fits

```
hlboot.dat ──► HlCode (parsed) ──► [IOnModifyingHlCode: mixins/edit] ──► ToBytes ──► VM
```

The key event is **`IOnModifyingHlCode`**, raised by `HaxeProxyGeneratorModule` after the
`GameProxy` assembly has been generated and loaded, but before the bytecode is handed to
`hl_module_alloc`:

```csharp
if (EventSystem.FindReceivers<IOnModifyingHlCode>().Any())
{
    EventSystem.BroadcastEvent<IOnModifyingHlCode, HlCode>(code);
    data = code.ToBytes();
}
```

Consequences:

- Patches are **ahead-of-VM and structural**: they change the instructions the VM will JIT.
- `GameProxy` is already generated, so **type/function signatures must not change**. You may
  rewrite bodies, add instructions, add locals/globals, but not reshape the public surface the
  proxy expects.
- If nothing listens, the bytecode is not re-serialized (zero overhead).

## 2. Bytecode Mixins (`HlMixin`)

### 2.1 Model

A mixin is a **static class** marked `[HlMixin]`, whose static methods carry `[HlInject]` or
`[HlOverwrite]`. Targets are resolved against the loaded `GameProxy` assembly through
`[HashlinkFIndex]`.

```csharp
[HlMixin]                                  // optional class-level default target
public static class MyMixins
{
    [HlInject(HlInjectionPoint.Head)]
    public static void OnWeaponCreate() { /* runs at the head of Weapon.create */ }

    [HlOverwrite]
    public static Weapon ReplaceCreate(Hero hero, InventItem item)
    {
        // full replacement of the target body
        return ...;
    }
}
```

Apply it during `IOnModifyingHlCode`:

```csharp
void IOnModifyingHlCode.OnModifyingHlCode(HlCode code)
{
    HlMixin.Apply(code, typeof(MyMixins));
}
```

`HlMixin.Apply(code, mixinType)`:

1. Finds the loaded `GameProxy` assembly (by name).
2. Iterates all declared methods; for each with `[HlInject]` or `[HlOverwrite]`:
   - rejects a method carrying both;
   - requires `static`;
   - resolves target type/method from the attribute or class-level `[HlMixin]` default,
     or by explicit `FIndex`;
   - resolves the `HlFunction` from `HlCode` via the target method's `[HashlinkFIndex]`;
   - creates a delegate from the mixin method;
   - applies overwrite or inject.

### 2.2 Target resolution rules

Target type/method are taken in this order:

```
overwrite.Target ?? inject.Target ?? mixin.Target            (CLR type)
overwrite.TargetType ?? inject.TargetType ?? mixin.TargetType (string type name)
overwrite.TargetMethod ?? inject.TargetMethod ?? method.Name   (method name)
overwrite.FIndex ?? inject.FIndex ?? -1                       (explicit function index)
```

- If `FIndex >= 0`, type/method names are ignored and `code.GetFunctionById(FIndex)` is used.
- Otherwise the type is resolved from `GameProxy` (or `Type.GetType`), the method by name
  (also tries a `s_` prefix), and its `[HashlinkFIndex]` index selects the function.

### 2.3 `[HlOverwrite]`

Replaces the entire function body with a call to the mixin method:

```csharp
var patcher = new HlFunctionPatcher(function);
// validate parameter count and return-value presence
var arguments = BuildArguments(patcher, mixinMethod, -1);
patcher.Instructions.Clear();
var cursor = patcher.CreateCursor();
HlOperand? output = null;
if (targetReturnsValue)
{
    var index = patcher.ArgumentCount + patcher.Variables.Count;
    patcher.Variables.Add(patcher.ReturnType);
    output = HlOperand.Register(index);
}
cursor.EmitCall(callback, arguments, output);
patcher.Instructions.Add(new HlInstruction(HlOpcodeKind.Ret,
    output ?? HlOperand.Register(0)));
patcher.Apply();
```

Validation:

- `mixinMethod` parameter count must equal the target's argument count (unless using register
  bindings).
- The mixin must return a value **iff** the target returns a value.

> Because the target body is replaced, other mixins/hooks that expect the original behavior are
> affected. Use overwrite sparingly.

### 2.4 `[HlInject]` and injection points

`HlInjectionPoint` selects where the call is inserted:

| Value | Insert location |
|---|---|
| `Head` | Before the first instruction |
| `Tail` | Before the last `Ret` |
| `Return` | Before every `Ret` |
| `BeforeCall` | Before every call instruction |
| `AfterCall` | After every call instruction |
| `BeforeField` | Before every field access (`Field`/`SetField`) |
| `AfterField` | After every field access |
| `BeforeNew` | Before every `New` |
| `AfterNew` | After every `New` |

Additional attribute options:

- `SiteTarget`: filters Call/Field sites by proto/function/field **name** (matches any
  operand). `null` matches all.
- `Ordinal`: zero-based selection when multiple sites match; negative selects all.
- A non-void injector return is only allowed at `Return`/`Tail`; it replaces the return value.

Insertion is performed **from the end** so earlier insertion indices stay valid.

For `Return`/`Tail`, the return register is read from the `Ret` operand; `[HlReturn]` binds a
parameter to it.

### 2.5 Argument binding

By default (no binding attributes), the injector/overwrite parameters map positionally to the
target's registers `0..n-1`, and the parameter count must equal the target's argument count.

To bind precisely, annotate **every** parameter:

- `[HlRegister(index)]` — bind to an explicit register (argument or local).
- `[HlReturn]` — bind to the return register (only valid at `Return`/`Tail`).

```csharp
[HlInject(HlInjectionPoint.Return)]
public static void OnReturn([HlReturn] Weapon result, [HlRegister(0)] Hero self) { ... }
```

Mixing bound and unbound parameters is rejected.

## 3. Low-Level Bytecode Editing

### 3.1 `HlFunctionPatcher`

`HlFunctionPatcher` (`HashlinkNET.Bytecode/Editing/HlFunctionPatcher.cs`) is a high-level,
editable view over an `HlFunction`, analogous to a Mono.Cecil `MethodBody`:

- `Instructions`: `List<HlInstruction>` with resolved operands (registers, types, functions,
  fields, protos, constants, branch targets).
- `Variables`: editable local registers.
- `ArgumentCount`, `Arguments`, `ReturnType`: read-only signature.
- `CreateCursor(index)`: returns an `HlCursor`.
- `AddInt/AddFloat/AddString`: constant-table additions (deduplicated).
- `Apply()`: writes instructions back through `HlRawFunctionPatcher`, rebuilding raw opcodes,
  constant indices, and branch offsets.

The high-level model hides the implicit `VariableCount` operand of variable-arity opcodes and
resolves field/proto operands relative to their declaring type.

### 3.2 `HlRawFunctionPatcher`

The low-level editor that operates directly on raw instructions/operands/labels. `Apply()` on
the high-level patcher delegates to it. Use the raw layer only when you need byte-level control
that the high-level model cannot express.

### 3.3 `HlCursor`

`HlCursor` mirrors MonoMod's `ILCursor`:

```csharp
var patcher = new HlFunctionPatcher(function);
var cursor = patcher.CreateCursor();
if (cursor.GotoNext(i => i.Kind == HlOpcodeKind.Ret))
{
    cursor.Emit(HlOpcodeKind.Nop);
}
patcher.Apply();
```

- `GotoNext` / `GotoPrev` accept predicates and a `MoveType` (`Before`/`After`).
- `Emit(kind, operands...)` inserts and advances; `Remove()` / `RemoveRange()` delete.
- Branch targets are `HlInstruction` references, so insert/remove needs no manual fixups;
  `Apply()` rewrites offsets.

## 4. Emitting a Call to Managed Code (`HlCursorExtensions.EmitCall`)

Injecting a call to a C# delegate in HL bytecode requires care because the delegate is not
known until runtime. `HlCursorExtensions.EmitCall` handles this:

```csharp
cursor.EmitCall(callback, arguments, output);
```

It emits, in order:

1. A **dyn global** added to `HlCode.Globals` to hold the delegate closure
   (`HlDeferredCalls.Register(code, globalIndex, callback)`).
2. `ToDyn` conversions for non-dyn arguments.
3. `GetGlobal` to load the closure into a dyn register.
4. `CallClosure` to invoke it with the dyn arguments.
5. `SafeCast` to unbox/convert a non-dyn return value.
6. `HlDeferredCalls.Flush()` later writes the delegate into the global slot.

Why deferred? The global slot only has real memory after the native module is created. So the
closure is written at **`IOnAdvancedModuleInitializing`** by `HlDeferredCallModule`:

```csharp
void IOnAdvancedModuleInitializing.OnAdvancedModuleInitializing()
{
    HlDeferredCalls.Flush();
}
```

`Flush` writes each pending delegate into its global via `HashlinkMarshal.WriteDataDyn`,
matching the currently loaded `HlCode`.

> Consequence: you can only register deferred calls **before** flush (i.e. before advanced
> modules initialize). After that, `EnsureNotFlushed` throws.

## 5. Harmony / MonoMod Integration

`HashlinkFunctionPatcher` (see [06 §2](06-hook-system.md)) lets standard Harmony patches target
`GameProxy` methods carrying `[HashlinkFIndex]`. The patch is routed into the HL hook chain:

- `DetourTo(replacement)` creates a `MethodPatcher` detour from a generated processor to the
  replacement.
- IL hooks applied to HL-backed methods trigger `UseCSharpVersionCode(mi, false)` so calls use
  the hooked native path.

This is often easier than writing mixins when you only need IL-level pre/post fix logic on a
specific method.

## 6. Decision Guide

| Need | Mechanism |
|---|---|
| Add behavior around a specific method | `[HlInject]` (Head/Tail/Return) |
| Fully replace a small method | `[HlOverwrite]` |
| Inject before/after a specific call/field/new | `[HlInject]` with `BeforeCall`/`AfterCall`/… + `SiteTarget` |
| Arbitrary instruction rewriting, branches, locals | `HlFunctionPatcher` + `HlCursor` |
| Pre/post IL logic via a known framework | Harmony patch on `GameProxy` |
| Runtime interception without touching bytecode | Hook (see [06](06-hook-system.md)) |

## 7. Rules and Pitfalls

1. **Never change signatures.** GameProxy was generated before patching; only rewrite bodies.
2. **`HlMixin.Apply` must run in `IOnModifyingHlCode`.** Applying later is too late (VM already
   loaded the module) and applying earlier means GameProxy may not exist.
3. **Call static methods only.** Injectors/overwrites must be `static`; the framework rejects
   instance methods.
4. **Return-value rules.** A non-void injector is only valid at `Return`/`Tail`; overwrite must
   match the target's return-value-ness.
5. **Bound parameters are all-or-nothing.** If any parameter uses `[HlRegister]`/`[HlReturn]`,
   every parameter must.
6. **Register indices must exist.** Bound registers/return registers are validated against the
   function's arguments/locals/return type.
7. **Multiple patches compose.** Prefer injections over overwrites; overwrite discards the
   original body and can conflict with other mods.
8. **Deferred calls are one-shot.** After `HlDeferredCalls.Flush`, new deferred calls are
   rejected by design.
9. **Re-serialization cost.** Patching triggers `code.ToBytes()`; keep patches deterministic and
   minimal.
10. **Patching is global.** A mixin affects every call to that function for the session; there
    is no per-object scoping.
