#!/usr/bin/env bash
# Test expansion card prompts in a solo game, ~45 s per run (rerun to continue).
# usage: cardtest.sh "Alter The Future (3x),Targeted Attack (2x)" [seconds] [stop-states-regex]
# Only acts on the TABLE screen. My turn: play a listed card not yet tested (tested.txt), else draw (the
# mod's D key). Each prompt state met is logged (state + the prompt stop's readout) to prompts.log, then
# answered BY NAME through POST /activate?stop=prompt: reveal / confirm screens -> "Done", plant / bury ->
# "At the bottom", defuse -> "Defuse", anything else -> its first option. States matching the stop regex
# (default: the reorder prompts) end the run so they can be handled by hand. Stops when the game ends, the
# screen isn't the table, or an activation is refused.
B=127.0.0.1:8772
SP="$(cd "$(dirname "${BASH_SOURCE[0]}")" && (pwd -W 2>/dev/null || pwd))"   # this folder (Windows form: curl reads @files from it)
DIR="${EK2_TEST_STATE:-$SP/state}"; mkdir -p "$DIR"                              # run state (logs, what has been tested): not in git
LOG="$DIR/prompts.log"; TESTED="$DIR/tested.txt"; touch "$TESTED"
CARDS="$1"; LIMIT="${2:-45}"; STOPAT="${3:-^PickCardOrder}"
wait_(){ curl -s "$B/wait?frames=$1" >/dev/null; }
answer(){ # answer <label>
  local r; r=$(curl -s -X POST "$B/activate?screen=table&stop=prompt" --data "$1")
  case "$r" in activated*) return 0;; *) echo "REFUSED ($ST): $r"; return 1;; esac
}
LAST=""; T0=$SECONDS
while [ $((SECONDS - T0)) -lt "$LIMIT" ]; do
  case "$(curl -s $B/nav | sed -n 2p)" in *"stack: table"*) ;; *) echo "NOT ON THE TABLE: $(curl -s $B/nav | sed -n 2p)"; break;; esac
  S=$(curl -s -X POST $B/eval --data 'var me=GuideCat.Game.Table.Me; return (GuideCat.Game.Table.InGame && me!=null && !me.Out) + "|" + GuideCat.Game.Table.MyState + "|" + GuideCat.Game.Table.Busy;' | sed 's/^=> //')
  case "$S" in False*) echo "GAME OVER (for me)"; break;; esac
  ST=$(echo "$S" | cut -d'|' -f2); BUSY=$(echo "$S" | cut -d'|' -f3)
  if [ -f "$DIR/rigged.flag" ]; then
    OPP=$(curl -s -X POST $B/eval --data 'int n=0; foreach (var p in GuideCat.Game.Table.Players) if (!GuideCat.Game.Table.IsMe(p.PlayerId) && !p.Out) n++; return n.ToString();' | sed 's/^=> //')
    if [ "$OPP" -le 1 ] 2>/dev/null; then echo "RIGGED GAME NEAR ITS END: resigning"; bash "$SP/resign.sh"; break; fi
  fi
  # IDLEPLAY="<card>": play an instant card through the mod (Enter on it) while it isn't my turn, at a moment
  # the game's own rule allows (GameData.CanNow, and the turn player simply playing). Animations don't matter.
  if [ "$ST" = "Idle" ] && [ -n "$IDLEPLAY" ] && ! grep -qxF "idle:$IDLEPLAY" "$TESTED" && [ "${IDLETRIES:-0}" -lt 12 ]; then
    OKNOW=$(curl -s -X POST $B/eval --data "var d=GuideCat.Game.Table.Data; var cur=GuideCat.Game.Table.Current; bool have=false; foreach (var c in GuideCat.Game.Table.Hand(GuideCat.Game.Table.Me)) if (GuideCat.Game.Table.CardName(c) == \"$IDLEPLAY\") have=true; return (have && d.CanNow() && cur!=null && GuideCat.Game.Table.StateOf(cur).ToString()==\"PlayTurn\").ToString();")
    case "$OKNOW" in *True*)
      R=$(curl -s -X POST "$B/activate?screen=table&stop=hand" --data "$IDLEPLAY")
      IDLETRIES=$(( ${IDLETRIES:-0} + 1 )); wait_ 90
      NS=$(curl -s -X POST $B/eval --data 'return GuideCat.Game.Table.MyState.ToString();' | sed 's/^=> //')
      echo "== idle play $IDLEPLAY (try $IDLETRIES): $R -> state $NS: $(curl -s "$B/speech?since=0" | tail -2 | tr '
' ' ' | cut -c1-160)" | tee -a "$LOG"
      case "$NS" in PickCardOrder*) echo "idle:$IDLEPLAY" >> "$TESTED"; echo "STOP at $NS (out of turn, by hand)"; break;; esac ;;
    esac
  fi
  if [ "$BUSY" = "True" ]; then wait_ 30; continue; fi
  case "$ST" in
    PlayTurn)
      PLAYED=""
      if [ "$STEAL" = "1" ]; then  # an opponent wears the Tower of Power: steal from them (Favor, else a pair)
        R=$(curl -s -X POST $B/eval --data-binary "@$SP/steal.cs")
        case "$R" in *stealing*) PLAYED="steal"; WEARER="${R##*from:}"; echo "== $R" | tee -a "$LOG"; wait_ 120;; esac
      fi
      if [ -n "$HOOK" ] && [ -z "$PLAYED" ]; then  # a scripted play (a combo): the script returns "did:<tag>" once per tag
        R=$(sed "s/__SKIP__/$(tr '\n' ',' < "$TESTED")/" "$SP/$HOOK" | curl -s -X POST $B/eval --data-binary @-)
        case "$R" in *did:*) PLAYED="${R##*did:}"; echo "$PLAYED" >> "$TESTED"; echo "== hook $PLAYED" | tee -a "$LOG"; wait_ 150;; esac
      fi
      IFS=',' read -ra LIST <<< "$CARDS"
      for c in "${LIST[@]}"; do
        [ -n "$PLAYED" ] && break
        grep -qxF "$c" "$TESTED" && continue
        R=$(curl -s -X POST $B/eval --data "foreach (var c in GuideCat.Game.Table.Hand(GuideCat.Game.Table.Me)) if (string.Equals(GuideCat.Game.Table.CardName(c), \"$c\", System.StringComparison.OrdinalIgnoreCase)) { GuideCat.Game.Table.Input.PlayCardDispatcher.Dispatch(c); return \"played\"; } return \"none\";")
        case "$R" in *played*) PLAYED="$c"; echo "$c" >> "$TESTED"; echo "== played $c" | tee -a "$LOG"; wait_ 150; break;; esac
      done
      if [ -z "$PLAYED" ] && [ -n "$RIG" ]; then
        WANT=""; IFS=',' read -ra RL <<< "$RIG"
        for c in "${RL[@]}"; do grep -qxF "$c" "$TESTED" || grep -qxF "idle:$c" "$TESTED" || grep -qxF "held:$c" "$DIR/held.txt" 2>/dev/null || WANT="$WANT|$c"; done
        if [ -n "$WANT" ]; then
          R=$(sed "s/__WANT__/${WANT#|}/" "$SP/rig.cs" | curl -s -X POST $B/eval --data-binary @-)
          case "$R" in *rigged:*) touch "$DIR/rigged.flag"; echo "held:${R##*rigged:}" >> "$DIR/held.txt"; echo "== $R" | tee -a "$LOG";; esac
        fi
      fi
      if [ -z "$PLAYED" ]; then curl -s -X POST $B/input --data "key D" >/dev/null; wait_ 90; fi ;;
    Idle|React|Ready|Lobby|LobbyReady|EnterBoardFromLobby) wait_ 30 ;;
    SwapTopAndBottom|CatomicBomb|ShuffleDeck|DrawBuryCardState) wait_ 30 ;;  # animation-only states: no human input (no H*State in the game)
    *)
      if [ "$ST" != "$LAST" ]; then { echo "-- state $ST"; curl -s $B/nav | grep -E "\[prompt\]"; } >> "$LOG"; fi
      if echo "$ST" | grep -qE "$STOPAT"; then echo "STOP at $ST (by hand)"; LAST="$ST"; break; fi
      case "$ST" in
        PlantExplodingKitten|PlantBuryCardState) curl -s -X POST "$B/activate?screen=table&stop=prompt" --data "At the bottom" | grep -q "^activated" || answer "*" || break ;;
        *Confirm|*CardReveal) answer "Done" || break ;;
        Defuse) curl -s -X POST "$B/activate?screen=table&stop=prompt" --data "Defuse" | grep -q "^activated" || wait_ 90 ;;  # no Defuse: I explode
        PickCardForFavor|PickCardForGarbageCollection|PickCardForPotluck) curl -s -X POST "$B/activate?screen=table&stop=prompt&nth=2" --data "*" | grep -q "^activated" || answer "*" || break ;;
        PickPlayerFor*) { [ -n "$WEARER" ] && curl -s -X POST "$B/activate?screen=table&stop=prompt" --data "$WEARER" | grep -q "^activated"; } || answer "*" || break ;;
        *) answer "*" || break ;;
      esac
      wait_ 60 ;;
  esac
  LAST="$ST"
done
echo "state: $(curl -s -X POST $B/eval --data 'return GuideCat.Game.Table.InGame + "|" + GuideCat.Game.Table.MyState;')"
echo "tested: $(tr '\n' ',' < "$TESTED")"
