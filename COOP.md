# Co-op for Underworld Revisited (fork notes)

Shared-level co-op: two players in the same dungeon level. Work in progress on the `coop` branch of a fork
of [PQMarine/UnderworldRevisited](https://github.com/PQMarine/UnderworldRevisited).

## State: spike 1

What works so far: a host and a client connect over TCP, each draws the other as a creature picture standing
where that player stands, and they chat. Nothing else is shared yet - creatures, doors and items are
per-machine.

Everything lives in `Assets/UWCoop/` and starts only from the command line, so the game without the switches
behaves as before.

| Switch | |
|---|---|
| `-coop-host [port]` | listen (default 7777) |
| `-coop-join host[:port]` | connect |
| `-coop-name NAME` | the name the other player sees |
| `-coop-chatkey KEY` | key that opens the chat line (default Y); Enter sends, Esc cancels |
| `-coop-nohud` | no status text in the corner |
| `-coop-autostart` | test: leave the main menu with a ready-made character |
| `-coop-say TEXT` | test: send one chat line once both players are in |
| `-coop-tele DX,DY` | test: teleport near the other player (tile offset, tries nearer spots until the two have a clear line) |
| `-coop-face` | test: turn to look at the other player once they stand still |
| `-coop-shot PATH [-coop-shot-delay S]` | test: save a screenshot of the game's own picture |
| `-coop-quit SECONDS` | test: quit after that long |

Two copies on one PC: build the player, copy it to two folders, start each with `-portable` (own settings and
saves) - `tools/run_pair.ps1` in the project folder beside this repo does that.

### Verified (spike 1, 2026-11-23/24)

Two copies on one PC, unattended: both skip the intro, create a character, enter level 1, join over
localhost, exchange chat (shown in the game's own message scroll), the client teleports two tiles away and
both look at each other: each screenshot shows the other player as a "fighter" creature picture standing
on the floor two tiles ahead (dim in the dark, like any creature there).

Lessons that cost a run each - keep them in mind for the next steps:

- **Anything made after the level was built must be announced to the render path**
  (`UWRenderPathHost.OnObjectSpawned`), or the Palette mode never draws it (it draws only what it has
  swapped to palette materials). Parent runtime pictures under the level object.
- **Turn the view by rotating the player's transform only.** The movement code adds each step's change
  of the transform's yaw to its own state; setting `Motion.CameraYaw` as well turns twice.
- **"A level is loaded" does not mean "playing":** the world is built behind the logos and menus. In-game
  = level + character + no intro playing + no main menu + no character creation.
- **A peer that sends no poses is not standing anywhere:** poses expire after 1.5 s.
- `ScreenCapture.CaptureScreenshot` captures only the game's own picture - the way to look at a run
  nobody watches.

## Design

- **Shared level first.** A message about the world carries its level, so players on different levels can be
  told apart later; for now the other player is simply not drawn when the levels differ.
- **Host-authoritative** is the plan for everything beyond poses: the host runs the real simulation, the
  client sends its pose and requests and receives snapshots and object events (`UWWorldEdit` is the funnel
  for object-list changes). The creature brain stays untouched; "the player" (object 1) is resolved per
  creature to a real player by the host.
- **Transport** is a thin TCP layer (`CoopNet`) with a length-prefixed binary protocol (`CoopProtocol`),
  engine-free; it can be replaced by UDP behind the same calls.

## Touch points in the port

Keep this list short and exact, so upstream merges stay cheap.

1. `Assets/UWScripts/UWTextEntryState.cs`: two lines - the chat line holds the game keys like a text field
   (`UWCoop.CoopSession.IsTypingChat` as a `KitField` typing source).
2. Reflection, no file touched: the avatar reads the level loader's two private billboard materials
   (`CoopAvatar`), and the test auto-start drives the character creation screen's private steps
   (`CoopSession.fAutoStart`). A public getter and a public "start with this character" would replace both.
