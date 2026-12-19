# Ultima Underworld: Britannia Allies (UW Allies)

Co-op for Underworld Revisited, version 1.0, by prwockle (fork notes).

Shared-level co-op: two players in the same dungeon level, the host running the world. Work in progress on the
`coop` branch of a fork of [PQMarine/UnderworldRevisited](https://github.com/PQMarine/UnderworldRevisited), merged up
to upstream release v0.31.2. Co-op is built out for Ultima Underworld I and, with a few gaps, Ultima Underworld II (see
"Ultima Underworld II"). Everything in "State" below is about the first game unless that section says so.

## State

Works, each checked by an unattended two-window run on one PC (see "Testing"):

| | |
|---|---|
| Link | TCP, host + client, either may start first, auto-reconnect |
| Other player | drawn as a human creature picture where they stand: a man (object 0x7F "adventurer") or a woman (0x5D "fighter") by the other character's sex, or the look that player chose (see "Appearance"); faces the way their view points (seen from the side, back or front as you walk round them) and shows the walking pictures while they move; their footsteps sound where they walk (the game's two step sounds in turn, as loud as the original's attenuation leaves them at that distance) |
| Appearance | L opens a screen on the character creation's book where each player chooses how the other sees them: any creature with walking pictures, four colour fields and a size (see "Appearance") |
| Race | the character creation asks for it after the sex: Human, Dwarf (the mountain folk: the first game's mountainmen: strength +3, dexterity -2, intelligence -1, the mountainman's figure and face, a lower eye; in the second game ported from the first game's files; see "Mountain folk"), Goblin or Trilkhai (a warning to answer Yes or No first; see "Goblins and Trilkhai") |
| Portrait | any face of the game as the player's own (first game 65, second game 103: the creation's ten, the named characters', the creature kinds'), chosen in a scrollable grid from the character creation's Portrait button or the appearance screen's; drawn where the game draws the player's face (the conversations) and in the other player's party panel (see "Appearance") |
| Chat | Y opens a line, Enter sends; lines go into the game's message scroll |
| Swings | the other player's swing (slash, bash, stab), arrow or bolt and spell is drawn on their figure: the creature art's attack frames in the first game, the NPC attack and cast sequences in the second (see "Attack animation and voice") |
| Voice | proximity voice chat over the same connection: the microphone (key V, or `-coop-voice`; `-coop-voice-ptt` for push-to-talk on B) is Opus-coded, and the other player hears it from where their figure stands, quieter with distance, dulled by walls, with a dungeon echo (see "Attack animation and voice") |
| Creatures | host runs every brain; client has none and mirrors the host's records (30 B each, delta, 10 Hz) |
| Creature death | puppet removed on the client; remains and loot arrive as world objects |
| World objects | items, corpses, drops, doors changing kind: host's tile lists mirrored by diff (5 Hz); a feed that starts over also names what has gone since the world was sent (`CoopWorld.Baseline`), and a failed `world check` logs the things it differs in |
| Doors | opening swaps the object id (0x140-0x147 closed, 0x148-0x14F open) in place; the host sends how its leaves stand, the client sends what its own game does to a door and the host moves the same leaf (`CoopDoors`; checked both ways) |
| Levers, switches, locks, terrain, puzzle flags | each side sends what its own game changes in place: tiles (a lever's platform, a trigger's bridge), switch and lever positions, locks, quest flags and game variables; the other applies them, with the floor taking what stands on it along (`CoopState`) |
| Client's pickups, drops, throws, swapped doors | the client's game removes/places objects through `UWWorldEdit`; `CoopWorld` forwards both (`Taken`, `Placed`) to the host, which does the same; the host's feed brings the host's copy back and the client's own copy is dropped |
| Creature targets | each creature picks the nearer player; sees the client's player through his pose |
| Client's blows | a blow on a creature, a door or another thing of the world (a barrel) lands on the host (two redirects in `UWWorld`); what it does comes back with the world sync |
| Creature melee on the client's player | when a creature after the client's player swings and he is within reach (10 eighths, within 75 degrees of its facing), the blow is handed to the client, which resolves it with its own character (checked with real blows of a giant spider) |
| Creature missiles on the client's player | handed to the client, which launches them from its copy (seen in a run) |
| Experience | a creature killed by either player's hand gives both characters its kill experience (the host tells the client, which awards it with its own vitals); `-coop-xp killer` gives it only to whoever struck the blow |
| Party panel | as DFU Allies' status boxes, top left in the view, one box per other player (`CoopPartyPanel`): their character's face from HEADS.GR at a third of its own size, under it health and mana bars in the flasks' colours (health green while poisoned, as the flask turns), beside it the picture of what their weapon hand holds, lit while they fight and dim otherwise (nothing for bare hands), then a word of state (down, away, on level N, talking, poisoned). No names in the boxes: with the pointer on a face, a card hangs at the pointer until it leaves the face, with the name, class and level, health and mana in numbers and what is in hand. Hidden while a window of the port's menu bar is open. In the modern interface it is a part of the port's layout ("Party" in the layout editor, Customize): moved and sized 50 to 200 % like the port's own parts, kept with the own layout; while the editor is open and nobody else is here a sample box shows. The face pulses red while they are down and turns grey while they are away (menu, loading). All from the pose; hidden while the map or a conversation covers the view. The chat, look and call keys are named under it for the first minute |
| Text on screen | all co-op text (status, chat line, notices) is drawn in the game's own font, font5x6p, through the game's text pictures (`CoopHud` over `UWTextTextures`, on a classic 320x200 canvas); no engine font. Chat lines go into the game's message scroll |
| Death and revival | with the other player alive, a player whose hit points reach zero goes **down** instead of dying: no input, 0 hit points, drawn lying (the creature's death pictures) in the other window, 60 s on the clock. The other player stands within 2.5 tiles and holds R for 3 s: the downed player is up with half their hit points. When the time runs out, the other is down or dead too, or the other is gone for 3 s, the game's own death follows (the silver tree, or the end). With `-coop-downed forever` a downed player waits for help as long as it takes (DFU Allies' Permadeath NO), as long as the other player is there and up. With the host's rule `-coop-respawn` (DFU Allies' Permadeath RESPAWN) the time running out, or the other gone, wakes the player again instead, at the price of the game's own coming back from death (the silver tree, the second game's blackrock gem): hit points and mana as after it, the spells ended, the poison cured, an eighth of the experience lost (the second game: a ninth); beside the other player when they stand up on the same level ("You wake again beside Host."). The other being down too is then no death, both wait out the time, and no vote on the co-op save is asked (`CoopDowned`). Creatures ignore a downed player |
| Level changes | one level is shared, and **nobody changes level without the other** (per user 2026-12-19: the world is fed for one level at a time, so a player left behind would play alone in a world nothing is fed to). A change the player makes on purpose (a teleport trap's stairs or pit, Gate Travel, the second game's traps and spells) is held at the moment it would happen (`UWCoopHooks.LevelChangeGate`, `CoopLevelGate`): the other player is asked with the question box ("Prw wants to go to another level." Go / Not yet; Enter or Esc, or a click). Their yes lets it happen and the other follows after 1 s to the mover's tile; their no, a busy answer (a question or a screen open, talking, down), or no answer in 30 s leaves **both** where they are, and the one who asked reads why ("Prw is not ready to go yet. You stay."). The held change is dropped when the one who asked has walked more than 2 squares away; a trap that fires again within 4 s of a refusal is not asked about again. When both ask at once the host's wish goes first. Not asked, because nobody can refuse them: a death and what follows it (the jail, the blackrock gem's wake-up), the Void, a conversation's teleport, a loaded game, a client's first meeting with the host (it goes to where the host is). Nor when the other player is not here to ask (not connected, not in the host's world yet, on another level already). The creature and world feeds restart on the new level; the client drops creatures the host's check list lacks after two checks |
| Inventories and vitals | stay on each player's own machine (each runs a full game of its own character); the host needs only the pose (position, facing, hit points, weapon drawn, sex) |
| Map notes | one set for both: what either writes or erases appears on the other's map, also while it is open (`CoopNotes`). Explored map areas stay each player's own (seeing a tile first gives exploration experience); a joining player starts with the host's map |
| Things in flight | each machine sends where its thrown objects, arrows, spell bolts and creature missiles are (20 a second); the other draws them with the game's projectile pictures, which hit and leave nothing. The object that comes to rest arrives by the world sync (`CoopFlights`) |
| Object numbers | the game numbers new objects in the level's slots, where carried things live too; when a new object of the host's takes the number of something the client carries, the carried thing moves to a free one; the client's copies of what it just put down go before the host's feed is applied, and the host's objects keep the host's numbers even while something of the client's (an impact's puff) holds one (`CoopWorld`) |
| Sleeping (party rest) | as DFU Allies' shared rest: when a player chooses to sleep (the sleep key, the bedroll, a bed) while the other is in the dungeon, the other is asked first: a box in the middle of their view, "Host wants to sleep." with **Sleep** (Enter or a click) and **Not yet** (Esc or a click); the asker sees "Waiting for Guest...". Nobody's time passes without their yes. A player who could not sleep (water, lava, the Void, hostile creatures near, talking, down) answers at once and the asker is told why; no answer in 30 s counts as not yet. Agreed, the night is both players': the host's night runs first, with the world's part of it (doors that shut, far junk tidied, the creatures' hours, the respawn, the ambush); the client's night then takes the host's hours, whether it was interrupted, its dream (both see the same dream, and the dream bits end the same) and the host's clock. Each gets their own recovery, by their own hunger, bedroll and fatigue (`CoopRest`, `UWCoopNight`). Nights of one - passing out drunk, a sleep trap, the other not in the dungeon - stay each player's own, and a client's never runs the world's part: the host's world is the host's |
| Creatures made while playing | a creature the host's game makes (the night's respawn, a create trap, a summons) is made on the client too, at the same number, from the host's record (`CoopCreatures`) |
| Conversations | each player talks on their own machine, to their own copy of the creature. When the talk ends, the other machine gets what it changed: the conversation's memory, what it wrote into the creature (attitude, goal, talked-to, hit points, home, ally) and what the creature carries after a trade; the quest flags and variables go with the world state just before (`CoopTalk`). Creatures leave a player in a conversation alone |
| Other player on the map | as DFU Allies' Detect Ally: while the map is open on the level the other player stands on, the game's own mark for the player (BUTTONS.GR 0x3F: the first game's small dagger, the second's arrow) stands on their square, in silver where this player's is gold, with their name over it as the game writes its map notes (in capitals, the small font, the notes' ink); it follows them while the map is open and is not drawn when the page shows another level (`CoopMapMark`) |
| Calling out | as DFU Allies' whistle: the full stop (`-coop-callkey`) calls the other player, who hears the intro's chime (SOUNDS.DAT 17) and reads in the message scroll where it came from: "Host calls out from the north-east, 12 squares away.", "... right beside you.", "... from a level above."/"below", or in the second game "... from another world." The caller reads "You call out to Guest." Nobody is moved; one call every two seconds at most (`CoopCall`). On the same level the caller's name and distance ("Host, 12 squares") also stand in the 3D view for six seconds, over their head through the walls, or at the view's left or right edge with an arrow while they stand behind or beside the listener (`CoopFlare`, the game's font) |
| Going to the other player | as DFU Allies' Teleport to Ally: `/goto` typed in the chat line takes this player to the other one's side on the level, by the game's own teleport (which finds a square with room next to theirs). Not while down; on another level the level follow brings the players together anyway. Any other line starting with a slash lists the commands and is not sent |
| Calling the other player over | as DFU Allies' Teleport Ally ("calls a friend to you, if they agree"): `/bring` in the chat line asks the other player with the question box, "Host calls you to their side." with **Go** (Enter or a click) and **Stay** (Esc or a click); their yes takes them to this player's side the way their own `/goto` would. A player who cannot answer (down, talking, another question open) answers at once; no answer in 30 s counts as staying (`CoopBring`) |
| Co-op save | as DFU Allies' co-op save: when the host saves into a slot (the game's own save), the client is asked "Host saved the game in slot 2. Save yours there too?" with **Save** and **Not now**; its yes saves the client's game into its own slot of that number under the host's description, so both go on later by loading that slot (the host first, then the client, who joins). Asked rather than done, as the client's slot may hold a save of its own; the host is told what the client did (`CoopSave`) |
| Vanity camera | as DFU Allies' look-around: Backslash (`-coop-vanitykey`) glides the view out in front of the player, turned back to them, who sees themselves as the other player does (their look, walking and swinging). The mouse (or right stick) moves it round them in either control scheme; they keep facing the same way, can still walk, and the turn keys turn them with the camera. Walls, floors, the ceiling and shut doors pull it in. The same key glides it home; so do a conversation, the map and a trap's or spell's own view. Only the picture moves (a camera of its own, `CoopVanity`): aiming, creatures and walking go by the body as ever. While it is out no hand is on screen and the pointer does not look at or use things; attacking still works. Co-op launches only |
| Invisible players | a player under the Invisibility spell (the stealth bonus's invisibility bit) is drawn for the other as the game draws its ghosts: the figure's light colours go to the game's brightening see-through slot and its dark ones to the darkening one (measured on XFER.DAT's tables), so a pale shimmer with a dark edge shows where they stand (`CoopLook.Ghost`); the party panel says "invisible". Creatures already lose them through the pose's visibility |
| Arrests | in the second game, a player thrown in the castle's jail tells the other ("Guest has been thrown in the castle's jail."); a client's arrest also calms the host's guards |
| Solid players | as DFU Allies: the players bump into each other. The other player is a body in the game's own collision scans for this machine's steps and its creatures' (the adventurer's size from the object table), so neither walks through them and the game's own sliding along a body does the rest; the host's creatures cannot walk through the client either, and peaceful ones pass them where the game lets them pass the player. Blows, missiles, doors and the fit tests never meet that body. Two who stand inside each other (a `/goto`, a teleport onto one spot, a late pose) pass until they are apart; a downed player is stepped over. `-coop-nosolid` turns it off (`CoopSolid`) |
| Following the leader | as DFU Allies' Follow the leader, the client's choice: `-coop-follow yes` answers the host's questions (party rest, a call to their side, the co-op save) with yes by itself after a moment on screen; `-coop-follow glued` also pulls the client to the host's side, by the game's own teleport as `/goto`, whenever it strays farther than the tether on one level (`-coop-tether`, default 8 squares; not while down, talking or asked something). The level follow already takes a client to the host's level (`CoopFollow`) |
| The whole party down | as DFU Allies' "if nobody can revive, the party votes whether to go back to the last co-op save": once both have saved into one slot together (the co-op save), a player who goes down while the other is down already goes down too instead of dying, and the host is asked "You are both down. Go back to the co-op save in slot 2?" with **Go back** and **Die**. Going back loads each player's own save in that slot (the client first, the host a moment later; the client then fetches the host's world as after any load); dying is the game's own death for both, as it is without a co-op save. No answer in 30 s counts as dying (`CoopWipe`) |
| Co-op rules | as DFU Allies' CO-OP RULES dials, the host's choice: `-coop-damage-dealt X` makes the players' blows on creatures do X times the damage, `-coop-damage-taken X` the players take X times the damage (0.1 to 10; 1 is the original); `-coop-respawn` lets the downed wake again (see Death and revival). The host sends them after every greeting and the client plays by them (it is told in the message scroll). A player's blow is scaled where the game routes every blow, a client's before it goes to the host; damage to a player in the game's damage pipeline after the armour and the halving, so falls, traps and lava count too; a hit never rounds away to nothing (`CoopRules`) |
| No pause in menus | as DFU Allies: with two players in one world, a screen inside the game - the options, a page of the message scroll, a prompt, the map, the menu - no longer stops the world (it stopped the host's creatures for both); a conversation, a death and the screens outside the world still do. Alone, everything stops as in the original (`UWGameClock`) |
| Inspecting the other player | as DFU Allies' other-player paperdoll: the comma key (`-coop-inspectkey`), or `/inspect` in the chat line, asks the other player's game for their gear. It answers with a picture of their figure with the armour on it, put together on their machine from their own paperdoll's pieces (so it shows the body and look they chose), and a line for the weapon, shield and each piece they wear, by name; a card over the view shows them in the game's font (`CoopInspect`, `CoopInspectBox`); Esc, Enter, Space or a click closes it. The reply goes in pieces of 3500 bytes (`Msg.Inspect`, protocol 27). Nothing is asked of the other player first. |
| Heal Other | as DFU Allies' co-op spell: a healing spell cast with the runes (not a potion's or a wand's) while the other player stands right in front - within two squares, in the middle of the view - heals them instead of the caster. The game rolls the heal as ever; the caster reads "You heal Guest.", the other "Host heals you." Not to a player who is down: that takes a revival (`CoopHealOther`) |

Not done yet: traps that use themselves up (the change to the trap itself stays on the machine that set it off, so the
other player may set it off again), changes inside a container the client carries, creatures made by the client's own
game (a trap the client sets off: dropped again, as the world is the host's), area and summon spells aimed at the
client's player. Sleeping: the night's ambush comes upon the host's camp only (a creature near the client alone does
not come), and a client's night of its own has no ambush. The game clock runs on each machine between nights (a shared
night sets the client's to the host's).
In a conversation: the host's creature goes on with its business while the second player talks to it, two players
talking to one creature at once both send their result (the last to end wins), and containers the creature is given
in a trade arrive without what is inside them.

## Saving and joining

The world is the **host's**; each character belongs to its player.

- A client that is in the dungeon but not yet in the host's world asks for it. The host saves its game into a temporary
  folder (never a save slot) and sends `LEV.ARK`, `PLAYER.DAT` and `BGLOBALS.DAT`. The client saves its own game into a
  temporary folder, takes the host's `LEV.ARK` and `BGLOBALS.DAT`, copies the host's place, quest flags, variables,
  story bits, difficulty, alarm and clock into its own `PLAYER.DAT` (character and inventory stay), and has the game
  restore that (`CoopJoin`).
- The second game the same way: the host also sends `SCD.ARK` (the characters' schedules), and the client takes from
  the host's record the place, moonstones, quests, quest bytes, variables, the dream's way back, difficulty, the game
  clock, the sixteen X clocks and the Armageddon and Void bits (`CoopJoin.WorldBytesUw2`).
- When either player loads or starts another game, the client fetches the host's world again.
- Saving: each player uses the game's own save. When the host saves into a slot, the client is asked to save into its own
  slot of that number too (see "Co-op save" above). To go on later, the host loads its save, the client loads its own
  (or any character) and joins.
- Until the client is in the host's world, the feeds, level follow, creature targets, experience and downed state treat
  it as not there.
- Two copies on one PC share the game's four save slots: `-coop-saves FOLDER` gives a copy its own.

## Appearance

As DFU Allies' appearance menu: L (`-coop-lookkey`) opens the screen, drawn on the character creation's own book, buttons
and font (`CoopLookScreen`). The left page shows the figure as the other player will see it, walking and turning, the
colours of its parts and its size; the right page asks:

- **Figure**: the usual figure, or a creature with standing and walking pictures from every side, fourteen a page - of
  both games since 2026-12-08 (`CoopOtherGame`, below), the running game's first. What a race may take (per user: "See
  attached for examples of sprite options & portrait options to hide from the human race ... For Dwarf, only show the
  dwarf sprites and portraits we've added"): a human the people of both games (the race of each game's usual man and
  woman) but the mountainmen; the mountain folk the first game's two mountainmen only. What is hidden from the race is
  logged when the screen opens. Kinds with the same name are numbered (Fighter 2, Human 3); a name too wide for the
  button is written in the message font. A figure chosen shows on the left page at once and the list stays until
  **Done** (per user: "make it so the figure list doesn't go away ... until you're 'Done' so you can
  click-click-click through the figures more easily").
- **Colors** (per user 2026-12-10: "put the color buttons in looks behind a menu opened with a "Colors" button ... a
  wider range of editable colors + hue/sat/brightness sliders instead of flat color choices"): the figure's own parts -
  skin, hair, armor, top, sleeves, legs, boots, trim, as it has them and under its own names (a dwarf's beard, a robe, a
  staff, the Trilkhai's fur and ruff) - and each part's page has three sliders: **Hue** (every 5 degrees; as drawn until
  moved), **Saturation** and **Brightness** (20 steps down to none, 20 up to double and treble). The bars show what the
  part would be at every place. **Reset** puts the part back as drawn, **Reset all** (on the list) every part. The
  pointer drags a knob; the arrows move between the sliders and set them. The preview follows as the slider moves.
- **Size**: short, average or tall (0.85, 1, 1.15 since 2026-12-08; 0.9 and 1.1 were hard to see): the figure and the
  view (see "The view" below).
- **Portrait**: the portrait grid (`CoopPortraitGrid`, per user 2026-12-08): every distinct face of both games, the
  running game's first - HEADS.GR's ten (the creation's), CHARHEAD.GR's named characters, the creature kinds'
  (GENHEAD.GR; the second game's GHED.GR) - a picture met before or of one colour left out. A human sees every face but
  the other races', the dead and the spirits, the beasts and Lord British (`CoopPortraits`' hidden lists: the second
  game's from the user's examples, the first game's chosen alike from whom each named face talks for); the mountain folk
  see their own only (the first game's mountainmen: GENHEAD's two and the named ones of its second level, Goldthirst
  among them - four pictures once the repeats are left out). A face that repeats a hidden one elsewhere in its file is
  hidden too (the second game's CHARHEAD keeps its first goblin as an empty entry and the same picture again at 1). Faces of the
  second game's size (64x70) four a row in the creation's frame stretched by its edges, two rows in sight; the first
  game's 34x34 doubled beside them (in the second game the first game's faces are doubled into 64x70 as read). A bar at the
  right; the wheel, the bar, the arrows and Page Up/Down move it, a click or Enter chooses, **Usual** goes back to the
  body's face, **Back** or Escape changes nothing. The character creation has the same grid behind a **Portrait** button
  beside its five faces (which still choose the body), **Body** and **Done** under it (per user: "there's no button to
  click that confirms"; Done goes on with the lit face, as a click on it does); the face chosen there stands above the
  button and is kept with the character's look when Yes makes the character (`CoopCreationPortrait`). The creation's
  own five faces are hidden (per user: "Those default portraits no longer serve any purpose"): Portrait, Body and Done
  stand in their column, and Done chooses the face of the five whose body is chosen (else the chosen face where it is
  one of the five, else the first), its body on the left page from the portrait page on. Under Body stands **Looks** (per
  user 2026-12-10: "Can we add the "looks" menu to the chargen screen as well? So they can spawn with the figure they
  want"): this screen without Portrait and Body, which the creation has itself (and without Figure for the mountain
  folk, whose figure Body chooses). What is chosen there is kept with the character at Yes.
- **Body**: the paperdoll's body (`CoopBodies`, per user 2026-12-08: "a body button that lets you pick from all the
  paperdoll options"): the ten of BODIES.GR, either sex, the other game's ten (freed from its page by its own game's
  rule and drawn where this game's body of the same number stands, pixel for pixel - both games' bodies are 36x69 in
  one pose - with this game's armour of its sex over it), or **the figure** - the look's figure standing and facing the
  viewer, at the creature picture's own size with its feet at the body's, in the look's colours; **Usual** is the save's
  own body (the mountain folk's usual one is the figure, the mountainman, per user "add the dwarf face-forward sprite as
  the default paperdoll for the dwarf"). The armour's pictures follow the body's sex; none is drawn over the figure (they
  are cut for the human body and would hang in the air round it) - what is worn stays worn, and clicks off the paperdoll
  where it would be drawn. **Beside a figure** (per user 2026-12-10: "can we just show a scaled down version of the sprite
  of the object to the left of the approximate spot where that armor would sit?") the helmet, chest, gloves, leggings and
  boots stand as their own pictures (OBJECTS.GR) at half size left of the figure at the head, chest, hands, legs and feet,
  never over it nor over what the ring, hand and shoulder slots there hold (`CoopBodies.Worn`, measured against the
  figure's outline and the pictures' visible parts; a piece moves up or down past a slot's thing; at most 10 pixels left
  of the body's place); a
  click or drag on one is one on its place (`WornAt`). All four paperdolls draw it (both games, classic and modern) and the creation's left page,
  which shows a chosen body from the portrait page on. The mountain folk choose between their two figures and nothing
  else (per user 2026-12-10), which chooses the figure itself; their paperdoll is always the figure, so the appearance
  screen offers them Figure and no Body.
- **Done** (or L) keeps it, **Cancel** (or Escape on the first page) does not.

The portrait and the body go with the look (`CoopLook.PortraitSet`/`PortraitIndex`, protocol 20; `CoopLook.Body`,
protocol 21; the other game's figures (`CoopLook.OtherGame`, 0x100 over the id), faces (sets 5-7) and bodies (12-21),
protocol 22; a look kept before reads as the body's face and the usual body): the game draws the portrait where it draws
the player's own face, the conversation of both games (`UWConversationLayout.ChosenPortraitType`/`Index` for its own
files; the other game's through `CoopForeignPortrait`, in the first game at half size), and the other player's party
panel shows it.

**The other game** (`CoopOtherGame`, per user 2026-12-08: "UW1 has more Dwarf portraits than UW2 does - Can we make those
portraits available in UW2 as well? ... while we're bringing over content from UW1 to UW2, we're also recursively making
UW2 portait/menu/body content available in UW1"): the game not running is read whole beside it (its static data, no
world: `DataImport(UWGameData)`), found as the settings find that game (the GOG installation holds both). Its creatures
are drawn in this game's colours (each colour of its palette onto the nearest here, so lighting and the see-through
tables hold) and at their size against this game's man as against their own (`CoopOtherGame.Scale`); the first game's
through `CoopInitialiseForeign`, the second game's through `CoopInitialiseForeignUw2` (a record of their own, as the
second game draws them). Without its files nothing of it is offered.

**The view** (per user 2026-12-08: "make all human eye heights match the sprite (approx, no need to pixel-match) - same
for the dwarf"; and "I tried setting my look to a goblin sprite and going short and it didn't match the goblin's
eyeline OR adjust the height"): the game's view stands 43.75 units up (its eye, 0xA4 = 41, and the view's offset)
whoever plays: in the first game about 6 below its man's picture's eyes, in the second about level with them. Every
player's view now stands at about their figure's eyes
(`CoopEye`): 0.878 of the standing picture's height above its anchor (the first game's man has his eyes 39.5 of 45 rows
up; the mountainman, whose helmet's horns stand above his head, at the 33 of 40 rows measured), in the units the world draws that picture at, times the size - measured on the
picture the other player sees, again whenever the look changes, and logged (`[Coop] the view: ...`). The first game's
man comes out at 49.4 units (a raise of 5.6), the second game's (0x70, 64 rows at 3/4) at 42.1 (1.6 lower), the
mountainman at 41.25 (2.5 lower than the game's view; in the second
game, shrunk to its man, 35.5). Never lower than 8 units, never raised by
more than 24, and never through the ceiling (`UWCoopHooks.EyeRaise`, `UWPlayerTerrain`); the body that walks and
collides is the game's own.

**Back** (per user 2026-12-08: "Add a 'Back' button to the character generation screen. Currently, you hit Escape and it
goes all the way back to the start"): in co-op launches the creation keeps every page it turned
(`UWCharacterGeneration.GoBack`, a snapshot of its state a page), and a short Back button at the right page's foot and
Escape go one page back; Escape on the first page leaves as before.

## The creation's Done and Back

Per user 2026-12-10 ("have a done button to keep things consistent"; "a back button from the Male/Female screen"). In both games' creation a click or the
keys light an answer (its words in gold) and **Done**, at the right page's lower left, takes it; Enter does the same. The same Done confirms the name and the
portrait page and the race warning (Yes lit at first; Y and N still answer at once). The manual dealing keeps its own Done among its answers, whose plus and
minus act at once. **Back** at the lower right is on every page; on the first it goes to the main menu. Co-op launches only, as the rest of these pages.

## Quit, and tapping the videos away

Per user 2026-12-10, in every launch (co-op or not). The main menu of both games has **Quit** under its buttons, in the game's
font (the close button of the window is out of reach in fullscreen). A key or a click ends the title, the introduction and the
acknowledgements at once; the menu ignores clicks for 0.4 seconds after, so a tap too many presses nothing. The other
cutscenes (dreams, the ending, deaths) keep the original's rules.

## Goblins and Trilkhai

Per user 2026-12-08 ("NEW RACES: 1. Goblin ... 2. Trilkhai"); `CoopRaces`, `CoopRaceHands`. The race question has four answers; the goblin and the
Trilkhai first show a warning in the creation's own font in the right page's column - the user's words - with Yes and No under it
(`UWCharacterGeneration.Stage.RaceWarning`, drawn by `CoopCreationPortrait.ShowWarning`; Y/Enter and N/Escape answer too). No goes back to the race
question, Yes goes on. Everything else is the creation's as ever.

- **Goblins**: strength +3, dexterity +1, intelligence -6 on the class's base values, and +5 on the maximum vitality at the creation and at every level
  (`UWCoopHooks.MaxHealthBonus`). They wear no armour: the five armour places refuse (`UWCoopHooks.CannotEquip`, from `UWInventoryModel.Fits`). Their figures are
  the goblins of both games (the creatures named goblin, the running game's first, then the other game's), their faces the goblins' (first game GENHEAD and
  CHARHEAD, second game GHED and CHARHEAD, repeats met once; not the winged imps, the first game's GENHEAD 8-11 and the disc's face 212, per user 2026-12-10), their paperdoll the front of the goblin figure (no body to choose). Their first-person hands are the
  human's with the skin tones turned green of the same lightness (`CoopRaceHands`; the first game's pictures through the weapon palette, the second game's through
  its weapon colour map).
- **Trilkhai** (the second game's leopard people, "Trilkhun" in its object names; in the first game from the second game's files): no class and no skill
  questions (`CoopTrilkhai`; per user 2026-12-10). Their sheet comes from the second game's own Trilkhun (creature 0x57: dexterity 25, intelligence 10,
  attack 9, defence 14, claws 12 = Unarmed; it has no strength, 24 is chosen here). A new one has half of each (strength 12, dexterity 13, intelligence 5,
  attack 5, defence 7, unarmed 6) and gains an even share at every level, all of it at level 16; shrines add on top (the second game's trainers are people,
  whom a Trilkhai cannot ask). The screens show "Trilkhai" where the class stands. +4 vitality. They walk on all fours (the figure is the cat, so the eye is low, `CoopEye`), wear no armour and no weapon or shield in a hand, and
  the conversations refuse them ("Trilkhai can't talk to NPCs."; a creature that comes to talk is not let). They run 20 % faster (the original's 16-bit products
  keep the factor below 1.24) and jump 35 % harder (`UWCoopHooks.SpeedFactor`, `JumpFactor`). Their one weapon is the bite: a blow without a weapon with +4 on the
  fist's damage (`UnarmedBonus`), and no hand in the first-person view. The appearance screen leaves them only the colours and the size: no figure, face (the
  leopard's, GHED 0x15) or body (the cat's front) to choose. Their blow shows as three claw marks raking the view (`CoopSwipe`, drawn in the game's colours and pixel size; neither game
  has a claw picture).
- Both are in the look's race byte (`CoopLook.Race` 2 and 3; protocol 23); the others see them as the figure.

## The Japanese PlayStation disc

Per user 2026-12-08 ("How challenging would it be to extract the portrait art, paperdoll art, and music from the PS1 version ... on
install, the game can look for the presence of the PS1 ISO as a requirement"; "the disc images are in the folder"). The disc is the user's own
and is read where it lies; nothing of it is copied into the repository or the build, and nothing is offered without it.

**As a mod: the PSX Content Injector** (per user 2026-12-09, "turn all of the PSX content hooking into a mod ... a 'PSX Content Injector' mod that people
can download separately to use with their disc image with or without UWCoop"). The port's mod system is data only (no code mods, MOD-SUPPORT-PLAN 1), and
the disc's pictures and sounds may not be shipped, so the mod as published is a **shell plus a program**: `mod.json`, a readme and `Injector/psxinject`
(`Tools/PsxInject`, framework-dependent .NET 10; `tools\package_psx_injector.ps1` makes the zip, which holds no picture and no sound). The player runs the
program once with their own disc (`psxinject --disc PATH`, a few seconds) and it writes the mod's content on their machine:

    <Mods>/prwockle.psx-content-injector/   mod.json, README.md, injected.json
      Faces/000.png ... 101.png             34x34, the order of CoopPs1.Face (the creation's ten, then entries 138-229)
      Bodies/00.png ... 09.png              36x69, the background clear
      Music/uw1/NN.wav, s36, s39, cd2, cd3  and pieces.json (the level pieces 02-04 share the whole pool)

The mod is switched on and off in the port's Mods window like any other. UWCoop makes it by itself where it finds the disc (`-coop-ps1 PATH`, else the
`ps1` folder of the user folder; the pictures at once, the music with `-coop-ps1-music` or the chat command `/music psx`, in a background thread) and reads
the faces and bodies from it (`CoopPsx`, in place of the disc), so a player who has the mod needs no disc and none of UWCoop's command line. The same files
come from the same code either way (`CoopPsxInjector`, `CoopPs1`, `CoopPs1Music` compile engine-free into the tool beside a few shims). The music reaches
the game through a generic hook, `CoopModMusic` (below), which any mod's `Music/<game>/` may use; it is not PSX specific. Faces and bodies are offered by
UWCoop's character creation only (the port's own has no portrait list a mod could add to), so without UWCoop the mod brings the music. The mod's
files are generated, 175 MB of WAV: the player's own, not to be shared.

- **Finding it** (`CoopPs1`): `-coop-ps1 PATH` (a .cue, .bin or .iso, or a folder holding one), else the `ps1` folder beside the project and the `PS1`
  folder of the user folder. Track 1 is read as a raw MODE2/2352 or plain 2048 byte image, as an ISO 9660 volume; the file `AVATAR` on it is one archive of
  231 entries (a table of 32-bit offsets). Several images in the folder: the first with an `AVATAR` is used.
- **Faces and bodies** (made by `CoopPsxInjector` from `CoopPs1.Face`, `Body`; read by `CoopPsx.Face`, `Body`, `CoopPortraitGrid.SetPsx`, `CoopBodies`): the entries are Sony TIM pictures (4 or 8 bits, with a palette
  of 16 bit colours, bit 15 the transparency). The 102 faces are 34x34 and appear in the portrait grid after the others (the human, the mountain folk's and
  the goblins' lists have PlayStation entries too, so the goblin's face choice has the disc's goblins); the 10 bodies (36x69) in the body grid. Both games
  draw them (the second game doubles a face into its 64x70). Armour sheets are in the archive too (not used yet).
- **Music** (`CoopPs1Music.Render`, `-coop-ps1-music`, `/music`): not recorded but sequenced. Entry 0 is a VAB bank (53 programs, 137 tones), entry 1 its 63 ADPCM samples,
  entry 2 forty `pQES` sequences: the first 25 are sound effects, the others the pieces. The renderer plays them as the SPU would (sample rate from the
  note against the tone's centre, the SPU's own ADSR, tone, program and channel volumes and pans, pitch bend) with a small reverb in place of the SPU's,
  into 16-bit stereo WAV files in the mod's `Music/uw1/NN.wav`, once (5 s here; UWCoop in a background thread, log line "PSX Content Injector: music: N pieces"). The nine long sequences are the PC game's pieces arranged anew (pitch content 0.89-0.999 against the PC pieces, lengths within a second):
  25 -> 02, 26 -> 03, 27 -> 04, 28 -> 06, 29 -> 10, 30 -> 11, 31 -> 05, 32 -> 07, 33 -> 15. `UWAudioMixer.PlayPiece` asks `CoopModMusic.Find(piece)` before the
  port's recordings folder; where no mod has a version the port's music plays as ever. The first game only. Not heard by the author: the quality of the
  rendering is for the user's ear, and the match of the sequences 31 (to UW05) and 32 (to UW07) rests on length and the three combat loops only (their
  pitch content shows no match, the others' does).
  **Extras** (per user 2026-12-09, "Yes, add them"): the sequences 36 (a slow piece of one instrument, 61 s) and 39 (a full piece with a loop, 47 s)
  and the CD's audio tracks (`CoopPs1.AudioTracks`: the `.cue` beside the data track gives each track's file and where its sound begins, INDEX 01 after the
  three seconds' pause; track 2 runs 184 s, track 3 142 s, track 4 is silence and left out) are written as `s36.wav`, `s39.wav`, `cd2.wav`, `cd3.wav`. They have
  no PC namesake, so they join the level themes: whenever the game asks for a level's piece (themes 2-4, UW02-UW04, which the port picks at random when a piece
  ends) `CoopModMusic.Find` chooses at random among the files `pieces.json` lists for it (UW02-UW04 and the four extras), never the piece that played last. Not used:
  the sequences 34, 35, 37 and 38 (three to seven seconds: jingles). Log lines: "[Mods] music: UW02 plays FILE from prwockle.psx-content-injector" at each pick.
- **Music from mods** (`CoopModMusic`): a mod in force for the game (the Mods window's switch; a folder mod, not a zip) may hold `Music/<game>/` (`uw1`, `uw2`):
  files named by the game's piece number (`02.ogg`, `02.wav`), or a `pieces.json` mapping a piece number to a list of files (`{"02": ["a.wav", "b.wav"]}`; several files
  take their turns at random, never the same twice running). The later mod in the load order wins; the player's own recordings and the device come after.
- **`/music`** in the chat: `/music psx` makes the music from the disc if the mod lacks it (and says so when ready) and starts a level piece from it, `/music pc` leaves
  the mod's pieces out for this run (the mod stays as the Mods window has it, and its faces and bodies stay), `/music` alone says which is playing.

## Mountain folk

Per user 2026-12-08 ("Add Mountain-folk aka Dwarves as an option ... otherwise the same but with dwarf starting
appearance"; "port them from UW1 ... make sure their eyeline matches their sprite eyeline"); `CoopMountainFolk`. The
creation asks "Choose thy race:" after the sex, Human or Dwarf, in both games (only in co-op launches; "Mountain-folk" is
too wide for the book's answer buttons, which hold about ten letters); the race
goes with the look (`CoopLook.Race`). A mountain man or woman differs in three things:

- **Attributes**: what set the first game's mountainmen apart from its human fighters in its creature table
  (mountainman 0x54 against fighter 0x5D and adventurer 0x7F): dexterity 13 against 27, intelligence 15 against 20, a
  blow of 11-12 against 10. On the class's base values: strength +3, dexterity -2, intelligence -1 (the sum stays; the
  bonus points are dealt on top as ever, so vitality, which follows strength, comes out a little higher).
- **Looks**: the usual figure is the mountainman (0x54, red-bearded) and the usual face his (GENHEAD.GR 0x16, red beard under a gold horned helmet). The
  second game has neither: both come from the first game's files (the settings resolve the first game's folder, as
  extracted from its GOG image into `GameData/UW1`). The figure's colours go to the nearest of the second game's palette
  and it is drawn at the first game's 4:5 pixels, shrunk by 0.86 so it stands to the second game's man (0x70, 69 rows
  at 3/4) as it does to the first game's (48 rows at 5/4); the face is doubled into the second game's 64x70. The
  appearance screen can still dress them in any figure and face; Usual goes back to the mountainman's.
- **The eye**: the standing pictures (32x40 and 35x48, anchored 3 rows above their bottom) have their eyes 32.5 and
  39.5 rows above the feet; the picture the view is measured on, the first idle one facing the viewer, stands 40 rows
  to his helmet's horns, his eyes 33 up. The view stands at the figure's eyes as every player's does (see "The view" under "Appearance").
- **The paperdoll**: the mountainman standing, facing the viewer (see **Body** under "Appearance").

The colours (`CoopColours`) are laid over the figure's pictures pixel by pixel. Every figure a player can be has its
parts tagged on the shade ramps of its palette, and where one ramp draws two things (a woman's hair and her trousers)
the height above the feet tells them apart. A part keeps its drawn shading: the hue is set, saturation and brightness
scaled. The Remastered view shows the colour as set; the original view takes the nearest of the game's palette, so the
figure stays pixel art in the game's colours there. In pictures where a figure lies or bends (a death), parts that share
a ramp can trade colours. The second game draws much of its hair in the palette's black, which the hair rules take only
about the head; a black given a hue or more brightness is lifted (a plain scaling would leave it black). Its hooded and
mailed figures show no hair. The look is kept per character name in `coop-looks.txt` in the user folder and sent to the other
player when greeted and whenever it changes. Escape on the screen goes back a page; the screen counts as a screen menu
(as the character creation does), so the world, the game's keys and its own menu stay quiet under it. It closes when the
player goes down.

All code is in `Assets/UWCoop/` and starts only from the command line.

| Switch | |
|---|---|
| `-coop-host [port]` | listen (default 7777) |
| `-coop-join host[:port]` | connect |
| `-coop-name NAME` | name shown to the other player |
| `-coop-chatkey KEY` | opens the chat line (default Y) |
| `-coop-nohud` | no party panel, other-player map mark or status lines over the view (the Network window still shows the link) |
| `-coop-xp killer` | experience for a kill goes only to whoever struck the blow (default: both) |
| `-coop-saves FOLDER` | save slots of this copy's own (the second game's in a folder `UW2` inside) |
| `-coop-join-wait SECONDS` | client: time in the dungeon before it fetches the host's world (default 2) |
| `-coop-downed SECONDS` | how long a player stays down before really dying (default 60) |
| `-coop-respawn` | host's rule: a downed player nobody revives wakes again at the price of the game's own coming back from death, instead of dying |
| `-coop-damage-dealt X`, `-coop-damage-taken X` | host's rules: the players' blows on creatures do X times the damage, the players take X times the damage (0.1 to 10, default 1) |
| `-coop-follow no\|yes\|glued` | client: follow the leader - yes answers the host's questions by itself, glued also pulls this player to the host (default no) |
| `-coop-tether SQUARES` | with `-coop-follow glued`: how far the host may be before the pull (default 8) |
| `-coop-nosolid` | the players walk through each other |
| `-psx-music-off` | start with the PSX Content Injector's music left out (`/music psx` brings it back); works in single player too |
| `-coop-revivekey KEY` | the key held next to a downed player to revive them (default R) |
| `-coop-lookkey KEY` | opens the appearance screen (default L) |
| `-coop-vanitykey KEY` | the vanity camera (default Backslash) |
| `-coop-game uw1\|uw2` | switch this copy to that game at the start (both players must play the same one) |

Test switches (`CoopTest`): `-coop-autostart`, `-coop-female`, `-coop-say`, `-coop-tele DX,DY`, `-coop-face`,
`-coop-creature`, `-coop-kill`, `-coop-fight`, `-coop-slay`, `-coop-fight-host`, `-coop-door`, `-coop-items`,
`-coop-levels`, `-coop-down`, `-coop-autorevive`, `-coop-world`, `-coop-carry`, `-coop-saveload`, `-coop-notes`,
`-coop-throw`, `-coop-door-client`, `-coop-lever`, `-coop-slots`, `-coop-quests`, `-coop-talk`, `-coop-travel`, `-coop-party`, `-coop-rest`, `-coop-spawn`, `-coop-pace`, `-coop-level N`, `-coop-swing`, `-coop-jail`,
`-coop-burst N`, `-coop-sheet PATH`, `-coop-shot PATH`, `-coop-shot-delay S`, `-coop-quit S`, `-coop-look SPEC` (a look for
the run instead of the saved one, e.g. `0x70,top=200/0/0,tall`; nothing is saved), `-coop-lookmenu` (the appearance
screen is driven through its pages and shot).

Wire protocol version 21 (19: the greeting carries which of the two games is being played; poses count only when both
play the same one, and a player who changes game greets again). A pose carries the player's position, facing, level, hit points (now and most), whether a
weapon is drawn, a flags byte (bit 0: the character is a woman, bit 1: the player is down, bit 2: playing in the
host's world, bit 3: in a conversation, bit 4: poisoned, bit 5: invisible) and for the party panel the face (HEADS.GR), class, character
level, mana (now and most) and the object in the weapon hand. `Revive` (no payload) tells a downed player they were revived. `Call` (no payload) is a call: where from, the caller's pose tells. `Bring` (ask, answer, cancel) calls the other player over; `Saved` (the host saved into slot N as D; the client did, or did not) is the co-op save. `Wipe` (back to the co-op save in slot N, or death) is the host's choice when the whole party is down. `Rules` (two percentages and a flag) carries the host's damage dials and whether the downed wake again. `Heal` (hit points, or a full heal) is the sender's healing spell gone to the receiver. `WorldRequest`, `WorldPack` (pieces of a
deflated file pack) and `WorldChanged` carry the join; `MapNotes` (notes gone and come, per page) and `Flights`
(everything in the air now) go both ways, as does `State` (tiles, switches and locks, quest flags, variables changed in
place; in the second game the record's shared bytes, each as its value and a mask of the bits that changed); `DoorUse` tells the host what the client did to a door; `Jailed` (no payload, second game) tells the host the
client woke in jail; `Look` (47 bytes: figure, 16 unused, size, portrait set and index, race, body, eight parts' hue,
saturation and brightness; protocol 26) is how the sender wants to be seen; `Talked` (both
ways) is a finished conversation: its memory, and what it left in its partner (attitude, goal, target, hit points,
home, talked-to, ally, hunger, where the script sent it, and its things as 8-byte object records). `Rest` (both ways)
is party rest: a question (`Ask`), its answer (yes, or why not), the host's night for the client to take over (`Night`:
slept, interrupted, the hours before and after the ambush test, the dream and dream bits, the clock) and `Cancel`.

## Ultima Underworld II

`-coop-game uw2` in both windows. Checked by two-window runs (`tools/run_all.ps1 -Uw2`):

| | |
|---|---|
| Choosing the game | the greeting names the game; players on different games are told so and see nothing of each other |
| Other player | a man (object 0x70) or a woman (0x78) from the game's creature pictures, turning and walking |
| Chat and co-op text | the game's message scroll and font; the status lines are in the Network window of the menu bar, over the view only when its switch is on |
| Creatures and objects | the same feeds as in the first game; the checks stayed at 0 differences on levels 1 and 2 |
| Doors | opened by either player |
| Pickups and drops | forwarded through `UWWorldEdit`, the path this game's own pickup and drop take too (the test drives that path, not the mouse) |
| A creature killed in the host's world | removed in the client's, its remains arrive |
| Level changes | followed both ways |
| Saving and joining | a late joiner keeps character, experience and backpack and gets the host's world, place, quest flags and variables; after the host saves and loads, the client follows |
| Combat | the second player's swings go through this game's own attack (hit check, criticals) and land on the host's creature; a creature's blows at the second player are resolved on that player's machine; checked on level 3, which has hostile creatures |
| Experience | a kill by either player gives both their experience |
| Down and revival | at 0 hit points a player goes down while the other is alive and can be revived; the panel is held, the menu and the file keys stay |
| Death | if nobody revives in time the game's own death follows: killed by the castle's people on level 1 the player wakes in the jail (the host's world calms the guards and moves Lord British to the cell), below level 8 the blackrock gem wakes the player on level 5 and the other follows, otherwise the end |
| Timer triggers | only the host runs them, near either player (floors that rise and fall, moving things) |
| Appearance | the same screen on this game's creation book (its lit buttons swapped in, as its creation does); any of its creatures with walking pictures |
| Party panel | as in the first game, with this game's faces and object pictures |
| Quests and variables | live, from the record in `PLAYER.DAT`: quests (bit by bit, four to a byte), quest bytes, variables, moonstones, the Armageddon bit and X clocks 1 to 15 go to the other the moment either player changes them; changes to different bits of one byte at the same moment both stay. The time of day (X clock 0) is the host's (`CoopState`) |
| Map notes | one set, as in the first game; the page keeps the game's own notes |
| Levers and switches | as in the first game (this game's wall switches); both use one, the levels must match |
| Thrown things | drawn in flight on the other side, as in the first game |
| Travel between worlds | when one takes the blackrock gem to another world, the other follows to the same level and knows that world as visited (checked with the Prison Tower) |
| Schedules | only the host runs where the characters go at which hour (`SCD.ARK`); the client's copies follow the creature feed |
| Conversations | as in the first game; the second game's scripts may also send their partner elsewhere (`teleport_talker`): the host moves it there, and then runs the schedules, as the game does after every conversation. Some castle folk only say one thing and end the talk at once |
| Sleeping | party rest as in the first game, with this game's ways in (the sleep key, the bedroll, a bed; a sleep trap's night is nobody's choice and asks nobody). After the dream plant the host's night goes into the Ethereal Void and the client's goes with it; the castle dreams and their bits are the host's |
| Creatures made while playing | as in the first game |

Not there yet:

- The game clock runs on each machine between shared nights; the other conversation limits of the first game (see
  "State") hold here too.

## Attack animation and voice

**Attack animation** (per user 2026-12-08: "I don't animate on the partner's screen when I swing my weapon"). Core hooks, all `UWCoopHooks.PlayerSwing`
(an `Action<int>`; 0 slash, 1 bash, 2 stab, 3 missile, 4 spell): `UWPlayerAttackState.Release` (a wound-up swing let go: the kind from the attack
type), `UWMissileWorld.LaunchFromPlayer` (a thrown or shot missile; the spell-projectile hit point 0x3F counts as a spell) and `UWSpellCasting` (a spell
cast from runes or from an object). `CoopSession` sends it as `Msg.Swing` (34, protocol 24) while both are in one game; the receiver gives it to
`CoopAvatar.Swing(kind)`, which plays that attack once (0.55 s at 8 frames a second) over the walking and standing pictures: in the first game the
creature animation slot `SlotAttackSlash/Bash/Thrust`, `AnimMissile` or `AnimSpell`; in the second game the NPC record's sequence 3-5 (attacks) or 6
(cast). Test: `swing` (the client begins all five kinds 2.5 s apart; the host shoots the figure 0.25 s after each, `host_swing1-5.png`).

**Proximity voice chat** (deferred by user 2026-12-08, built 2026-12-09 with DFU Allies' `CoopVoiceChat` as the model: mic capture, Opus, a voice
stream over the game's connection, a positional speaker at the other player, an indicator, push-to-talk).

- Capture (`CoopVoice`): Unity's `Microphone`, 16 kHz mono, frames of 20 ms. Off until asked for: `-coop-voice` (on from the start) or the key V (toggles; a
  line in the chat window says which). `-coop-voice-ptt` makes it push-to-talk on `-coop-voicepushkey` (B); otherwise a frame is sent while its loudness is
  over the threshold (`-coop-voice-sens 0-100`, 70) and for 0.4 s after. `-coop-voice-device NAME` picks a microphone by a part of its name.
- Codec: Opus (the `UnityOpus` package of Adrenak - the one DFU Allies uses - embedded in `Packages/com.adrenak.unityopus`, MIT, with the Opus library
  inside; Windows 64-bit only, the package has no Linux library, so there voice chat says "not available on this system" and stays off), VoIP mode, 24 kbit/s,
  about 60 bytes a frame, 50 frames a second at most, as `Msg.Voice` (35, protocol 25) over the co-op connection (TCP with no delay; a stall catches up by
  dropping what is more than a third of a second old).
- Playback: a streamed `AudioClip` on a 2D `AudioSource` of its own (no listener needed), its volume and pan set every frame from the other player's pose:
  full within 2 tiles, falling off in a square curve to nothing at 20 tiles (`-coop-voice-range`), panned by which side of the view they stand on, each solid
  tile of the straight line between the two halving it (down to a sixteenth) and closing a low-pass filter (3.5 kHz for one wall, 1.2 kHz at most), the
  stone corridor reverb on (`-coop-voice-noecho` for none). On another level the other player is not heard. Before both are in the world (menus, creation) it
  is as loud as it comes. The other player is heard whatever the own microphone does. `-coop-voice-volume 0-100`.
- Controls: the key V (`-coop-voicekey`) or the chat's `/mic` toggles the microphone; `/mute` and `/unmute` silence the other player; `/volume 0-100`;
  `/voice` says where things stand. The other player's party box shows the state word "speaking" in green while their voice is heard (`CoopPartyMember.Speaking`).
  Hand play: `play_coop.ps1 -Voice` (microphone on from the start) or `-PushToTalk` (B held), in either or both windows; two windows on one PC share one
  microphone and speaker, so use headphones.
- Test: `voice` (`-coop-voicetest`: a 440 Hz tone is each player's voice through the real Opus, connection, decoder and stream, the client 2 squares east of the
  host). Each logs frames sent and received, the loudest sample (the tone's 0.33), that the stream plays and how many samples reached the output, the gain
  the distance and the walls gave, the gain curve's values, and the solid tiles on a 12-tile line in the four directions of the real level (that counts walls).
  Not tested, for want of a microphone and ears: capture from a real device, how it sounds. Credits: Opus (Xiph.Org, BSD), UnityOpus (Adrenak, MIT), UniVoice
  and UniMic (Adrenak, MIT), the model of DFU Allies' voice chat.

## Launcher

`Tools/CoopLauncher/Launcher.cs` is the release's one-window launcher (window title "UW Allies"): the two buttons at the
top, side by side, pick the game (they stand where the title pictures have their lettering, which is painted over with the picture's own
stone; per user 2026-12-19 the release's name stands under them on two lines, between the tabs), the Play tab holds single player, host or join, and the Options tab the switches of the co-op and its mods (PlayStation faces and music, combat music, candle warmth, True
Dark, voice, following, the host's rules, the keys). It is drawn on a 320x200 screen in the game's own fonts over its own menu
pictures, read at run time from the player's extracted game files, so the program carries nothing of the game. It builds
with the C# compiler that ships with Windows (`UWCoop\tools\make_launcher.ps1`, which also puts a shortcut with the GOG
icon, `UW Allies.lnk`, in the UWCoop folder) and starts the built player from `build\play\host` (also single player) or
`build\play\client`, as `play_coop.ps1` does. Its choices are kept in `launcher.json` beside it. For unattended checks:
`--shot FILE`, `--dry FILE` (the command it would run), `--go FILE` with `--play DIR` and `--extra "ARGS"`.

Joining a host on another PC starts from the same copy as hosting (`build\play\host`), so a PC has one set of settings and one
copy of the game; `build\play\client` is only for a client on the same PC as its host. Without the game's extracted files (before
its first start) the launcher draws itself in a Windows font (Tahoma for the small letters) instead of the game's.

**A download for friends**: `UWCoop\tools\package_allies.ps1` makes `publish\UW-Allies-<version>.zip` from the built player: the
launcher compiled as `UW Allies.exe` with plain `launcher.json`, `build\player` without `UserData`, logs and Unity's backup folder, the
texts of `Tools/CoopPackage` (`READ ME FIRST.txt`, `TESTING.txt`), `BUILD.txt` (commit, protocol, a fingerprint of the game's code),
the licences and `docs`. The launcher finds `build\player` beside itself, else one folder up (the project's `launcher\`). The script
stops if the package holds a file of the original games, a log, a `UserData` folder or this PC's user name or e-mail (text or UTF-16).

## The companion (a filming double)

`-coop-companion` (with `-coop-join` and `-coop-autostart`) makes a joining copy that nobody plays: a new character with every
skill at its best and a longsword, started windowless by `UWCoop\tools\companion.ps1` (or `UWCoop\Start Companion.cmd`) while you
host on the same PC. It takes three orders from the host's chat line:

- **1**: wander about within five tiles of where it was told, stopping now and then to turn and look another way.
- **2**: walk to the hostile creature with the shortest way to it and fight it, then the next, until none is left on the level.
  Where none can be walked to (a locked door, water) it hops next to the nearest. A creature its swings never touch takes a
  direct blow; one that cannot be hurt at all is left after sixty swings.
- **3**: take the host to a fight. It goes to a spot a few steps from two or more hostile creatures, on this level or the next
  one that has such a spot (each further **3** goes one on), and waits. On another level the host is asked first (the level gate's question, "Companion wants to go to another level"); on the
  same level it calls the host over (`/bring`, answered by the host).

Each time it joins it draws itself a look: a person of either game, a size, and most parts in a color of their own
(`-coop-look` overrides it; nothing is saved).

It heals itself, never steps onto a trigger that leads to another level (the host would be pulled after it), answers the host's
questions with yes (`-coop-follow yes`) and quits 30 s after the connection is gone. Its creatures' deaths are real ones in the
host's world: film in a game you do not mind changing.

**Quiet copies** (`CoopQuiet`): the companion, and any co-op copy run with `-batchmode` (the test runs), play no sound and never
warp, lock or hide the system's cursor (`UWPointer`).

## The Network window

The lines the co-op drew over the view all the time (what the link is doing, the other player, the keys) hindered the play, so they are out of the view (per user 2026-12-19). The menu bar that folds out over the escape menu and the classic options panel, in both games, has a **Network** item after Mods in co-op launches (`UWSetupMenu.Network.cs`; the classic panel is picture buttons and has no room for another, the bar is the same in both schemes). The window's lines are worked out on every pass (`CoopNetworkInfo`): the link's state, who you are and where you listen or whom you joined, the addresses this PC has for the other player to type (host only), the game each plays, the other player's level and health, the traffic, the build and protocol, the voice line, the keys and the chat commands. One switch, **Network text in the view** (`network-text.json` in the user folder, off by default), puts the old status lines back at the top of the view. The party panel, notices (down, rest, bring, level question, wipe), chat and the questions stay in the view whatever the switch says.

With the lines out of the view, the link's changes are told once each in the message scroll (`CoopSession.fLinkNotes`): hosting and waiting, looking for the host, a lost link, a different game, another build (protocol), and, at the first join, the keys. The launcher's old *Co-op status text* row is now *Other player's panel* (`-coop-nohud` still hides the party panel and the map mark, as it always did).

## Names on the labels

In every launch the crosshair's label and the struck creature's heading call a creature with a conversation name by that name
(`UWItemDescriptions.CreatureName`: the name its Look gives), not by its kind. No switch.

## The other player's light

Each machine lit the world from its own player's torch, lantern or spell only, so a player without a light walked in the dark behind one who
had it (with True Dark, in pitch black). Since protocol 29 the pose carries `LightBrightness` (0 to 7: the brighter of the carried and the cast
light; not a place's minimum, the crystal ball's or Roaming Sight's, which are one player's view) and `LightItem` (the carried light's lit object number,
0 when a spell gives it). `CoopRemoteLight` burns it 30 units over the other player's feet, on the level both are on:

- Remastered: a point light that `UWLighting.SetUpRemoteLight` sets up as the player's own is (range from SHADES.DAT by the level, strength by the range,
  the item's colour or the spell's, the carried light's weaker factor), flickering as an open fire does; no shadows, `UWLightWalls` keeps it from the far side
  of a wall.
- Palette colours: one more source in `UWPaletteEffects.fCollectSources` that follows the figure, at the light's own palette level.

## The release's name and its pixels

- Both title screens carry "Britannia Allies" under their lettering and, small, "UW Allies v1.0 by prwockle" in their top left corner (per user 2026-12-19), in the
  game's fonts (`CoopTitle`, which also names the player's window "UW Allies"). The program, its folders and its settings
  keep their old names.
- **Perfect pixel ratios** (`Assets/PerfectPixels`, a switch like True Dark's: `perfect-pixels.json` in the user folder, a
  row in the Graphics window, a row on the launcher's Mods page; on by default; a change takes effect at the next start,
  since the letters and backs are built once). The DOS pictures were made for 4:3 monitors, where a pixel stands 20 % taller
  than wide, and upstream shows them that way - squeezed to 5:6 and scaled by whatever fraction the window gives, so one
  stroke is 3 screen pixels wide and the next 4. On, every pixel of a picture or letter is one size: square, at a whole
  number of screen pixels. Off, it is upstream's. The code asks `UWPerfectPixels.Active`:
  - The classic 320x200 screens are fitted at the largest whole number (`UWUiFit`), with black bars round them: 3 at
    960x720 (bars above and below), 5 at 1920x1080 (bars all round). So is the 3D view at the original's resolution.
  - The modern interface's scale is rounded down to a whole number (`UWModernUi.PixelScale`; 2 at 960x720, 4 at 1080p);
    the menu's size steps go from one whole number to the next, and so do a part's own size and the weapon.
    `UWModernHudArt.PixelAspectX` (the 5:6 narrowing of pictures and the game's font) is 1.
  - The 3D world keeps its proportions; it is not stretched to go with the square 2D pixels.
  - On the canvases of the port's windows, scaled by a fraction at a window height other than 720, `UWFontPixels` draws
    the letters at the whole number below.
  - Fitted to it: at scale 2 the character panel is wider with higher rows (its letters are as large as its art there),
    the second game's conversation heads show at full size, the party panel's faces and the Looks preview's figure at
    whole pixels (a Short or Tall preview keeps its true fraction).
- Fitted to the wider letters either way: tabs as wide as their word, a stat's name too long for its column cut to three
  letters, "35/35" without spaces, a bag's load written tighter beside its name.
- Still by a fraction: the world's sprites and textures (by their distance), and the port's own settings windows.

## Roadmap

Done: attack animation sync and proximity voice chat (see above). Open:

- **Voice acting** (viability assessed 2026-12-09 in `COOP-AUDIO.md`: viable, about a day of engine work, the cost is in making the
  sound; nothing built). Ambient beds are built (see `MODS.md`) and wait for recordings.

## Design

- **Host-authoritative.** The host runs the real simulation. The client mirrors it and sends intents.
- **Identity.** Creatures: their mobile index. Objects: the level's master index, which since upstream v0.30.2 an
  object takes the moment it comes to lie there; one without gets a net id from 1024.
- **Brain untouched.** "The player" is object 1 in the original. Each creature's player is resolved per creature
  through `UWCoopHooks` (see below), so the brain's rules stay as they are.
- **The client's defence is the client's.** A blow or missile aimed at the client's player is replayed on the client's
  copy of the creature, against the client's own character.
- **Level-tagged.** World messages carry the level index; a player on another level is not drawn and gets no feed.

## Touch points in the port

Keep this short and exact so upstream merges stay cheap. Co-op lines in upstream files start with `Co-op:`.

1. `UWTextEntryState.cs` (first game) and `UWGameScreenUw2.cs` `fRunLoop` (second game, which sets the key lock itself): the
   chat line holds the game keys. The places that read keys off the keyboard or through `UWBack` ask
   `CoopSession.IsTypingChat` too: `UWBack` (Escape), `UWKitKeyNav`, `UWModernQuestion` (Y, N) and both classic options
   panels (`UWHudOptions`, `UWGameScreenUw2`). A new lock or a new direct key read upstream needs the same.
2. `UWDataImport/UWData/UWGameTick.cs` `fWalkCreatures` / `fStepMobile` (the frame's creature step, in `UWCritterDriver` until
   upstream v0.31.2): no brains on a client with the host's feed (`UWCoopHooks.WorldRunsElsewhere`; the things in flight
   stay this machine's own; about 10 lines).
3. `UWWorld.cs` `Bodies.DamageBody`: a client's blow on a creature goes to the host (3 lines).
4. `UWDoor.cs`: `CoopFollow`, moves the leaf (`Actor.Motion.Use`) without the triggers (6 lines).
5. `UWDataImport/UWData/UWCoopHooks.cs` (new, engine-free): `RemotePlayerFor`, `StrikeRemote`, `LaunchRemote`.
6. `UWCreatureActor.cs`: the player lookup and view tile ask `RemotePlayerFor`; `OnBlow` asks `StrikeRemote` before the
   swing's probe (the other player has no body in the host's world) and `fLaunchProjectile` asks `LaunchRemote`; a client
   replays them through the public `StrikePlayerHere` / `LaunchProjectileHere`. `OnDeathStarted` asks
   `UWCoopHooks.KillRewarded` before giving this machine's character the kill experience (1 line).
7. `UWCritterAnimator.cs`: `CoopDrive(facingEighth)` for a picture with no creature behind it (the other player): the
   facing is given, the animation comes from `ShowMotion(animation, frame)`, and it does not loop by itself
   (the fields and method, the no-brain branch of `Update`, the view direction, and it stays out of the list of
   pictures the pointer picks by). In the second game's branch, `fApplyUw2` does not switch such a picture's renderer
   back on: whether it shows is the co-op layer's say (2 lines). `CoopAppearance(recolour, number, size)` before
   `Initialise`: the recolour goes to the atlas builder and its number into the atlas cache key from bit 25, the size
   into `fBuildMesh` (the billboard shader ignores the object's scale; about 15 lines).
8. `UWDeath.cs` and `UWDeathUw2.cs`: before a death starts, `UWCoopHooks.PlayerDown` is asked (in the second game not
   when it would only be a waking from the Void); `CoopDieNow()` (arms upstream's `UWDeathWatch` again) starts the death the game would have had when the downed
   state ends without a revival (about 10 lines each). `UWDeathUw2.cs` also calls `UWCoopHooks.PlayerJailed` at the end
   of its jail (3 lines). `UWGameScreenUw2.cs` `Update`: while `UWCoopHooks.PanelHeld` (down, or the appearance screen
   open), the panel's clicks and keys are left out; the menu and the file shortcuts stay (about 9 lines);
   `fUpdatePointer` keeps the plain pointer over a screen menu (1 line).
9. `UWSavegameWriter.cs` `Save` and `UWWorldViewUw2.cs` `Save`: `UWCoopHooks.GameSaved` after a save into a slot
   (about 5 lines each). The save into any folder (the world to send) is the port's own `SaveTo` of either.
10. `UWHudMap.cs`: the open map does not hold the world's clock while two are in it (2 lines).
11. `UWSettings.cs` `SavegameRoot`: the second game's slots of a copy with `-coop-saves`
   (`UWCoopHooks.SecondGameSavegameRoot`, 3 lines; the first game's go through the port's `SavegameFolder`).
12. `UWDataImport/UWData/UWGameTick.cs` `StepLateTriggers` (second game; the timers were in `UWMotionHost` until upstream
   v0.31.2): a client in the host's world runs no timer triggers (`UWCoopHooks.WorldRunsElsewhere`); the host counts the
   other player's square as a second place to be near while the eye does not roam (`UWCoopHooks.OtherPlayerTile`, about
   8 lines).
13. `UWLevelLoader.cs` `WorldEdit`: `UWCoopHooks.WorldEditMade` the moment a level's object list is made, before anything
   is placed through it (2 lines).
14. `UWCritterAtlasBuilder.cs`: `Build` and `BuildUw2` take an optional recolour (main palette slot to slot) that
   `fCreatePiece` applies to every pixel that is not clear, before the see-through test and the colour lookup, so an invisible player's figure can take the ghosts' slots (about 6 lines).
15. `UWScreenUi.cs` `IsScreenMenuOpen`: also true while `UWCoopHooks.ScreenOpen` (the appearance screen; 2 lines).
16. `UWDataImport/UWData/UWConversationSession.cs`: keeps its slot (`Slot`, 3 lines) and calls
   `UWCoopHooks.ConversationEnded` once a conversation is over, after the write-back and the trade's end, in `Advance`
   and `Abort` (1 line each).
17. `UWScheduleHostUw2.cs` `fCanRun` (second game): a client in the host's world runs no schedules
   (`UWCoopHooks.WorldRunsElsewhere`, 1 line).
18. Sleeping (party rest): `UWCoopHooks.cs` gains `SleepWanted` and `Night` and the record class `UWCoopNight`.
   `UWSleep.cs` `Sleep` (first game) and `UWSleepUw2.cs` `Camp`/`InBedroll`/`InBed` (second game, through a new private
   `fChosen`) ask `SleepWanted` before a chosen night (3 lines each); `InBedroll` and `InBed` take `pbByTrap`, which
   `UWTriggerSystem.cs` `SleepByTrap` passes (2 lines). `UWDataImport/UWData/UWSleepRules.cs` `Sleep`: where
   `UWCoopHooks.WorldRunsElsewhere`, the doors, the junk, the creatures' hours, the respawn and the ambush are left
   out; with a `UWCoopNight` the night writes down (the host's) or takes (the client's) the hours, the interruption,
   the dream and dream bits and the clock (about 40 lines; `fDream` split into `fDream` and `fDreamHere`).
   `UWSleepUw2.cs` `fSleep`/`fDream`: the Void and the dream the same way (about 25 lines).
19. `UWDataImport/UWData/UWLevel.cs`: `ClaimMobileSlot(object, number)` for a creature the host made, so the client's
   copy has the host's number (15 lines).
20. Solid players: `UWCoopHooks.cs` gains `AddOtherPlayer`; `UWMotionCore.cs` `ScanForCollisions` and
   `UWCharacterMotor.cs` `fCollect` add the other player's body to a square's bodies on the cores with a pass test (3 lines
   each); `UWMobileWorld.cs` gains `OtherPlayerIndex` (1023, below the flights) and its pass test treats that body as the
   player for a creature and as no creature for the player (2 lines).
21. Co-op rules: `UWCoopHooks.cs` gains `ScaleDamageDealt` and `ScaleDamageTaken`; `UWBlow.cs` `UWBlowRouting.Land` scales
   a player's blow on a creature (3 lines), `UWDamagePipeline.cs` `fHit` the damage to the player after the armour and the
   halving (3 lines).
22. `UWGameClock.cs`: with two in one world only the holds of a conversation, a death and the screens outside the world
   stop it (`fStopping`, also behind `IsHeld`); `Refresh`, which the session calls every frame (about 25 lines).
23. Reflection, no file touched: the level loader's two private billboard materials (`CoopAvatar`), the level each game's open map shows (`UWHudMap.mONotes`, `UWMapScreenUw2.miLevel`; `CoopGame.MapLevelShown`), the intro's
   private finish step, the main menu's second-game creation step and the character creation screens' private steps
   (`CoopTest`).
24. Heal Other: `UWCoopHooks.cs` gains `HealGoesToOther` and `HealOther`; `UWSpellCasting.cs` `ApplyEffect` sends a heal
   cast with the runes to the other player when the hook says they stand in front (about 10 lines), and the d8 rolls of
   `fHeal` moved into `fRollHeal` for it.
25. The party panel in the layout editor: `UWModernLayout.cs` `ElementEnum` gains `Party` (`ElementCount` 21, its name
   id in `NameIds`), `UWTextEnglish.Editor.cs` its name "Party", `UWModernLayoutEditor.cs` `fOffersBack` leaves it out
   (3 places, 1 to 3 lines each).
26. The chosen portrait: `UWDataImport/UWData/UWConversationLayout.cs` gains `ChosenPortraitType` and
   `ChosenPortraitIndex` (the co-op layer sets them); `UWConversationView.cs` gains `PlayerPortraitType`, `Begin` takes the
   chosen one (5 lines) and `PortraitTexture` draws from its file (1 line); `UWClassicConversationRenderer.cs` (1 line)
   and `UWConversationScreenUw2.cs` (3 lines) draw the player's face from it.
27. The creation's Portrait button: `UWCharacterCreationScreen.cs` and `UWCharacterCreationScreenUw2.cs` call
   `CoopCreationPortrait` - `Reset` where the creation begins (2 places), `HideButton` where the page is built anew,
   `ShowButton` with the portrait question, `TakesInput` first in `Update`, `Keep` at Yes (1 to 4 lines each); the second
   game's narrows its portrait column's spacing so the button fits (3 lines).
28. The race: `UWDataImport/UWData/UWCharacterGeneration.cs` gains `Stage.Race` after `Sex`, `CoopRaceQuestion`,
   `CoopRaceNames`, `CoopRaceAttributes` and `Race`; `Begin`, `Choose`, `fEnter` (a stage without names skips itself)
   and `fInitClass` (the change on the base values) (about 30 lines).
29. The first game's figure in the second game: `UWCritterAtlasBuilder.cs` `Build` gains an overload taking another
   game's animations and a palette (the old one calls it; 12 lines); `UWCritterAnimator.cs` gains
   `CoopInitialiseForeign` (25 lines).
30. The view: `UWCoopHooks.cs` gains `EyeRaise`; `UWPlayerTerrain.cs` adds it to the camera's height in both games'
   paths through `fCoopEye`, which keeps a raise under the ceiling (1 line each, the helper 12 lines).
31. `UWConversationScreenUw2.cs`: `CoopForeignPortrait`, a face from outside the game's files, before the chosen
   portrait (15 lines).
32. Back a page: `UWCharacterGeneration.cs` keeps a snapshot of its state a page turned (`CoopPageBack`, `CanGoBack`,
   `GoBack`; `Choose` and `SetName` note the page before; about 90 lines); both creation screens go back on Escape
   (`fPageBack`), show `ShowBack` and let `BackTakesInput` take the click first (about 10 lines each).
33. The body (`CoopBodies`): `UWPaperdollView.cs` (`Follow`; the body's picture, the sex and the armour's stamp, about
   20 lines); `UWModernSessionUw1.cs` and `UWModernSessionUw2.cs` (`FigureBody`, the armour's sex, none over a figure,
   about 10 lines each); `UWModernPanel.cs` (the figure in the body's place, 12 lines); `UWGameScreenUw2.cs`
   (`fShowBody`, the armour's sex, about 30 lines); both creation screens (the left page's body, 3 lines each).
34. The swing (`UWCoopHooks.PlayerSwing`): `UWPlayerAttackState.Release`, `UWMissileWorld.LaunchFromPlayer` and `UWSpellCasting` (`CastRunes`,
   `CastFromObject`) each call it once (3 lines in all, 1-2 lines each); `CoopAvatar` and `CoopSession` do the rest.
35. Music from mods (the PSX Content Injector's): `UWScripts/UWAudioMixer.cs` `PlayPiece` asks `CoopModMusic.Find` before the recordings folder (1 line).
36. Voice: `Packages/com.adrenak.unityopus` (embedded package, copied unchanged from DFU Allies' project) and `Packages/manifest.json` need nothing else; no core
   file is touched.

37. The vanity camera (`CoopVanity`): `UWPlayerLook.cs` (the mouse and stick to the camera, `fOrbitVanity`), `UWControlScheme.cs`
   (no pointer while it is out, `RefreshCursor`), `Interaction.cs` (no world look or use, 2 lines), `UWWorldViewUw2.cs` `fIsInputTaken` (1 line),
   `UWCritterAnimator.cs` and `UWSweepMaskDriver.cs` ask `CoopVanity.ViewOr` for the viewing camera (1 line each).
38. The second game's fireplaces (per user 2026-12-10): they are no objects of the game's but T64.TR picture 102, painted on walls (and on a few wall
   panel objects), on levels 1 and 17. `CoopFireplaces.Find` says where they are; each gets a faint flickering fire in both looks:
   `UWRemasterLights.cs` (`fAddFireplaceLights`, a third of a campfire's brightness, about 15 lines) and `UWPaletteEffects.cs` (`fCollectSources`, with the
   option "Light sources" on; light level 1.5 where a candle has 1, a torch 2 and a campfire 3, about 12 lines). Not a co-op matter: it works in
   single player too.
39. "Loading..." after the creation in the game's font: `UWBusyLine.cs` draws it with the creation's font once the data is read (about 40 lines).
40. The creation's Done: both creation screens (`ShowDone`, `DoneTakesInput`, a click lights instead of choosing, about 80 lines each).
41. The main menu's Quit (`CoopQuitButton`): `UWMainMenu.cs` (made, shown, hovered, clicked, about 45 lines).
42. The videos tapped away: `UWIntroPlayer.cs` (`fIsOpeningVideo`, `LastSkipTime`, about 20 lines); `UWMainMenu.cs` waits 0.4 s.
43. Lights after a rebuild (2026-12-10): the host builds its level anew when it sends the world to the other player, and the
   lights on things (candles, torches, campfires, orbs) were not made again, so they stood dark. `UWRemasterLights.cs` builds
   its lights again when `UWLevelLoader.ObjectRoot` changes (about 6 lines).
44. No mipmaps (per user 2026-12-10, in every launch): `UWTextureArrayBuilder.cs` builds the walls' and floors' colour array
   and its moving states without a mipmap chain, as the original draws them. The normal maps keep theirs (they only shade).
45. No light through walls (per user 2026-12-10, in every launch, Remastered): most lights cast no shadows and lit the
   floors and side walls of the rooms behind rock. `UWShaders/UWWallShadow.hlsl` walks the level's squares from the lit
   pixel to the light and drops it at rock, a diagonal's closed half or a closed door (`UWScripts/UWLightWalls.cs` fills the
   64 x 64 picture, `UWRemasterLights.cs` refreshes it every quarter second, `UWOwnTile.TryGetDoorPlane`); one line each in
   the dungeon, sprite, decal and particle shaders. The original look's light map still has no walls.

46. The other player's light (`CoopRemoteLight`): `UWLighting.cs` gains `SetUpRemoteLight` and a `fMagicLightColour(int)` overload (about 45 lines);
   `UWPaletteEffects.fCollectSources` adds a source that follows the figure (about 8 lines).
47. The level gate (`CoopLevelGate`): `UWCoopHooks.cs` gains `LevelChangeGate` and `MayChangeLevel` (about 12 lines); `UWWorld.cs` asks it in `TeleportTo`,
   `TravelAtNextFrame` and `TeleportSecondGame` (a line each, the second with the level of the target), `UWSpellHostUw2.MovePlayer` the same (3 lines).
48. The Network window (`UWSetupMenu.Network.cs`, `CoopNetworkInfo`; per user 2026-12-19, the status lines over the view hindered the play): `UWSetupMenu.cs` gains `DialogEnum.Network`, its case in the open-window switch and its bar item after Mods, shown in co-op launches only (about 6 lines); `UWSetupMenu.Pages.cs` builds the page (1 line); `UWTextEnglish.Setup.cs` holds its texts.

The mods beside the co-op (the warm light, True Dark, the game font menus, the combat music, recoverable missiles, the held shield, ambient beds) have their own touch points, in `MODS.md`.

## Testing

Every unattended start also taps a key at whatever videos play, photographs the main menu (`_mainmenu.png`), starts its
Introduction and taps that away too; the log says how long it took.

`tools/run_pair.ps1` (in the project folder beside this repo) runs two windows on one PC, unattended (`-Uw2` plays
the second game; every scenario `run_all.ps1` runs has a second-game form, and three are the second game's own:
`downgem` (down for good below level 8: the blackrock gem wakes the player on level 5), `downjail` (killed by the
castle's people: the jail) and `travel`, with
scenarios `players`, `creature`, `kill`, `fight`, `slay` (the client kills a creature: experience), `fighthost`, `door`,
`items`, `walk`, `levels` (the host changes level, the client follows; the client changes back, the host follows; the tests' own moves go through the loader and are not asked; the second game's `travel` goes through the world and is, with the question answered yes by itself after 1.5 s in a test; `travelrefuse` (second game): the first wish is refused and both must stay on level 1, the second is agreed to),
`down` (the client's hit points go to zero, the host revives it), `downhost` (the other way round), `downlost` (nobody
revives: the game's death follows), `join` (a late joiner keeps character and items and gets the host's world),
`saveload` (then the host saves and loads, the client follows), `notes` (map notes both ways), `throw` (torches thrown
both ways), `clientdoor` (the second player opens a door), `lever` (both use levers and switches; the two levels must
match), `slots` (a new host object takes the number of a thing the second player carries), `looks` (the host comes with
a look of its own; the client drives the appearance screen through its pages, shot as `client_look1.png` to `_look5`,
and the host must draw it in the chosen look; both games), `quests` (both set quest flags and variables at the same
moment, in the second game bits of one byte; both must end with all of them), `talk` (the client talks to the nearest
creature with a conversation, gives it a torch and ends the talk; the host's creature and the conversation's memory
must match), `travel` (second game: the host takes the blackrock gem to the Prison Tower, the client follows and knows
that world as visited), `party` (the host takes a longsword, fights, loses health and is poisoned; the client's party
panel must show all of it, its card shown as with the pointer on the face; both games), `rest` (both lose half their
health; the client asks to sleep, the host answers not yet, the client asks again and the host says sleep: both sleep
the host's hours and the client wakes at the host's clock; the host's shot shows the question; both games), `spawn`
(the host makes a creature as a create trap does; the client must make it at the same number, with 0 creatures
missing; both games). `map` (the client stands up to 4 squares east of the host and opens its map: the host's mark must stand on the host's square; the client's shot shows the map; both games), `call` (the host calls out three times, the second too soon to be sent; the client, about 6 squares east, must hear two calls that give the host's direction and distance, and the flare with the host's name must stand in its view; both games). `goto` (the client starts 6 squares east of the host, types /goto and must then stand beside the host; both games). `bring` (the host types /bring, the client's question is shot and answered Go: the client must then stand beside the host; both games), `coopsave` (the host saves into slot 2 of its test folder, the client's question is shot and answered Save: the client's slot 2 must hold a save and the host must be told; both games), `ghost` (the host is invisible: the client draws it as a ghost; both games). `solid` (the client stands a square east of the host, faces it and takes four of the game's easy steps forward: the second, into the host, must be refused and the client must still stand in front of the host; `nosolid` is the control run, where it walks through; both games). `follow` (the client is glued with a tether of 1 square and starts 6 squares east, or 2 where the start has no room: it must be pulled to the host by itself; 18 s in the host types /bring and the client must answer yes by itself; both games). `wipe` (the co-op save into slot 2, then the client goes down and the host too; the host's question is shot and answered Go back: both must come back up and the client must stand in the host's world again; both games; give it 100 s). `rules` (`fight` under damage dealt x2 and taken x0.5: the client's first blow of 1 must reach the host's creature as 2, and a plain hit of 10 must take 5 of the client's hit points; both games). `menu` (the host takes the options panel's hold on the game clock with the client in the world: the world must keep running; both games), `healother` (the client stands a square from the host and takes a hit of half its hit points; the host faces it and its Lesser Heal goes through the game's own spell effect: it must heal the client, not the host; both games), `respawn` (as `downlost` under the host's `-coop-respawn`: after 12 s down the client must wake again beside the host instead of dying; both games). `fight` sends the second player into a giant spider's reach: its own blows and missiles must arrive. Every test copy has its own save folder (`-HostFemale` / `-ClientFemale` choose a woman, `-XpKiller` the killer-only experience); logs and screenshots of the game's own picture land in `build/run`. The starting corridor is dark,
so the figure is faint in a plain screenshot; brighten the crop to judge it. `tools/run_sheet.ps1` writes a contact
sheet of every creature's standing and walking pictures. Checks that must stay at 0 differences: the per-creature and per-bucket hash checks the client
logs (`creature check`, `world check`). `tools/run_all.ps1` runs them all in turn (about 25 minutes) and prints one
line each; run it after merging a new upstream release.

**Without windows** (per user 2026-12-08: the test windows took the focus of their desktop): `-Headless` on
`run_pair.ps1` and `run_all.ps1` starts both copies with Unity's `-batchmode` - no window at all, the graphics device
kept (`-nographics` left the level's texture arrays unbuilt and the world empty). Every proof is a log line, so every
scenario runs this way. The shots too (`CoopShot`): with no screen to read, the cameras are drawn into a picture of the
screen's size and every interface canvas into a second one laid over it, a frame after the shot is asked for, as a
window's shot is the frame's end picture. `portraits` (at the portrait page the client first goes back a page through
the screen's own Back and logs where it landed, then chooses the first named face and the second woman's body - the
body grid shot open as `client_creationbodies.png`, the page with the body on its left as `client_creation.png`; in the
game the appearance screen's Portrait, the grid at the top and at the bottom shot as `client_portraits1/2.png`, the last
face, Body (`client_bodies.png`), the figure, Done, the paperdoll shot as `client_paperdoll.png`: the host must draw
the guest's look with that portrait; both games). `dwarf` (the client answers the race question Dwarf, shot
`client_race.png`, and its creation's attributes must carry the change, shot `client_creation.png` with the
mountainman on the left page; in the game it logs its view and that the paperdoll shows the figure, shot
`client_paperdoll.png`, then puts on a cap, leather armour, gloves, leggings and boots and opens its paperdoll, shot
`client_worn.png` with the pieces beside the figure, logging where each stands and what a click there takes; it stands 2 squares east and both face each other: the host must draw it as the mountainman
and shoots it; both games). `races` (the host answers Goblin, the client Trilkhai, each after the warning (shots `_warning`, `_race`, `_creation`);
the Trilkhai's creation asks neither class nor skill, and in the game it is given experience up to level 16 and must have the creature's numbers;
in the game the rules are checked and logged - armour, weapon, speed, jump, bite, talk, the figures and faces offered - and the fight stance shot
as `_hands.png`: green hands for the goblin, none for the Trilkhai; the Trilkhai then swings (claw marks, `_swipe.png`) and takes the vanity camera out
and back (`_vanity.png`, `_vanity_swing.png`); both games). `ps1` (as `portraits` with the disc: the last face and the last body are the
disc's; the host must draw them) and `ps1music` (the host renders the disc's nine pieces and the extras; the files are looked at afterwards) need the disc.
`swing` and `voice` (see "Attack animation and voice").

Merging upstream: `git fetch origin --tags`, then `git merge <tag>` on `coop`. v0.30.0 cost one conflict
(`UWSavegameWriter.cs`) and one renamed call (loading a save moved to `UWGameStart`). v0.30.2 cost three
(`UWDoor.cs`, `UWWorld.cs`, `UWCritterAnimator.cs`) and a reworked creature melee. v0.31.2 cost six (the creature
step, the second game's timers and both deaths had moved into the engine-free core) and renamed members in the co-op
code (`UWSessionPlayer.CurrentVitals`, `UWPlayerStore.CurrentFileUw2`, `Session.PlayerState.Record.CharacterUw1`).

Lessons that cost a run each:

- Anything made after the level was built must be announced to the render path (`UWRenderPathHost.OnObjectSpawned`),
  or the Palette mode never draws it.
- Turn the view by rotating the player's transform only; the movement code adds the change itself.
- "A level is loaded" is not "playing": the world stands behind the logos and menus.
- A peer that sends no poses is not standing anywhere (1.5 s).
- `TeleportTo` rebuilds the level's pictures: components found earlier are destroyed. Look things up each time.
- Upstream changes where state lives (v0.30.2 moved flights and doors into the core and began numbering new objects
  at once). Reflection that finds nothing fails silently: run every scenario after a merge.
- Opening a door changes its object id.
- A creature picture is chosen by animation slot and view direction (`GetSlot`): standing 0x20, walking 0x2C, each
  with four frames from eight sides. The facing is in eighths, 0 north and clockwise, the same as the camera's yaw.
- Every piece of text the mod shows uses the game's own font (see `CoopHud`): no IMGUI, no engine or "high resolution"
  fonts the game never uses.
- With 0 hit points the game's regeneration, poison and creatures do nothing more to a player, so a downed player stays
  at 0 until revived; the downed state is the co-op layer's flag plus the game's input hold (`UWControlScheme.HoldInput`).
- Map notes are a struct list found by position while one is being written: while the map is open, apply the other
  player's erasures by blanking in place, and take blanks out when it shuts.
- Every test run now joins first (the client restores the host's world a few seconds in): scenario steps of the client
  wait for `Join.InWorld`.
- Doors, switches and levers change in place (no `UWWorldEdit` event), and tiles and flags are in no object list: a
  client's change must be looked for, and what the host's feed writes must be marked agreed, or it is echoed back and
  can undo the host's next change.
- The other player has no body in the host's world: anything the port decides by a physics or box probe (a creature's
  swing) must be asked of the co-op layer before the probe. A test that hands a blow over by hand does not show that.
- While the host reads the map the world runs on; its conversations and menus still hold it for both.
- The second game's timer triggers raise and lower floors and move things on many levels, and fire only near the
  player: run on both machines they fight each other through the tile feed. Only the host runs them, near either player.
- The second game keeps four quests to a byte: copying a changed byte whole undoes the other player's change to a
  neighbouring quest made at the same moment. Send the bits that changed, with their mask.
- The fist (object 15) has no real picture: the first game's is the word "Fist", the second game's is empty. Show
  nothing for bare hands.
- A conversation can end in the frame it opens (the script says its piece and stops) while its screen still shows the
  text: the session's end, not the screen, is the conversation's end.
- A player who arrives on a level before the host does can already change it (the gem's blood stain is placed in the
  same frame as the arrival): the object list is hooked as soon as it is made, and changes are held until the host's
  feed for that level comes.
- A night is more than the sleeper's: it shuts doors, tidies far junk, moves creatures home and fires every respawn
  trap. Run on the client it changes the host's world behind the feeds. The world's part of any night is the host's;
  the client's night is only its character's.
- The respawn makes creatures every night, so a client that cannot make a creature the host made falls behind at once
  (the checks show them missing). Test what a feature only sometimes does (the respawn) by doing it on purpose (`spawn`).
- The first game's dream bits (quest flag 37) are toggled, not set (a story event sets a bit, the dream clears it):
  a second sleeper must take the bits as the host's night left them, never toggle them again.
