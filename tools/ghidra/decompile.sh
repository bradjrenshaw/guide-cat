#!/usr/bin/env bash
# Decompile IL2CPP methods from GameAssembly.dll by name.
#
#   tools/ghidra/decompile.sh setup              one-time: import GameAssembly.dll (no auto-analysis) and
#                                                apply the method map (needs the game running with the dev
#                                                server: GET /methodmap writes it)
#   tools/ghidra/decompile.sh "MGSButton::Press" "MGSButton::OnSubmit"
#                                                decompile matches to stdout
#
# Env: GHIDRA (install dir), GHIDRA_PROJ (project dir), GAME (game dir).
set -euo pipefail
GHIDRA="${GHIDRA:-$HOME/code/Ghidra}"
GHIDRA_PROJ="${GHIDRA_PROJ:-$HOME/code/ghidra-ek2}"
GAME="${GAME:-/c/Program Files (x86)/Steam/steamapps/common/Exploding Kittens 2}"
HERE="$(cd "$(dirname "$0")" && pwd)"
HEADLESS="$GHIDRA/support/analyzeHeadless.bat"
MAP="${TMP:-/tmp}/ek2_methodmap.tsv"

if [ "${1:-}" = "setup" ]; then
  mkdir -p "$GHIDRA_PROJ"
  curl -s -X POST --data-binary "$(cygpath -w "$MAP" 2>/dev/null || echo "$MAP")" http://127.0.0.1:8772/methodmap
  # analyzeHeadless.bat breaks on the parentheses in "Program Files (x86)": import a copy instead (which
  # also pins the project to a known build of the binary).
  cp "$GAME/GameAssembly.dll" "$GHIDRA_PROJ/GameAssembly.dll"
  "$HEADLESS" "$(cygpath -w "$GHIDRA_PROJ")" ek2 -import "$(cygpath -w "$GHIDRA_PROJ/GameAssembly.dll")" -noanalysis \
    -scriptPath "$(cygpath -w "$HERE")" -postScript ApplyMethodMap.java "$(cygpath -w "$MAP")" 2>&1 \
    | grep -E 'ApplyMethodMap|ERROR|Import succeeded|unexpected' || true
  exit 0
fi

OUT="$(mktemp --suffix=.c)"
"$HEADLESS" "$(cygpath -w "$GHIDRA_PROJ")" ek2 -process GameAssembly.dll -noanalysis -readOnly \
  -scriptPath "$(cygpath -w "$HERE")" -postScript Decompile.java "$(cygpath -w "$OUT")" "$@" >/dev/null 2>&1 || true
cat "$OUT"
rm -f "$OUT"
