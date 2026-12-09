#!/usr/bin/env bash
# Publishes IronBrew3 for x86-64, ARM64 and ARM32 (Linux by default).
#
#   ./scripts/build-all.sh                 # framework-dependent
#   SELF_CONTAINED=1 ./scripts/build-all.sh # self-contained
#   RIDS="linux-x64 win-x64" ./scripts/build-all.sh
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
OUT="${1:-$ROOT/artifacts}"
RIDS="${RIDS:-linux-x64 linux-arm64 linux-arm}"
SELF="${SELF_CONTAINED:-false}"
case "$SELF" in
    1|true|yes) SELF=true ;;
    *) SELF=false ;;
esac

for rid in $RIDS; do
    echo "==> Publishing $rid (self-contained=$SELF)"
    dotnet publish "$ROOT/IronBrew2 CLI/IronBrew2 CLI.csproj" \
        -c Release \
        -r "$rid" \
        --self-contained "$SELF" \
        -o "$OUT/$rid" \
        -v q --nologo
done

echo "Done. Output: $OUT"
