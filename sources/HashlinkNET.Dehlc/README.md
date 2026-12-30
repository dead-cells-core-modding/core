# HashlinkNET.Dehlc

Recovers Hashlink metadata from an **HL/C (hlc) compiled AArch64 ELF shared library**
and returns it as a metadata-only `HlCode` (or serialized HLB v4).

This is the productionized form of the mobile investigation: it reads
`libnative-lib.so` from the Android build of Dead Cells (3.5.14 tested) and produces a
bytecode image that DCCM's `HashlinkCompiler` can consume to generate a `GameProxy`.

Pure managed implementation: ELF segments, sections and dynamic symbols are read through
[LibObjectFile](https://github.com/xoofx/LibObjectFile), and a small hand-written
AArch64 decoder covers the instruction set emitted by hlc for type/global initialisation
(`adrp`, `add`, `ldr`/`str`, `stp`/`ldp`, `mov`, `bl`, branches, ...). No native
disassembler library is required, only `HashlinkNET.Bytecode` and `LibObjectFile`.

## Usage

```csharp
using HashlinkNET.Dehlc;

// Faithful metadata (empty names kept for anonymous context enums).
HlCode code = HlcMetadataExtractor.Extract("libnative-lib.so");

// Serialized metadata-only HLB (v4).
byte[] hlboot = HlcMetadataExtractor.ExtractHlboot("libnative-lib.so");

// For feeding HashlinkCompiler without function bodies, rename anonymous enums
// so the arrow-function-context heuristic does not require closure data.
byte[] proxyHlb = HlcMetadataExtractor.ExtractHlboot("libnative-lib.so",
    new HlcExtractionOptions { NormalizeAnonymousEnums = true });
```

`extract` overloads accepting `byte[]` are available for in-memory images. An optional
`Action<string>` progress callback receives one line per pass.

### DCCMTool command

The library is wired into `DCCMTool` as `dehlc extract`:

```powershell
DCCMTool dehlc extract -i libnative-lib.so -o mobile-meta.hlboot.dat
DCCMTool dehlc extract -i libnative-lib.so -o mobile-meta.proxy.hlboot.dat --normalize-enums
```

Options: `-i|--input` (required), `-o|--output` (required), `--normalize-enums`
(rename anonymous arrow-function context enums; use before GameProxy generation),
`--quiet` (no progress output).

## What is recovered

| Table | Contents |
|---|---|
| Types | Complete `hl_type` graph: Obj/Struct with fields, prototypes and bindings; Fun/Method signatures; Enum constructs; Virtual fields; Ref/Null/Packed parameters; Abstract names from symbols. Duplicate `hlt_*`/`t$_*` aliases of primitive, array and dynobj kinds are collapsed into one entry. 24,965 types for the tested mobile build. |
| Functions | 38,070 `hl_functions_ptrs` entries in original findex order. |
| Natives | 486 native entries, split from the function table (Haxe functions are identified by proto/binding references, class-name prefixes and closure naming). `lib`/`name` come from the C symbol `<lib>_<name>` (`hl` → `std`). |
| Globals | 3,818 globals in original `hl_init_roots` order, typed from `hl_type_obj.global_value` links, `fun$init` enum/interface casts, and name rules; `GlobalValue` is set on 2,491 types. |

Not recovered: function bodies, constants, debug info. Every non-native function is
emitted with the argument registers followed by one return register typed as the
function's return type, and a single `Ret rN` placeholder that returns that register
(`void` functions include a `void` return register). Type indices are synthetic (the
original HLC image has no bytecode type table) and follow the ascending address order of
the ELF type symbols, so they depend on link layout; function findexes and global order
are original.

## How it works

1. Load the ELF with LibObjectFile: program segments, `.text`, `.dynsym` and the
   `.rela.dyn` / `.rela.plt` RELA sections.
   Symbols `t$...`/`hlt_...` of size >= 32 are `hl_type` descriptors (`kind` at offset 0).
2. Decode `hl_init_types` and `fun$init` linearly with a tiny register tracker:
   `adrp` pages, GOT loads (resolved through relocations), `add` immediates, `mov`,
   `str`/`stp` stores into type payloads, `bl`/`blr` clobbering x0–x18, plus the
   compiler's tail-merged `ldr xN,[xN,#got]; b` stubs at the end of `.text`.
3. Decode static payloads: `hl_type_obj` (name/super/fields/protos/bindings),
   `hl_type_fun` (args/ret), `hl_type_enum` (construct stride 40 bytes), `hl_type_virtual`.
4. Rebuild the function table from `hl_functions_ptrs` and `hl_functions_types`.
5. Recover the global table: order from the `hl_add_root(&g$X)` calls in `hl_init_roots`;
   types from object `global_value` stores (offset 0x38), enum class-object stores
   (offset 0x18), `fun$init` `Type_initEnum`/`hl_dyn_castp` constructor initialisation,
   and name rules for the few remaining interface/core globals.
6. Build an `HlCode` (HLB v4) with `Types`, `Functions`, `Natives`, `Globals` and
   `GlobalValue` set; each function gets argument locals, a return-typed local and a
   `Ret` of it, with no debug data.

## Validation

On `libnative-lib.so` (3.5.14-bilibili, arm64-v8a):

- 24,965 types (10 primitives, one Array and one DynObj), 37,584 functions + 486 natives,
  3,818 globals, 23,581 strings;
  no invalid type references, no unknown global types.
- Result matches the Python reference extraction used during the investigation except
  for two intentional corrections: duplicate primitive/Array/DynObj aliases are collapsed
  to one type entry, and the shared Array class-object global (`g$_hl_types_ArrayBase`) is
  typed as `hl.types.$ArrayBase` (matching the PC hlboot) instead of a sibling's companion
  type.
- `HashlinkCompiler` compiles the normalized output to a GameProxy with 62,433 types,
  335,215 methods, 78,341 fields and 2,491 `Class` properties (one per type with a
  `GlobalValue`).

## Limits

- Only AArch64 ELF (64-bit, little-endian) is supported; the armeabi-v7a library is not.
- Assumes the HL 2.0-ish layouts used by this build (32-byte `hl_type`, 80-byte
  `hl_type_obj`, 24-byte field/proto entries, 40-byte enum construct). Other hlc
  versions may need layout adjustments.
- Interpreted as "the AArch64 ELF produced by hlc"; a bytecode `.hl` file is not handled.
- A few global types are inferred from names/usage (4 core-type globals, the `Type`
  registry map, 7 enum-constructor globals) because hlc does not keep that data.
