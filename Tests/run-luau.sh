#!/usr/bin/env bash
# Differential Luau tests: run each fixture with the Luau interpreter, then
# obfuscate it and run the result with Lua 5.1, comparing the output.
#
# Requires luau and luau-compile. Point LUAU / LUAU_COMPILE at local builds:
#   LUAU=~/luau/build/luau LUAU_COMPILE=~/luau/build/luau-compile ./Tests/run-luau.sh
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
LUAU="${LUAU:-luau}"
LUAU_COMPILE="${LUAU_COMPILE:-luau-compile}"
LUA="${LUA:-lua5.1}"
LUAU_OPT="${LUAU_OPT:-1}"

for tool in "$LUAU" "$LUAU_COMPILE" "$LUA"; do
    if ! command -v "$tool" >/dev/null 2>&1; then
        echo "SKIP: $tool not found"
        exit 0
    fi
done

failed=0
for fixture in "$ROOT"/Tests/luau/*.luau; do
    name="$(basename "$fixture")"
    work="$(mktemp -d)"
    trap 'rm -rf "$work"' EXIT

    expected="$("$LUAU" "$fixture")"

    if ! dotnet run --project "$ROOT/IronBrew2 CLI/IronBrew2 CLI.csproj" --quiet -- \
        "$fixture" -o "$work/out.lua" \
        --luau-compile "$LUAU_COMPILE" --luau-opt "$LUAU_OPT" --seed 1 >"$work/build.log" 2>&1; then
        echo "FAIL $name (build)"
        tail -5 "$work/build.log"
        failed=1
        continue
    fi

    if ! actual="$(timeout 30 "$LUA" "$work/out.lua" 2>&1)"; then
        echo "FAIL $name (run)"
        echo "$actual" | head -5
        failed=1
        continue
    fi

    if [ "$expected" != "$actual" ]; then
        echo "FAIL $name (output)"
        diff <(echo "$expected") <(echo "$actual") | head -20
        failed=1
    else
        echo "OK $name"
    fi
done

exit $failed
