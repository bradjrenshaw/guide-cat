#!/usr/bin/env bash
# Start a solo game on the named deck with every seat filled by AI, from the game-over screen or the main
# menu. Every step activates a control BY NAME on a NAMED screen (POST /activate) and stops at the first
# thing that isn't as expected: no arrow-key navigation, no assumptions about where focus is.
DECK="${1:-Barking Kittens}"
B=127.0.0.1:8772
screen(){ curl -s $B/nav | sed -n 2p; }
act(){ # act <screen-substring> <label> [stop]
  local q="screen=$1"; [ -n "$3" ] && q="$q&stop=$3"
  local r i
  for i in 1 2 3 4 5 6 7 8 9 10; do   # a screen that just opened has no controls for a moment
    r=$(curl -s -X POST "$B/activate?$q" --data "$2")
    case "$r" in *"[no render]"*) curl -s "$B/wait?frames=30" >/dev/null;; *) break;; esac
  done
  echo "  $r"
  case "$r" in activated*) return 0;; *) return 1;; esac
}
waitfor(){ # waitfor <screen-substring> [seconds]
  local t0=$SECONDS
  while [ $((SECONDS - t0)) -lt "${2:-20}" ]; do
    case "$(screen)" in *"$1"*) curl -s "$B/wait?frames=30" >/dev/null; return 0;; esac
    curl -s "$B/wait?frames=15" >/dev/null
  done
  echo "  [timeout] waiting for $1; on: $(screen)"; return 1
}
# Whichever of the known screens we're on, do its one step; stop on anything else.
for step in 1 2 3 4 5 6 7 8 9 10 11 12 13 14; do
  S=$(screen)
  case "$S" in
    *"stack: table(L-10)")
      # A fresh game (step > 1) is the goal. A game already there: leave it only if I'm out of it, or
      # LEAVE=1 says to resign it.
      if [ "$step" -gt 1 ]; then echo "on the table"; exit 0; fi
      IN=$(curl -s -X POST $B/eval --data 'var me=GuideCat.Game.Table.Me; return (GuideCat.Game.Table.InGame && me!=null && !me.Out).ToString();')
      case "$IN" in *True*) if [ "$LEAVE" != "1" ]; then echo "a game I'm still in is on the table (LEAVE=1 to resign it)"; exit 1; fi;; esac
      curl -s -X POST $B/input --data "key Escape" >/dev/null
      waitfor MenuSettings || exit 1
      act MenuSettings "Leave Game" || exit 1
      waitfor GenericPopup || exit 1
      act GenericPopup "Yes" || exit 1
      waitfor endgame 30 || waitfor MenuMainMenu 10 || exit 1 ;;
    *endgame*) for i in 1 2 3 4 5 6 7 8; do act endgame "Quit" >/dev/null && break; curl -s "$B/wait?frames=60" >/dev/null; done  # its buttons come a moment after the screen
      waitfor MenuMainMenu 30 || exit 1 ;;
    *MenuMainMenu\(L0\)) act MenuMainMenu "Play" || exit 1; waitfor MenuGameModeSelect || exit 1 ;;
    *MenuGameModeSelect\(L0\)) act MenuGameModeSelect "Play with Yourself" || exit 1; waitfor DeckSelect || exit 1 ;;
    *FTUEPopup*) act FTUEPopup "Skip" || act FTUEPopup "OK" || exit 1; curl -s "$B/wait?frames=90" >/dev/null ;;  # first-time popups (the tutorial offer, the deck info hint)
    *DeckSelect\(L0\)) act DeckSelect "$DECK" || exit 1; waitfor Lobby || exit 1 ;;
    *Lobby\(L0\))
      for r in 1 2 3 4; do act Lobby "Remove" >/dev/null || break; curl -s "$B/wait?frames=60" >/dev/null; done  # clear last game's AI seats
      n=0; while [ "$n" -lt "${AIS:-4}" ]; do act Lobby "Add AI" >/dev/null || break; curl -s "$B/wait?frames=60" >/dev/null; n=$((n+1)); done
      act Lobby "Start" || exit 1
      waitfor table 30 || exit 1 ;;
    "stack:"|"stack: ") curl -s "$B/wait?frames=90" >/dev/null ;;  # between screens (e.g. after exploding, before game over)
    *) echo "unexpected screen: $S"; exit 1 ;;
  esac
done
echo "gave up on: $(screen)"; exit 1
