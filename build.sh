#!/usr/bin/env bash
set -euo pipefail

if [[ $# -lt 1 ]]; then
  echo "Usage: $0 <Hollow Knight root> [Debug|Release] [type-filter ...]" >&2
  exit 2
fi

ROOT="$(cd "$(dirname "$0")" && pwd)"
GAME_ROOT="$(cd "$1" && pwd)"
CONFIGURATION="${2:-Release}"
MANAGED="$GAME_ROOT/hollow_knight_Data/Managed"
BEPINEX_CORE="$GAME_ROOT/BepInEx/core"
GENERATED="$ROOT/HKMirror/Generated"
DIST="$ROOT/dist/BepInEx/plugins/HKMirror"

if [[ ! -f "$MANAGED/Assembly-CSharp.dll" ]]; then
  echo "Assembly-CSharp.dll not found under $MANAGED" >&2
  exit 1
fi
if [[ ! -f "$BEPINEX_CORE/BepInEx.dll" ]]; then
  echo "BepInEx.dll not found under $BEPINEX_CORE" >&2
  exit 1
fi

if command -v msbuild >/dev/null 2>&1; then
  BUILD=(msbuild)
elif command -v dotnet >/dev/null 2>&1; then
  BUILD=(dotnet build)
else
  echo "Neither msbuild nor dotnet was found." >&2
  exit 1
fi

"${BUILD[@]}" "$ROOT/HKMirror.Generator/HKMirror.Generator.csproj" -p:Configuration="$CONFIGURATION" -p:Platform=AnyCPU
GENERATOR="$ROOT/HKMirror.Generator/bin/$CONFIGURATION/net472/HKMirror.Generator.exe"
GEN_ARGS=(--managed "$MANAGED" --bepinex-core "$BEPINEX_CORE" --output "$GENERATED")
if [[ $# -gt 2 ]]; then
  shift 2
  for filter in "$@"; do GEN_ARGS+=(--type "$filter"); done
fi

if command -v mono >/dev/null 2>&1; then
  mono "$GENERATOR" "${GEN_ARGS[@]}"
else
  "$GENERATOR" "${GEN_ARGS[@]}"
fi

"${BUILD[@]}" "$ROOT/HKMirror/HKMirror.csproj" -p:Configuration="$CONFIGURATION" -p:Platform=AnyCPU -p:GameRoot="$GAME_ROOT"
mkdir -p "$DIST"
cp "$ROOT/HKMirror/bin/$CONFIGURATION/net472/HKMirror.dll" "$DIST/"
[[ -f "$ROOT/HKMirror/bin/$CONFIGURATION/net472/HKMirror.xml" ]] && cp "$ROOT/HKMirror/bin/$CONFIGURATION/net472/HKMirror.xml" "$DIST/"
[[ -f "$ROOT/HKMirror/bin/$CONFIGURATION/net472/HKMirror.pdb" ]] && cp "$ROOT/HKMirror/bin/$CONFIGURATION/net472/HKMirror.pdb" "$DIST/"
echo "Done. Deployable files are under $DIST"
# HKMirror.csproj 的 CopyPluginToGame target 会在构建时自动部署到游戏插件目录（与 SFCore 行为一致）
if [[ -d "$GAME_ROOT/BepInEx/plugins/HKMirror" ]]; then
  echo "Auto-deployed to $GAME_ROOT/BepInEx/plugins/HKMirror"
fi
