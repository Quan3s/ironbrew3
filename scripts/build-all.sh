#!/usr/bin/env bash
# Publishes IronBrew3 for x86-64, ARM64 and ARM32 (Linux by default).
#
#   ./scripts/build-all.sh                 # framework-dependent
#   SELF_CONTAINED=1 ./scripts/build-all.sh # self-contained single files
#   RIDS="linux-x64 win-x64" ./scripts/build-all.sh
#   LUAU_COMPILER_DIR=/path/to/compilers ./scripts/build-all.sh
#
# LUAU_COMPILER_DIR must contain <rid>/luau-compile (e.g. linux-arm64/luau-compile).
# When provided, the matching compiler is embedded into each executable.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
OUT="${1:-$ROOT/artifacts}"
RIDS="${RIDS:-linux-x64 linux-arm64 linux-arm}"
SELF="${SELF_CONTAINED:-false}"
LUAU_COMPILER_DIR="${LUAU_COMPILER_DIR:-}"

case "$SELF" in
    1|true|yes) SELF=true ;;
    *) SELF=false ;;
esac

EXTRA_ARGS=()
if [ -n "$LUAU_COMPILER_DIR" ]; then
    EXTRA_ARGS+=("-p:LuauCompilerDir=$LUAU_COMPILER_DIR")
fi

for rid in $RIDS; do
    echo "==> Publishing $rid (self-contained=$SELF)"
    dotnet publish "$ROOT/IronBrew2 CLI/IronBrew2 CLI.csproj" \
        -c Release \
        -r "$rid" \
        --self-contained "$SELF" \
        -o "$OUT/$rid" \
        -v q --nologo \
        "${EXTRA_ARGS[@]}"
done

echo "Done. Output: $OUT"
