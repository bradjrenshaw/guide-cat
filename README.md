# Guide Cat

A screen-reader accessibility mod for **Exploding Kittens 2** (Steam, Windows), for blind and
visually-impaired players. It speaks the game through your screen reader and lets you play
entirely from the keyboard.

Download the [latest release](https://github.com/bradjrenshaw/guide-cat/releases/latest); the
installer there, GuideCatInstaller.exe, sets everything up. You need
[Exploding Kittens 2 on Steam](https://store.steampowered.com/app/2999030/).

For discussion of Guide Cat, as well as my other modding projects, I have a
[Discord](https://discord.gg/Dz8u2Pr9py).

If you would like to support my modding work, I also have a
[Patreon](https://www.patreon.com/bradjrenshaw).

- **Speech** through your screen reader (NVDA, JAWS and others), with a Windows voice as a
  fallback when none is running.
- **Menus**: the title screen, game setup and the deck choice, settings, the rulebook, the
  leaderboards, the lobby and the shop.
- **The table**: your hand, every card played, whose turn it is, the draw pile, and every prompt
  the game puts to you, for the base game and the expansion cards.
- **The tutorial**, start to finish.
- **Online play**: your profile, friends, invites and chat.

## Requirements

- Windows, and the Steam version of Exploding Kittens 2.
- An internet connection the first time you start the game after installing (see
  [The first start](#the-first-start)).

## Installing

### With the installer (recommended)

The installer finds your game, puts every file in the right place, and later updates or removes
the mod for you. Use it unless you have a reason not to.

1. Download **GuideCatInstaller.exe** from the
   [latest release](https://github.com/bradjrenshaw/guide-cat/releases/latest). It runs from
   anywhere; there is nothing to set up.
2. Quit Exploding Kittens 2 if it is running.
3. Run the installer. Windows SmartScreen may warn about an unrecognised app the first time:
   choose "More info", then "Run anyway".
4. The installer finds your Steam copy of the game and shows its folder. If it can't find the
   game, use the Browse button to pick the folder that contains `ExplodingKittens.exe`.
5. Press **Install**. It shows the release notes, asks you to confirm, and installs.
6. Press **Launch game**, or start the game from Steam as usual.

Run the same installer again whenever you like: it tells you when a newer version of Guide Cat is
out and offers **Update**, and **Uninstall** removes the mod and its mod loader and leaves the
game as it was. The installer also keeps itself up to date.

Guide Cat itself also tells you: each time the game starts it checks GitHub for a newer release and,
when there is one, says "An update is available" with the version number. Nothing about you is
sent with that check.

### By hand

Only do this if you can't use the installer. You will have to repeat it for every update.

1. Quit Exploding Kittens 2.
2. Download **GuideCat.zip** from the
   [latest release](https://github.com/bradjrenshaw/guide-cat/releases/latest).
3. Open your game folder, the one that contains `ExplodingKittens.exe`. In Steam: right-click
   Exploding Kittens 2 in your library, then Manage, then Browse local files.
4. The zip holds one folder named `game`. Copy everything **inside** `game` into your game folder,
   so that `winhttp.dll`, `doorstop_config.ini`, `.doorstop_version` and the `dotnet` and `BepInEx`
   folders sit next to `ExplodingKittens.exe`. Let Windows merge folders and replace files if it
   asks.
5. Start the game.

Two differences from the installer:

- The mod loader opens a console window next to the game. To turn it off, start the game once,
  quit, open `BepInEx\config\BepInEx.cfg` in your game folder, and under `[Logging.Console]`
  change `Enabled = true` to `Enabled = false`.
- To uninstall, delete `winhttp.dll`, `doorstop_config.ini`, `.doorstop_version` and the `dotnet`
  and `BepInEx` folders from your game folder.

### The first start

The first time you start the game after installing, and again after each game update, the mod
loader prepares the game before anything appears. This can take a minute or two, with no sound,
and it needs an internet connection. When the game is ready you hear **"Guide Cat version 1.0.2
loaded. Press F1 for help."** (with the version you installed). Later starts are as fast as usual.

## Keys

**Press F1 on any screen** for the keys that work there. This list covers the basics.

### Everywhere

| Key | What it does |
|---|---|
| F1 | Open or close help for the current screen |
| Up arrow, Down arrow | Previous or next item |
| Left arrow, Right arrow | Previous or next item in a row, or lower or raise a value |
| Tab, Shift+Tab | Next or previous group of controls |
| Home, End | First or last item |
| Letters | Jump to an item by its name |
| Enter | Activate the focused item |
| Space or F2 | Read more about the focused item |
| Semicolon | Describe how the focused item looks |
| Shift+Semicolon | Describe how the screen looks |
| Escape | Back or close |
| Control | Stop speech |
| Control+I | Answer a game invite |
| Control+Shift+A | Turn the mod's keyboard control off or on |

### At the table

Tab moves between your hand, the table, the actions and, when the game asks you something, its
prompt.

| Key | What it does |
|---|---|
| Up arrow, Down arrow | Move through your hand |
| Enter | Play the focused card |
| Space | Select or unselect the focused card for a combo; select each card, then press Enter |
| F2 | Read the focused card's full rules |
| D | Draw a card |
| **N** | **Play Nope** |
| S | Read the table status |
| P | Read the players |
| I | Open deck info |
| H | Read the game's hint |
| T | Read the timers |
| E | Open or close reactions |
| Escape | Open the game's settings, where you can also leave the game |

### Nope: press N, and press it fast

When another player plays a card, the game gives everyone only **a few seconds** to Nope it, and
then the chance is gone. Guide Cat tells you what was played. If you want to stop it, **press N
straight away**:

- N plays a Nope from anywhere on the table. Don't go looking for the card in your hand first;
  there isn't time.
- Decide while the announcement is still being spoken. You don't have to let it finish.
- If you hear "You can't Nope right now", the window has already closed, or you have no Nope
  card.
- T reads how many seconds the Nope window has left.

### In chat

In the message field, Enter sends the message, Tab or Shift+Tab leaves the field, and Escape stops
typing.

## Languages

Guide Cat follows the language the game is set to: English, German, French, Italian or Spanish.
The game's own text (card names, rules, menus) is the game's translation. Guide Cat's own wording in
German, French, Italian and Spanish was machine translated and has not been checked by fluent
speakers yet, so corrections are very welcome. Each language has two files in
`assets/locale/<language>`: `ui.json` for what the mod says, and `art.json` for the descriptions of
the pictures. `python tools/check_locales.py` checks changed files against the English ones.

## The shop

You can browse the shop (packs, the bundle and the Explosive Expansions Pass) and read what each
one includes. You can't buy from inside the game: its Buy buttons open the Steam overlay, which
screen readers can't read, so Guide Cat tells you so instead of opening it. Buy the game's DLC
from the Steam website or the Steam client.

## Problems and feedback

Please report bugs and suggestions on the
[issues page](https://github.com/bradjrenshaw/guide-cat/issues). If the mod doesn't speak at all,
attach `BepInEx\LogOutput.log` from your game folder.

## Building from source

For developers. You need the .NET SDK, and the game with BepInEx 6 (IL2CPP, bleeding edge build
793) installed and started once so its interop assemblies exist.

```
git clone --recurse-submodules https://github.com/bradjrenshaw/guide-cat
dotnet build host/GuideCat.csproj            # the plugin; game closed
dotnet build module/GuideCat.Module.csproj   # every feature; hot-reloads into a running game
```

Debug builds deploy into the game's `BepInEx\plugins\GuideCat` folder. `python scripts/release.py`
builds a release: the zip, the installer and the Loadstone release manifest.

## Credits

Guide Cat is by Bradley Renshaw. It uses [BepInEx](https://github.com/BepInEx/BepInEx) to load
into the game, [Prism](https://github.com/ethindp/prism) and
[Loadstar](https://github.com/bradjrenshaw/loadstar) for speech, and
[Loadstone](https://github.com/bradjrenshaw/loadstone) for its installer. See
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) for their licenses.

Huge thanks as always to all of my Patreon supporters

* Ahmad Abukhdair
* alex19EP
* Chris Shaw
* Garrett Burgess
* Haru
* JohnDoe
* Minionslayer
* Nancy Feldman
* rashad naqeeb
* Todd Shaughnessy

Guide Cat is a fan-made mod. It is not affiliated with or endorsed by Exploding Kittens or
Marmalade Game Studio.


