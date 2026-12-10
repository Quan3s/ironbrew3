# IronBrew3

VM-based Lua 5.1 obfuscation, built on the IronBrew2 VM generator.

## Acceptable use

Please read [ACCEPTABLE_USE.md](ACCEPTABLE_USE.md) and follow the project's
commitment not to use this software to create, conceal, or distribute malware.

The existing MIT license remains unchanged. This use statement communicates
the project's expectations; it does not amend the MIT license or create an
additional license restriction.

## Requirements

- .NET SDK 10.0 or newer
- Lua 5.1 compiler (`luac` or `luac5.1`) on `PATH`
- LuaJIT (`luajit`) on `PATH` for the bundled LuaSrcDiet minifier

Both Lua executables must run on the machine performing the obfuscation.
When publishing for another architecture, install matching 32/64-bit Lua
binaries on the target device.

## Build

```bash
dotnet build IronBrew2_Core.sln
```

## Run

```bash
dotnet run --project "IronBrew2 CLI/IronBrew2 CLI.csproj" -- script.lua -o protected.lua
```

Or use a published binary:

```bash
dotnet publish "IronBrew2 CLI/IronBrew2 CLI.csproj" -c Release -r linux-x64 -o artifacts/linux-x64
./artifacts/linux-x64/IronBrew3 script.lua
```

### Cross-architecture builds

`RuntimeIdentifiers` is configured for x64, ARM64 and ARM32 (plus Windows and
macOS). The helper script publishes the three Linux targets:

```bash
./scripts/build-all.sh
```

Use `SELF_CONTAINED=1` for self-contained output, or override the target list:

```bash
RIDS="linux-x64 linux-arm64 linux-arm" ./scripts/build-all.sh
```

Verified targets: `linux-x64`, `linux-arm64`, `linux-arm` (ARMHF).

## CLI

```
IronBrew3 <input.lua> [options]

-o, --output <file>       Output file (default: out.lua)
--seed <value>            Deterministic build seed (any string, 64-bit)
--quiet                   Suppress progress output
--keep-temp               Keep the temporary work directory

--[no-]control-flow       Control-flow transforms
--experimental-cf         Enable experimental comparison rewriting
--[no-]mutate             Opcode mutations
--[no-]super-operators    Super operators
--max-mutations <n>       Maximum opcode mutations
--max-mega-super <n>      Maximum mega super operators
--max-mini-super <n>      Maximum mini super operators
--[no-]compress           Bytecode compression
--[no-]compress-output    Compress the generated VM source
--[no-]encrypt-strings    Encrypt every string literal
--[no-]encrypt-important  Encrypt security-relevant literals
--decrypt-table-len <n>   String decryptor key length cap
--[no-]integrity          Runtime bytecode integrity checks
--integrity-checkpoints <n> Independent integrity checkpoints (1..8)
--[no-]anti-setfenv       Detect environment replacement
--[no-]anti-hook          Detect hooked/replaced globals
--[no-]line-info          Preserve line information
--watermark <id>          Hidden build identifier (auto-generated if omitted)
--vm-layers <n>           Nested VM layers (1..3)
--license-check-stub <f>  Lua snippet injected before the VM entrypoint
--luau                    Treat input as Luau source
--luau-compile <path>     Path to luau-compile (implies --luau)
--luau-opt <0|1|2>        Luau compiler optimization level
-h, --help                Show help
--version                 Show version
```

## Protection layers

- **Bytecode keystream** – every serialized byte is XORed with a
  position-dependent keystream derived from two random key tables and a rolling
  state, instead of a single byte key embedded as a plaintext number.
- **Randomized instruction layout** – the Enum/A/B/C slots are a per-build
  permutation, and virtual opcode ids are stored as `(id * odd) mod 65536`.
- **Per-function encoding** – every serialized function carries its own header
  with opcode multiplier/offset, constant tags, descriptor layout, instruction
  type mapping and AsBx bias, so there is no single format to reverse.
- **Random constant tags** – each constant type gets a distinct 16-bit tag
  instead of one of four small values.
- **Handler morphing** – VM handler bodies get renamed locals, expanded numeric
  literals, opaque dead branches and randomized block structure per build.
- **Super-operator separators** – the instruction-advance step between fused
  handlers is spelled differently on every build.
- **String encryption** – enabled by default; the decryptor uses a two-table
  keystream and a nibble XOR lookup instead of the classic bit-loop.
- **Integrity checks** – a checksum over the embedded bytecode and bounds checks
  on decoded opcodes; failures call a randomized crash routine.
- **Environment guard** – detects `setfenv` replacement of the VM environment.
- **Hook detection** – sensitive globals (`setfenv`, `getfenv`, `pcall`, `error`,
  `rawequal`, `rawget`, `rawset`, `load`, `loadstring`, `string.dump`, debug
  helpers, `game.HttpGet`) are captured at startup and checked for replacement,
  Lua-wrapper hooks and active debug hooks.
- **Seeded HMAC-DRBG randomness** – `--seed` accepts any string (mixed case,
  digits, punctuation); its SHA-256 hash is the master key of an HMAC-DRBG
  generator and each function gets its own derived stream. The same seed
  string always reproduces the same build.
- **Control-flow passes** – jump bouncing, believable dead blocks, numeric
  constant splitting, test duplication and Eq/Lt/Le comparison rewriting run
  automatically.

The `IB_MAX_CFLOW_START()` / `IB_MAX_CFLOW_END()` markers can still be placed in
Lua source to request the maximum control-flow mode for a region.

## Build tracing and extension points

- **Watermark** (`--watermark <id>` or auto-generated): a hidden identifier is
  embedded as an unreferenced string constant, so it is encrypted at rest by
  the bytecode keystream and never affects execution. Every build is appended
  to `ironbrew-builds.log` in the current directory with timestamp, watermark,
  seed and layer count.
- **Integrity checkpoints** (`--integrity-checkpoints <n>`, 1..8): each
  checkpoint checksums a different slice of the bytecode with its own
  multiplier/addend and its own crash routine; a periodic in-loop check samples
  fixed bytecode positions.
- **Anti-hook** (`--[no-]anti-hook`, on by default): captures sensitive globals
  at VM startup and verifies both identity and that they are still native C
  functions. This raises the cost of executor hooks; it cannot be a hard
  boundary because the executor controls the environment.
- **VM layers** (`--vm-layers <n>`, 1..3): re-obfuscates the generated VM
  through additional layers with derived seeds. Each layer multiplies output
  size and runtime cost; 3+ layers automatically disable string encryption
  (the bytecode keystream still applies).
- **License hook** (`--license-check-stub <file>`): injects your Lua snippet
  just before the VM entrypoint. The obfuscator provides the hook point only;
  the license protocol and server stay your responsibility.

## Output size

`--compress-output` LZW-compresses the generated VM source and wraps it in a
small self-decompressing bootstrap. The compressed form is most effective on
large or multi-layer builds (a 3-layer build shrinks from ~474 KB to ~128 KB);
single small scripts may see little or no gain because obfuscated code has high
entropy. The resulting file requires `loadstring` or `load` at runtime.

## Luau

Luau input is supported through a dedicated front-end (see
[docs/luau-support.md](docs/luau-support.md)). Published Linux binaries already
embed a matching `luau-compile` for x64, ARM64 and ARM32, so one file is enough:

```bash
IronBrew3 script.luau -o protected.lua
```

On other platforms, or when you want a specific Luau version, provide the
compiler explicitly:

```bash
IronBrew3 script.luau -o protected.lua \
  --luau-compile /path/to/luau-compile --luau-opt 0
```

`.luau` files are detected automatically. Because Luau bytecode is explicitly
unstable, the loader currently targets bytecode versions 3..14 (developed
against version 14) and rejects unsupported opcodes with a clear error instead
of emitting a broken chunk.

## Tests

`Tests/*.lua` are Lua 5.1 scripts covering opcodes, closures, tables, varargs,
control flow and hashing. A typical local check is:

```bash
lua5.1 Tests/test.lua
```

To compare a test through the obfuscator, obfuscate it and run the result with
`lua5.1`, then compare output with the original. Some tests intentionally print
different error locations or rely on undefined Lua behavior (for example `#`
on tables with holes), so exact output differences are expected there.

Developers can pass `IB_CF_SKIP=bounce,dead,num,spam,eqmut` in the environment
to disable individual control-flow passes while debugging.

Luau differential tests live in `Tests/luau/` and compare the obfuscated
output against the Luau interpreter:

```bash
LUAU=/path/to/luau LUAU_COMPILE=/path/to/luau-compile ./Tests/run-luau.sh
```
