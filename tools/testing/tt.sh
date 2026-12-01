#!/usr/bin/env bash
# Tutorial out-of-order tester. usage: tt.sh <step> [step...]
#   key:<Key>[:frames]   press a real key through /input (e.g. key:D, key:shift+Tab:40)
#   hand:<label>[:nth]   focus a hand card by label WITHOUT activating (arrow presses via Home + Down)
#   act:<stop>:<label>   activate a control by name (as Enter on it)
#   w:<frames>           wait
# After every step prints: tutorial objective, player state, mod screen, focused node; then what was spoken.
B=127.0.0.1:8772
SP="$(cd "$(dirname "${BASH_SOURCE[0]}")" && (pwd -W 2>/dev/null || pwd))"   # this folder (Windows form: curl reads @files from it)
DIR="${EK2_TEST_STATE:-$SP/state}"; mkdir -p "$DIR"                              # run state (logs, what has been tested): not in git
st(){
  local o; o=$(curl -s -m 20 -X POST $B/eval --data-binary "@$SP/ftue.cs" | head -1 | sed 's/^=> //' | cut -c1-70)
  echo "   [$o] $(curl -s $B/nav | sed -n 2p) | $(curl -s $B/nav | grep '^>' | cut -c1-60)"
}
M=$(curl -s "$B/speech?since=0" | tail -1 | cut -d: -f1)
for s in "$@"; do
  IFS=':' read -r kind a b <<< "$s"
  case "$kind" in
    key) curl -s -X POST $B/input --data "key $a" >/dev/null; curl -s "$B/wait?frames=${b:-60}" >/dev/null ;;
    w) curl -s "$B/wait?frames=$a" >/dev/null ;;
    act) r=$(curl -s -X POST "$B/activate?screen=table&stop=$a" --data "$b"); echo "   $r" | cut -c1-110; curl -s "$B/wait?frames=90" >/dev/null ;;
    hand) # walk the hand from its first card to the wanted one
      curl -s -X POST $B/input --data "key Home" >/dev/null; curl -s "$B/wait?frames=15" >/dev/null
      for i in 1 2 3 4 5 6 7 8 9 10; do
        f=$(curl -s $B/nav | grep '^>' ); case "$f" in *"[hand] $a"*) n=$((n+1)); if [ "${b:-1}" -le "${n:-1}" ]; then break; fi;; esac
        curl -s -X POST $B/input --data "key DownArrow" >/dev/null; curl -s "$B/wait?frames=15" >/dev/null
      done; n=0 ;;
  esac
  echo "== $s"; st
done
curl -s "$B/speech?since=$M" | cut -c1-170
