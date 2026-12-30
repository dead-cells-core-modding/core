# 04 · Event System

`EventSystem` is DCCM's **interface-based publish/subscribe bus**: an event is an interface,
a receiver is an object implementing that interface, and broadcasting calls receivers in
priority order. It carries almost all "do something at the right time" responsibility in the
framework and is the preferred way for mods to intervene in the game.

Source: `ModCore.Common/Events/`.

---

## 1. Core Concepts

| Concept | Description |
|---|---|
| Event interface | An interface marked `[Event]` with **at most one parameter** and an optional `EventResult<T>` return |
| Receiver | An `IEventReceiver` (usually via `Module`) implementing the event interface |
| Broadcast | `EventSystem.BroadcastEvent<TEvent>(...)` |
| Priority | `IEventReceiver.Priority`, **lower runs earlier** |
| One-shot event | `[Event(true)]`; may be broadcast only once per process |

### Minimal event definition

```csharp
[Event]                                   // mandatory; otherwise EventCaller init throws
public interface IOnMyThing
{
    void OnMyThing(MyArg arg);            // 0 or 1 parameter
}
```

### Event with a result

```csharp
[Event]
public interface IOnResolveNativeLib
{
    EventResult<nint> OnResolveNativeLib(string name);
}
```

When returning `EventResult<T>`, **the first receiver returning `HasValue == true`
short-circuits** the whole dispatch chain:

```csharp
var r = EventSystem.BroadcastEvent<IOnResolveNativeLib, string, nint>(name);
if (r.HasValue) { /* use r.Value */ }
```

An implicit conversion lets you simply `return somePtr;` (wrapped as `EventResult<T>`).

### Event with a `ref` parameter

Parameters may be `ref`, allowing receivers to mutate the argument (e.g. bytecode):

```csharp
[Event(true)]
public interface IOnCodeLoading
{
    void OnCodeLoading(ref ReadOnlySpan<byte> data);
}
```

## 2. `[Event]` Attribute and Once Semantics

```csharp
[AttributeUsage(AttributeTargets.Interface)]
public class EventAttribute : Attribute
{
    [Flags] public enum EventKind { None = 0, Once = 1, ShowInLog = 2 }

    public EventAttribute(bool once);          // [Event(true)] => Once | ShowInLog
    public EventAttribute(EventKind kind = EventKind.None);

    public EventKind Kind { get; }
    public bool Once => (Kind & EventKind.Once) == EventKind.Once;
}
```

- `[Event(true)]` equals `Once | ShowInLog`: broadcast only once, and logged when raised.
- `[Event]` (no args) equals `EventKind.None`.
- Broadcasting a one-shot event twice throws `InvalidOperationException`.
- One-shot events do **not** use the receiver cache (they iterate the live list), since
  they happen once.

> Nearly all framework lifecycle events are `[Event(true)]`: `IOnCoreModuleInitializing`,
> `IOnHashlinkVMReady`, `IOnBeforeGameInit`, `IOnGameInit`, `IOnGameEndInit`, `IOnGameExit`,
> etc.

## 3. Broadcast API

`EventSystem` offers several overloads:

```csharp
// No argument
void BroadcastEvent<TEvent>(ExceptionHandingFlags flags = Default);

// By value (allows ref struct)
void BroadcastEvent<TEvent, TArg>(TArg arg, flags = Default);
void BroadcastEvent<TEvent, TArg>(ref TArg arg, flags = Default);

// With result (first HasValue short-circuits)
EventResult<TResult> BroadcastEvent<TEvent, TArg, TResult>(TArg arg, flags = Default);
EventResult<TResult> BroadcastEvent<TEvent, TArg, TResult>(ref TArg arg, flags = Default);
```

- `TArg` is constrained with `allows ref struct`, so you can pass `ReadOnlySpan<byte>` etc.
- The no-argument version internally uses `int` and calls `BroadcastEvent<TEvent, int>`.
- The no-result version internally dispatches `BroadcastEvent<TEvent, TArg, object?>`.

### Examples

```csharp
EventSystem.BroadcastEvent<IOnFrameUpdate, double>(dt);
EventSystem.BroadcastEvent<IOnSaveConfig>();
EventSystem.BroadcastEvent<IOnHeroInit>();

var r = EventSystem.BroadcastEvent<IOnResolveNativeFunction,
        IOnResolveNativeFunction.NativeFunctionInfo, nint>(info);
```

## 4. Receiver Registration and Lookup

```csharp
EventSystem.AddReceiver(receiver);      // called automatically by Module's constructor
EventSystem.RemoveReceiver(receiver);

T?  r  = EventSystem.FindReceiver<T>();              // first match
IEnumerable<T> rs = EventSystem.FindReceivers<T>();  // all matches
```

- `Module` / `ModBase` auto-register in their constructors; no manual registration needed.
- `Config<T>` and `SaveData<T>` do not derive from `Module` but still call `AddReceiver`
  in their own constructors.
- The static `OnAddReceiver` / `OnRemoveReceiver` events can be used to observe registration
  changes (the cache invalidation relies on them).

## 5. Dispatch Mechanism (key implementation)

Event invocation is not a plain virtual call; it goes through a **dynamic-IL unified
adapter**.

### `EventCaller<TEvent>`

In its **static constructor** (`EventCaller.cs`):

1. Reads the `[Event]` attribute (missing → throw).
2. Uses reflection to find the **first method with fewer than 2 parameters**.
3. Generates a `DynamicMethod` with the uniform signature
   `ModuleEventCall(object self, nint refArg, nint resultRef)`:
   - if the method returns a value, push `resultRef` first (as the `Stobj` target);
   - push `self`;
   - if there is one parameter, push `refArg` and `ldobj`-dereference it unless it is a
     `byref` parameter;
   - `callvirt` the target method;
   - if it returns `EventResult<T>`, `stobj` it back to `resultRef`.

This lets `EventSystem` handle any event signature with **one dispatch loop**, with no
per-event reflection invocation:

```csharp
EventCaller<TEvent>.Invoke(ev, ref arg, out EventResult<TResult> result);
```

`Invoke` passes argument and result addresses via `Unsafe.AsPointer`; pure pointer work,
no boxing.

### `EventReceiversCache<TEvent>`

Caches the receiver array per event type (`EventReceiversCache.cs`):

- Subscribes to `OnAddReceiver` / `OnRemoveReceiver` in its static constructor;
- Clears `cachedReceiver` when a matching receiver is added/removed;
- `GetReceivers()` rebuilds the array when the cache is empty or the length mismatches.

One-shot events (`IsCallOnce`) bypass the cache and iterate the live collection.

### `EventReceiverList`

The underlying receiver collection (`Events/Collections/EventReceiverList.cs`):

- Organizes receivers into a tree + block arrays keyed by `Priority`, enumerated in
  **ascending** priority (small → large);
- Uses a `version` field for safe enumeration: the version is captured when enumeration
  starts, so receivers added during dispatch are not included in the current round;
- `Add` deduplicates (adding the same object twice keeps one copy); `Remove` nulls the slot.

> This means: **registering a new receiver inside an event callback will not crash with
> "collection modified while enumerating"**; the new receiver takes effect from the next
> broadcast.

## 6. Exception Handling

`ExceptionHandingFlags` (`[Flags]`) controls exception behavior during broadcast:

| Flag | Behavior |
|---|---|
| `Default (0)` | Log and **rethrow the first exception**, aborting later receivers |
| `Continue` | Log, continue with remaining receivers, then throw `AggregateException` |
| `NoThrow` | Log, continue, **do not throw** |
| `Quiet` | Do not log (combine with other flags) |
| `DirectRethrow` | Rethrow directly, **no wrapping, no logging** |

There is also `EventBreakException`: a receiver can throw it to intentionally break the
broadcast; if its `InnerException` is non-null, it is rethrown as-is via
`ExceptionDispatchInfo` (preserving the stack).

**Convention**: framework module boundaries typically use the default policy (fail loudly);
scenarios that should keep going (e.g. saving multiple mods' data) may use
`Continue`/`NoThrow`, but **must log**.

## 7. Adding a New Lifecycle Event

To add `IOnAfterSomething`:

1. Create the interface under `Events/Interfaces/...`, mark it `[Event]` or `[Event(true)]`,
   and declare a method with at most one parameter.
2. Choose the trigger point and call
   `EventSystem.BroadcastEvent<IOnAfterSomething, TArg>(arg)` from the right module/native
   callback.
3. Receivers derive from `Module` (or implement `IEventReceiver`) and implement the method.
4. If a return value is needed, set the method return type to `EventResult<T>` and use the
   three-generic overload.
5. Document whether the trigger is before/after GameProxy load and VM-ready; add comments if
   subtle.

## 8. Common Pitfalls

| Pitfall | Explanation | Fix |
|---|---|---|
| Interface method has 2+ parameters | `EventCaller` generation throws `NotSupportedException` | Aggregate into one parameter object/record |
| Return type is not `EventResult<T>` | Generation throws `NotSupportedException` | Use `EventResult<T>` or `void` |
| Missing `[Event]` | First access to `EventCaller<TEvent>` throws | Always annotate |
| Broadcasting a `[Event(true)]` event twice | Throws `InvalidOperationException` | Broadcast one-shot events once |
| Heavy work inside events | Blocks the main thread / GC | Keep events light; go async then return to the main thread |
| Broadcasting off the main thread | Some receivers touch HL objects | Post via `Game.SynchronizationContext` |

## 9. Event Categories

| Category | Directory | Examples |
|---|---|---|
| Framework init | `Events/Interfaces/` | `IOnCoreModuleInitializing`, `IOnAdvancedModuleInitializing` |
| Game lifecycle | `Events/Interfaces/Game/` | `IOnBeforeGameInit`, `IOnGameInit`, `IOnGameEndInit`, `IOnFrameUpdate`, `IOnGameExit` |
| Hero | `Events/Interfaces/Game/Hero/` | `IOnHeroInit`, `IOnHeroUpdate`, `IOnHeroDispose` |
| Save | `Events/Interfaces/Game/Save/` | `IOnBeforeSavingSave`, `IOnAfterLoadingSave`, `IOnBeforeSavingModdedSave`, `IOnAfterLoadingModdedSave` |
| CDB/Pak/language | `Events/Interfaces/Game/` | `IOnAfterLoadingCDB`, `IOnLoadedPak`, `IOnUpdatedPakRecord`, `IOnLoadingLanguage` |
| Mod discovery | `Events/Interfaces/Mods/` | `IOnFindingMods`, `IOnRegisterModsType`, `IOnCollectedModInfo`, `IOnPostprocessModInfos` |
| VM/native | `Events/Interfaces/VM/` + `ModCore.Common` | `IOnCodeLoading`, `IOnHashlinkVMReady`, `IOnNativeVMReady`, `IOnStartGame`, `IOnResolveNativeLib`, `IOnResolveNativeFunction`, `IOnModifyingHlCode` |
| GC | `ModCore.Common/Events/Interfaces/VM/` | `IOnBeforeGC`, `IOnAfterGC`, `IOnBeforeGCMark`, `IOnAfterGCMark`, `IOnGCSearchRoot` |

See [10-lifecycle-reference.md](10-lifecycle-reference.md) for the full table.
