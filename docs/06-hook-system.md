# 06 · Hook System

DCCM has two distinct hook layers:

1. **Hashlink function hooks** — intercept a Haxe/HL function at its entry pointer. This is
   what mods usually mean by "hooking a game function".
2. **Native hooks** — detour a raw native C function by address (used by the framework itself
   and by advanced mods).

Both are built on MonoMod's detour infrastructure but expose very different abstractions.
This document explains how each works, how to use them, and how they compose.

Source: `ModCore/Modules/HashlinkHooks.cs`, `ModCore/Hooks/`,
`ModCore/Modules/NativeHooks.cs`.

---

## 1. Hashlink Function Hooks

### 1.1 The facade: `HashlinkHooks`

`HashlinkHooks` is a `Preload` core module (`[CoreModule(Preload)]`) that owns a dictionary of
`HashlinkHookManager` (one per target function) and a list of `HookHandle`s.

```csharp
public unsafe class HashlinkHooks : CoreModule<HashlinkHooks>, ...

// Create by name:
public HookHandle CreateHook(string typeName, string protoName, Delegate hook,
    bool enableByDefault = true);

// Create by HashlinkFunction:
public HookHandle CreateHook(HashlinkFunction func, Delegate hook,
    bool enableByDefault = true);
```

`HookHandle` exposes `Enable()` / `Disable()` and the underlying `Hook`.

Usage:

```csharp
var hooks = HashlinkHooks.Instance;
var handle = hooks.CreateHook("tool.$Weapon", "create", Hook_WeaponCreate.Hook_create);
handle.Enable();   // enableByDefault = true already enables it
```

The hook delegate's first parameter is `orig`, followed by the target function's parameters:

```csharp
public delegate Weapon orig_create(Hero hero, InventItem item);

public static Weapon Hook_create(orig_create orig, Hero hero, InventItem item)
{
    // Optionally inspect/modify arguments
    var result = orig(hero, item);   // call the original (or the previous hook in the chain)
    // Optionally inspect/modify the result
    return result;
}
```

> If you do not call `orig(...)`, you fully replace the function. If you do, your hook is a
> wrapper.

### 1.2 The hook chain: `HashlinkHookManager`

One `HashlinkHookManager` per target function. Its constructor (simplified):

```csharp
public HashlinkHookManager(nint target, HashlinkFunction func)
{
    funcType = func.FuncType.BaseFunc;
    callback = HlCallbackFactory.GetHlCallback(func.FuncType);

    // Install a native detour at target + FS_OFFSET_NATIVE_HOOK.
    hook = NativeHooks.Instance.CreateHook(
        target + HashlinkFunction.FS_OFFSET_NATIVE_HOOK,
        callback.NativePointer, true);

    callback.RedirectTarget = hook.Original;
    callback.Target = CreateDelegateAdapt().CreateAnonymousDelegate(this);
    SetupOrigin(hook.Original);
}
```

What happens:

1. **Native detour at the HL entry** — `target` is `HashlinkFunction.EntryPointer` (the
   native code address stored in `functions_ptrs[findex]`); the detour is installed at
   `target + FS_OFFSET_NATIVE_HOOK` (currently `0`). `NativeHooks.CreateHook` redirects it to
   a generated callback stub (`callback.NativePointer`).
2. **Callback stub** — `HlCallbackFactory` builds an `hl→cs` bridge with correct calling
   convention and marshaling.
3. **Redirect to original** — `callback.RedirectTarget = hook.Original` makes `orig(...)` work.
4. **Adapter** — `CreateDelegateAdapt()` builds a `DynamicMethod` matching the HL function
   signature. It boxes the typed arguments into `object[]`, calls `HookEntry`, and unboxes the
   result.

### 1.3 Composing multiple hooks

`HookEntry` lazily builds the chain:

```csharp
HashlinkClosure prev = origClosure;
for (int i = 0; i < hooks.Count; i++)
{
    var h = hooks[i];
    var fpt = h.GetType().GetDelegateInvoke().GetParameters()[0].ParameterType;
    object prevDel = (fpt == typeof(HashlinkClosure)) ? prev : prev.CreateDelegate(fpt);
    prev = new HookOrigClosure(funcType, hooks[i].Bind(prevDel));
}
cachedHookChain = prev;
```

- `hooks[0]` wraps the original; `hooks[1]` wraps `hooks[0]`; … so **the last-added hook is the
  outermost and runs first**.
- Each hook's `orig` is bound to the previous chain link, so calling `orig` runs the rest of
  the chain and eventually the original.
- Adding/removing a hook sets `cachedHookChain = null`, rebuilding on the next call.
- `HaxeProxyManager.function_is_hooked_mark[index] = true` tells the proxy path to route calls
  through the native hook rather than the pure C# version.

`HookOrigClosure` (`Hooks/HookOrigClosure.cs`) is a specialized `HashlinkClosure` that wraps a
managed delegate as if it were the original, with `HashlinkPointer => 0`.

### 1.4 Generated typed hooks (`Hook_*`)

The code generator (`HashlinkNET.Compiler/Steps/Hooks/GenerateHooksClassStep.cs`) emits a
`Hook_<Type>` class for every HL object type, containing:

- `orig_<method>` delegate type (the original signature),
- `hook_<method>` delegate type (first parameter `orig`),
- `add_<method>` / `remove_<method>` accessors that call `HaxeProxyHelper.AddHook(findex, hook)`,
- a C# `event hook_<method> <Name>`.

This is why typed hooks look like events:

```csharp
Hook_Boot.update += (Hook_Boot.orig_update orig, Boot self, double dt) =>
{
    orig(self, dt);
    // after-update logic
};
```

Under the hood: `HaxeProxyHelper.AddHook` → `HaxeHookManager.AddHook(fid, hook)` →
`EventSystem.BroadcastEvent<IOnAddHashlinkHook>` → `HashlinkHooks.OnAddHashlinkHook` →
`HashlinkHookManager.AddHook`. So typed hooks and manual `CreateHook` share the same chain.

**Prefer typed hooks** when you patch a specific `dc.*` method: they are type-safe, discoverable,
and avoid string lookups.

### 1.5 IL patch interplay

`HashlinkHooks` subscribes to `MonoMod.RuntimeDetour.DetourManager.ILHookApplied`. When an IL
hook is applied to a method carrying `[HashlinkFIndex]`, it calls
`HaxeProxyUtils.UseCSharpVersionCode(mi, false)`, which switches the corresponding HL function
to its **managed implementation** so the IL-hooked body is actually executed
(see also `HarmonyXModule` / `HashlinkFunctionPatcher`).

## 2. Harmony / MonoMod Patches on HL Functions

`HarmonyXModule` (`[CoreModule(Preload)]`, `Priority = -999999`) registers a custom
`PatchManager.ResolvePatcher` handler:

```csharp
private void PatchManager_ResolvePatcher(object? sender, PatchManager.PatcherResolverEventArgs e)
{
    var fidxAttr = e.Original.GetCustomAttribute<HashlinkFIndexAttribute>();
    if (fidxAttr != null)
        e.MethodPatcher = new HashlinkFunctionPatcher(e.Original, fidxAttr.Index);
}
```

`HashlinkFunctionPatcher` (`Hooks/HashlinkFunctionPatcher.cs`) derives from `MethodPatcher` and
bridges Harmony/MonoMod patches to the HL hook chain:

- `PrepareOriginal` / `CopyOriginal` generate a `DynamicMethodDefinition` that forwards to
  `hookManager.GetProcessorChainLast()`.
- `DetourTo(replacement)` installs a detour from the generated processor to the replacement
  (the patched method), so a standard Harmony patch on a `GameProxy` method is redirected
  through the HL hook chain.
- `AddProcessor` marks the function as hooked so the proxy routes through it.

This means a mod can use ordinary Harmony patching:

```csharp
[HarmonyPatch(typeof(dc.tool.Weapon), nameof(dc.tool.Weapon.create))]
static class WeaponCreatePatch { static void Postfix(...) { ... } }
```

as long as the target method carries `[HashlinkFIndex]` (generated proxies do).

## 3. Native Hooks

`NativeHooks` (`[CoreModule(Preload)]`, `Priority = NativeHook`) wraps MonoMod's
`ICoreNativeDetour`:

```csharp
public HookHandle CreateHook(nint target, nint detour, bool applyByDefault = true);
public TTarget CreateHook<TTarget>(nint nativeFunc, TTarget target) where TTarget : Delegate;
```

`HookHandle` exposes `Original` (address of the original function), `Enable()`, `Disable()`.

Two flavors:

1. **Address-based**: `CreateHook(targetAddr, detourAddr)` — you supply raw addresses.
2. **Delegate-based generic**: `CreateHook(nativeFunc, myDelegate)` returns a delegate that
   invokes the original; the module maps both the original and detour delegates to the handle
   for later `EnableHook` / `DisableHook`.

Native hooks are used when the target is a C function (libhl, `modcorenative`, a `.hdll`)
rather than an HL function. The framework uses them internally (e.g. installs detours during
native initialization). For game logic, prefer HL hooks—they give you typed arguments and
`orig`.

### 3.1 Relationship to `HashlinkHookManager`

`HashlinkHookManager` uses `NativeHooks.Instance.CreateHook(...)` internally to detour the HL
function's native entry. So the two layers are not competitors: native hooks are the primitive,
HL hooks are the higher-level, typed abstraction.

## 4. Choosing a Mechanism

| Goal | Use |
|---|---|
| React to a known lifecycle moment | Event (`EventSystem`) |
| Wrap a specific Haxe method with typed args | Generated `Hook_*` event |
| Wrap a HL function referenced only by name | `HashlinkHooks.CreateHook(type, proto, ...)` |
| Use existing Harmony patch code | Harmony + `[HashlinkFIndex]` (auto-routed) |
| Intercept a raw C function | `NativeHooks.CreateHook` |
| Rewrite the function body itself | Bytecode mixin (see [07](07-patch-system.md)) |

## 5. Rules and Pitfalls

1. **Always consider `orig`.** Calling it is the default for wrappers; skipping it replaces the
   function. Be explicit in code and comments.
2. **Signature must match.** The first parameter is `orig`; the rest must match the target
   function exactly (`Ref<T>` for `ref` params). Mismatches produce runtime marshaling errors.
3. **Hook order is non-obvious.** Last-added runs first (outermost). Document ordering if your
   mod depends on it.
4. **Threading.** Hooks run on whatever thread called the function; if you touch UI or other HL
   objects off-thread, follow the threading rules in [05](05-hashlink-interop.md).
5. **Enable/disable within lifecycle.** Install hooks in `IOnBeforeGameInit` /
   `IOnAdvancedModuleInitializing`, not before the VM/proxy exist.
6. **Exceptions propagate into HL.** Throwing from a hook unwinds through the callback stub and
   is rethrown as an HL exception; keep hooks robust.
7. **Do not hook a function you can handle via events.** Hooks alter the call chain and can
   break other mods; events cannot.

## 6. Worked Example (manual hook)

```csharp
public class MyMod(ModInfo info) : ModBase(info), IOnBeforeGameInit
{
    private void Hook_Console_ctor(HashlinkClosure orig, HashlinkObject self)
    {
        orig.DynamicInvoke(self);
        var console = self.AsHaxe<dc.ui.Console>();
        console.activateDebug();
    }

    void IOnBeforeGameInit.OnBeforeGameInit()
    {
        HashlinkHooks.Instance
            .CreateHook("ui.$Console", "__constructor__", Hook_Console_ctor)
            .Enable();
    }
}
```

Note the first parameter is `HashlinkClosure` (the untyped original), which is flexible when you
do not want to depend on the generated original delegate type; `DynamicInvoke` forwards the
arguments.
