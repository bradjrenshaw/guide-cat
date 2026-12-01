#!/usr/bin/env bash
# Resign the game on the table (a rigged test game is never played to a win), ending on the game-over
# screen or the menu. Does nothing when there's no game I'm still in.
B=127.0.0.1:8772
SP="$(cd "$(dirname "${BASH_SOURCE[0]}")" && (pwd -W 2>/dev/null || pwd))"   # this folder (Windows form: curl reads @files from it)
DIR="${EK2_TEST_STATE:-$SP/state}"; mkdir -p "$DIR"                              # run state (logs, what has been tested): not in git
IN=$(curl -s -X POST $B/eval --data 'var me=GuideCat.Game.Table.Me; return (GuideCat.Game.Table.InGame && me!=null && !me.Out).ToString();')
case "$(curl -s $B/nav | sed -n 2p)|$IN" in
  *"stack: table(L-10)|=> True")
    curl -s -X POST $B/input --data "key Escape" >/dev/null; curl -s "$B/wait?frames=90" >/dev/null
    curl -s -X POST "$B/activate?screen=MenuSettings" --data "Leave Game" | cut -c1-60
    curl -s "$B/wait?frames=90" >/dev/null
    curl -s -X POST "$B/activate?screen=GenericPopup" --data "Yes" | cut -c1-60
    curl -s "$B/wait?frames=300" >/dev/null
    echo "resigned: $(curl -s $B/nav | sed -n 2p)" ;;
  *) echo "nothing to resign: $(curl -s $B/nav | sed -n 2p)" ;;
esac
rm -f "$DIR/rigged.flag"
