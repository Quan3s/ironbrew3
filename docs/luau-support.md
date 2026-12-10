# Luau support

## Current state

The project now has a Luau front-end:

- `IronBrew2/Luau/LuauDeserializer.cs` parses Luau bytecode (LBC) versions
  3..14, including the string table, per-proto constants, upvalue/proto
  metadata, line info, debug info and feedback vectors. It is developed against
  bytecode version 14 / type version 3.
- `IronBrew2/Luau/LuauTranslator.cs` lowers the supported opcode subset into
  the Lua 5.1 IR consumed by the VM generator.
- The CLI auto-detects `.luau` files, or `--luau` / `--luau-compile <path>`.
  `--luau-opt <0|1|2>` selects the Luau compiler optimization level.
- Published Linux binaries embed `luau-compile` for their own architecture
  (x64, ARM64, ARM32) and extract it at runtime. Other platforms must provide
  it on PATH or through `--luau-compile`.

Because Luau bytecode is explicitly unstable, the Luau version must match the
loader. Unsupported opcodes raise a descriptive exception instead of producing
a broken chunk.

## Supported lowering

- loads/moves: `LOADK`, `LOADKX`, `LOADN`, `LOADB`, `LOADNIL`, `MOVE`
- globals/imports: `GETGLOBAL`, `SETGLOBAL`, `GETIMPORT`
- tables: `GETTABLE`, `SETTABLE`, `GETTABLEKS`, `SETTABLEKS`, `GETTABLEN`,
  `SETTABLEN`, `NEWTABLE`, `DUPTABLE`, `SETLIST`
- upvalues/closures: `GETUPVAL`, `SETUPVAL`, `CLOSEUPVALS`, `NEWCLOSURE`,
  `DUPCLOSURE`, `CAPTURE`
- calls: `CALL`, `CALLFB`, `NAMECALL`, `RETURN`
- arithmetic: `ADD/SUB/MUL/DIV/MOD/POW` and their `K` variants, `SUBRK`,
  `DIVRK`, `IDIV`, `IDIVK` (lowered to `math.floor`), `CONCAT`, `NOT`, `MINUS`,
  `LENGTH`, `AND`, `OR`, `ANDK`, `ORK`
- control flow: `JUMP`, `JUMPBACK`, `JUMPX`, `JUMPIF`, `JUMPIFNOT`,
  `JUMPIFEQ/NOTEQ/LT/LE/NOTLT/NOTLE`, `JUMPXEQKNIL/KB/KN/KS`
- loops: `FORNPREP`/`FORNLOOP` (lowered to explicit comparisons),
  `FORGPREP`, `FORGPREP_INEXT`, `FORGPREP_NEXT`, `FORGLOOP`
- varargs: `PREPVARARGS`, `GETVARARGS`
- no-ops: `NOP`, `BREAK`, `COVERAGE`, `FASTCALL*` (the following normal call is
  kept)

## Not supported yet

- vector/buffer operations and vector constants
- class opcodes (`NEWCLASS`, `NEWCLASSMEMBER`, `CONSTRUCT`, private fields)
- `FASTPCALL`, `NATIVECALL`, `CMPPROTO`
- `LOADB` with a jump offset greater than 1
- `SETLIST` multret with a non-standard source register or start index
- `LCT_VAL` captures are treated as reference captures; Luau only emits them
  when the value is immutable afterwards, so behaviour matches

## Testing

Fixtures live in `Tests/luau/` and can be checked differentially against the
Luau interpreter:

```bash
LUAU=/path/to/luau LUAU_COMPILE=/path/to/luau-compile ./Tests/run-luau.sh
```

The generated VM is Lua 5.1, so the result runs on any Lua 5.1 interpreter.

## Later work

1. More opcode lowering (classes, vectors, fastcall variants).
2. Version-specific loaders instead of a single range parser.
3. Golden tests pinned to a Luau release.
