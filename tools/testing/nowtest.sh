#!/usr/bin/env bash
# Out-of-turn test: stack my draw for a wanted instant card, draw it, then play it THROUGH THE MOD (Enter on
# it) during an opponent's turn, at a moment the game allows (GameData.CanNow, turn player in PlayTurn).
# Stops at the first attempt and prints the state after it. usage: nowtest.sh "<card>" [seconds]
CARD="${1:-Alter the Future (3x) Now}"; LIMIT="${2:-150}"
B=127.0.0.1:8772
SP="$(cd "$(dirname "${BASH_SOURCE[0]}")" && (pwd -W 2>/dev/null || pwd))"   # this folder (Windows form: curl reads @files from it)
DIR="${EK2_TEST_STATE:-$SP/state}"; mkdir -p "$DIR"                              # run state (logs, what has been tested): not in git
st(){ curl -s -X POST $B/eval --data "var d=GuideCat.Game.Table.Data; var cur=GuideCat.Game.Table.Current; var me=GuideCat.Game.Table.Me; string have=\"no\"; foreach (var c in GuideCat.Game.Table.Hand(me)) if (GuideCat.Game.Table.CardName(c) == \"$CARD\") have=\"yes\"; return (GuideCat.Game.Table.InGame && me!=null && !me.Out) + \"|\" + GuideCat.Game.Table.MyState + \"|\" + have + \"|\" + d.CanNow() + \"|\" + (cur!=null? GuideCat.Game.Table.StateOf(cur).ToString():\"-\") + \"|\" + GuideCat.Game.Table.Busy;" | sed 's/^=> //'; }
T0=$SECONDS
while [ $((SECONDS - T0)) -lt "$LIMIT" ]; do
  S=$(st)
  case "$S" in
    False*) echo "out of the game: $S"; exit 1 ;;
    True\|PlayTurn\|no\|*\|False)
      R=$(sed "s/__WANT__/$CARD/" "$SP/rig.cs" | curl -s -X POST $B/eval --data-binary @-); touch "$DIR/rigged.flag"; echo "my turn: $R"
      case "$R" in *"none in pile"*) echo "the card is not in the pile any more"; exit 1;; esac
      curl -s -X POST $B/input --data "key D" >/dev/null; curl -s "$B/wait?frames=120" >/dev/null ;;
    True\|PlayTurn\|yes\|*\|False) curl -s -X POST $B/input --data "key D" >/dev/null; curl -s "$B/wait?frames=120" >/dev/null ;;  # holding it: end my turn
    True\|React\|yes\|True\|PlayTurn\|*)
      echo "trying out of turn: $S"
      curl -s -X POST "$B/activate?screen=table&stop=hand" --data "$CARD" | cut -c1-90
      curl -s "$B/wait?frames=120" >/dev/null
      echo "after: $(st)"; curl -s $B/nav | grep "\[prompt\]" | cut -c1-120; exit 0 ;;
    True\|Defuse*|True\|Plant*|True\|Pick*|True\|*Confirm*|True\|*Reveal*) curl -s -X POST "$B/activate?screen=table&stop=prompt" --data "*" >/dev/null; curl -s "$B/wait?frames=60" >/dev/null ;;
    *) curl -s "$B/wait?frames=15" >/dev/null ;;
  esac
done
echo "timed out: $(st)"; exit 1
