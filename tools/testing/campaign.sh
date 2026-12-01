#!/usr/bin/env bash
# Keep testing a deck's cards for ~170 s: (re)start a solo game whenever there's none or I'm out of it, and
# run the card driver. Ends early when every listed card has been played, a reorder prompt needs a hand, or
# anything is refused. usage: campaign.sh "<deck>" "<card,card,...>" [AIs]
DECK="$1"; CARDS="$2"; export AIS="${3:-2}"
SP="$(cd "$(dirname "${BASH_SOURCE[0]}")" && (pwd -W 2>/dev/null || pwd))"   # this folder (Windows form: curl reads @files from it)
DIR="${EK2_TEST_STATE:-$SP/state}"; mkdir -p "$DIR"                              # run state (logs, what has been tested): not in git
B=127.0.0.1:8772
curl -s "$B/speech?since=0" | tail -1 | cut -d: -f1 > "$DIR/speechmark.txt"
alldone(){ IFS=',' read -ra L <<< "$CARDS"; for c in "${L[@]}"; do grep -qxF "$c" "$DIR/tested.txt" || return 1; done; return 0; }
T0=$SECONDS
while [ $((SECONDS - T0)) -lt 170 ]; do
  if alldone; then echo "ALL TESTED"; break; fi
  ALIVE=$(curl -s -X POST $B/eval --data 'var me=GuideCat.Game.Table.Me; return (GuideCat.Game.Table.InGame && me!=null && !me.Out).ToString();')
  case "$(curl -s $B/nav | sed -n 2p)|$ALIVE" in
    *"stack: table"*"|=> True") ;;
    *) echo "-- new game"; rm -f "$DIR/rigged.flag" "$DIR/held.txt"; bash "$SP/newgame.sh" "$DECK" | tail -1 | grep -q "on the table" || { echo "SETUP FAILED: $(curl -s $B/nav | sed -n 2p)"; break; } ;;
  esac
  OUT=$(bash "$SP/cardtest.sh" "$CARDS" 35 "${STOPAT:-^PickCardOrder}")
  case "$OUT" in *STOP*|*REFUSED*) echo "$OUT" | head -2; break;; esac
done
[ -f "$DIR/rigged.flag" ] && bash "$SP/resign.sh"   # a rigged game is resigned, never left to be won
echo "tested: $(tr '\n' ',' < "$DIR/tested.txt")"
