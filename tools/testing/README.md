# Test drivers

Shell scripts that drive the running game through the mod's dev server (`127.0.0.1:8772`, Debug builds
only), used to test card prompts, the tutorial and event speech without a person at the keyboard. They
run in Git Bash on Windows and need `curl`.

They press controls **by name** through `POST /activate` (as Enter on that control would) and real keys
through `POST /input`; none of them counts arrow presses or assumes where focus is. Each one stops at
the first thing that isn't what it expects.

## Before running any of these

- **Solo games count.** "Play with Yourself" games are submitted to the account's single-player
  leaderboard, and leaving a game in progress is a resignation that may lose Treats. Only run these
  on an account whose owner has agreed to that.
- **Rigged games are never won.** `rig.cs` puts a chosen card on top of the draw pile (the way the
  game's own tutorial does). Any game it touched is marked (`state/rigged.flag`) and gets resigned:
  when one opponent is left, and at the end of a campaign. Keep it that way; a rigged win would be an
  unearned score on a public board.
- The dev build mutes game audio and mod speech while the game window is unfocused, so runs are
  silent. Everything spoken is still in `GET /speech?since=N`.

## Scripts

| Script | What it does |
|---|---|
| `newgame.sh "<deck>"` | From the main menu, the game-over screen or a game you're out of: start a solo game on that deck. `AIS=3` sets the number of AI players, `LEAVE=1` resigns a game you're still in first. Dismisses the first-time popups. |
| `cardtest.sh "<card,card>" [seconds] [stop-regex]` | Plays on the table: on your turn plays a listed card not yet tested, else draws; answers prompts by name and logs each one to `state/prompts.log`. Stops at reorder prompts so they can be done by hand. Options below. |
| `campaign.sh "<deck>" "<cards>" [AIs]` | About three minutes of `cardtest.sh`, starting a new game whenever you're out. |
| `findgame.sh "<deck>" "<card>" [AIs] [max]` | Starts games until the card is in the draw pile or your hand (resigning the others). |
| `nowtest.sh "<card>"` | Stacks the draw for an instant card, draws it, then plays it through the mod during an opponent's turn. |
| `resign.sh` | Resigns the game on the table and clears the rigged flag. |
| `tt.sh <step> ...` | Tutorial stepper: `key:<Key>[:frames]`, `hand:<label>` (walk the hand to a card), `act:<stop>:<label>`, `w:<frames>`. Prints the tutorial objective, state and focus after each step. |

`cardtest.sh` options (environment variables):

- `RIG="card,card"`: before drawing, put the first of these that isn't tested or held yet on top of the pile.
- `HOOK=combo.cs`: run an eval script on your turn; it returns `did:<tag>` once per tag (Feral Cat pair, three of a kind).
- `STEAL=1`: when an opponent wears the Tower of Power, steal from them (Favor, else a pair).
- `IDLEPLAY="card"`: play an instant card out of turn when the game's own rule allows it.

## Eval snippets

Sent to `POST /eval` (C#, run inside the game):

- `rig.cs`: card to the top of the draw pile (`__WANT__` = names separated by `|`).
- `combo.cs`: play a Feral Cat pair or a three-card combo from the hand (`__SKIP__` = tags already done).
- `steal.cs`: steal from the Tower of Power's wearer.
- `ftue.cs`: the tutorial's objectives, what each waits for, and the message on screen.
- `rawtext.cs`: the tutorial message's text with non-printing characters shown.

## Other

- `builderr.py <build log>`: the unique errors from a `dotnet build` log, paths shortened.
- `state/` (not in git): `prompts.log`, `tested.txt` (cards already played; delete a line to test it again),
  `held.txt`, `rigged.flag`. Set `EK2_TEST_STATE` to keep it somewhere else.

To get the tutorial offer back after it has been skipped or finished (the game has no menu option):
`curl -X POST 127.0.0.1:8772/eval --data 'EK.AppController.Instance.FTUEController.Reset(); return "ok";'`
