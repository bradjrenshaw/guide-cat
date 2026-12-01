#!/usr/bin/env bash
# Start solo games on a deck until the wanted card is in the draw pile or my hand (resigning the others).
# usage: findgame.sh "<deck>" "<card>" [AIs] [max games]
DECK="$1"; CARD="$2"; export AIS="${3:-2}"; MAX="${4:-5}"
B=127.0.0.1:8772
SP="$(cd "$(dirname "${BASH_SOURCE[0]}")" && (pwd -W 2>/dev/null || pwd))"   # this folder (Windows form: curl reads @files from it)
DIR="${EK2_TEST_STATE:-$SP/state}"; mkdir -p "$DIR"                              # run state (logs, what has been tested): not in git
for g in $(seq 1 "$MAX"); do
  rm -f "$DIR/rigged.flag" "$DIR/held.txt"
  ok=""; for try in 1 2 3; do   # leaving can fail while the opening cutscene still runs: wait and retry
    LEAVE=1 bash "$SP/newgame.sh" "$DECK" | tail -1 | grep -q "on the table" && { ok=1; break; }
    curl -s "$B/wait?frames=300" >/dev/null
  done
  [ -n "$ok" ] || { echo "setup failed: $(curl -s $B/nav | sed -n 2p)"; exit 1; }
  curl -s "$B/wait?frames=700" >/dev/null   # the deal and the opening cutscene
  W=$(curl -s -X POST $B/eval --data "var d=GuideCat.Game.Table.Data; for (int i=0;i<d.DrawPile.Count;i++) if (GuideCat.Game.Table.CardName(d.DrawPile[i]) == \"$CARD\") return \"pile\"; foreach (var c in GuideCat.Game.Table.Hand(GuideCat.Game.Table.Me)) if (GuideCat.Game.Table.CardName(c) == \"$CARD\") return \"mine\"; return \"elsewhere\";")
  echo "game $g: $CARD is $W"
  case "$W" in *pile*|*mine*) exit 0;; esac
done
echo "not found in $MAX games"; exit 1
