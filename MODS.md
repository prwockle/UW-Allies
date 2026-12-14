# Mods beside the co-op

Small mods live in this fork next to the co-op (`COOP.md`). None needs the co-op; each has its own folder and a
few marked lines in the port's files.

## Warm light (`Assets/WarmLight`)

Candles, torches, lanterns, fires, the carried light and the magic light made warmer, from 0 (the port as it is) to 100 %
(deep candle light, about 1900 K). The slider is **Light warmth** in the effects window (Graphics, Remastered effects...);
the value is kept in `warm-light.json` in the user folder, 50 % when there is none.

- Every light of an item is pulled towards the candle colour at its own brightness (`UWWarmLight.Apply`), and the placed
  lights and the carried light are built again when the warmth changes. Remastered shows that as it is.
- Palette colours drew only the light's strength through the original's light table, so its lights had no colour: there
  the light's hue now colours the table's colour, as strongly as the slider says. Light of no item (the
  ambient) has no hue and changes nothing; the grime's colour, which darkens the light, shows in the hue too.
- Palette (the low detail) is the original's renderer and has no such lights; the lava's lights keep their red.

Touch points (lines start with `Warm light mod:`):

1. `UWLightColour.cs` `Toned`: the warmth on top of the tone (`fTonedOnly` is the old body).
2. `UWRemasterLights.cs` and `UWLighting.cs`: built again when `UWWarmLight.Version` changes (3 lines each).
3. `UWShaders/UWHallucination.hlsl`: `_UWWarmLight` and `UWWarmLightHue`, used on the two returns of `UWDemasterColour`.
4. `UWEffectsScreen.cs`: the row; `UWTextEnglish.Effects.cs`: its label.

## Game font menus (`Assets/GameFontMenus`)

The port's own windows - the setup bar and its windows, the game menu, the layout editor's window, the help window, the
main menu's lines - in the game's own FONT5X6P instead of Liberation Sans or Lexend Exa, built as `UWUiFonts` builds it
for the modern interface (pixel for pixel, capitals about as high as the port font's, in whole screen pixels). A text
with a character the game's font lacks keeps the port's font; until the game's data is loaded (the first setup screen)
the port's font stays.

The game's font everywhere: the port's two switches to its high-resolution font are held to the game's own while the mod
is on - the classic texts' (the key F, "modern font" in the Interface window; the message scroll, where the co-op chat
goes, was drawn in Lexend Exa with it on) and the modern interface's font. The key F does nothing then and those rows
leave the Interface window. A language whose letters the game's font lacks still switches the classic texts to the port's
font. `-port-menu-font` on the command line turns the whole mod off: the port's fonts and both switches as they were.

Touch points (lines start with `Game font menus`):

1. `UWUiKit.cs` `CreateText`: a text that keeps its font is registered with `UWGameFontMenus` (1 line).
2. `UWUiFonts.cs`: `OriginalFor` and `IsOriginal` (public), `fEnsureGlyphs` takes the game's data where the modern
   interface has no session yet.
3. `UWKitRows.cs`: the rows measure a text in the font it is drawn in (`fSettings`, `fHelpSettings` and their callers),
   and the measures are taken anew when `UWGameFontMenus.Stamp` changes.
4. `UWTextLabel.cs` `UseModernFont`: false and not to be set while the mod is on, unless the language wants the port's
   font (2 lines each in the getter and the setter).
5. `UWUiFonts.cs` `Face`: the original while the mod is on (1 line).
6. `UWSetupMenu.Pages.cs` `fBuildInterfacePage`: the texts' heading and the two font rows only without the mod.

## Combat music (`Assets/CombatMusic`)

Off by default: a fight changes no music. The combat themes, the armed theme of a drawn weapon, the victory fanfare and the
first game's fleeing theme are not played, and the piece that was playing goes on. **Combat music** in the Sound window
switches the original's way back on; kept in `combat-music.json` in the user folder. Both games: the filter sits in the
music machine they share (`UWMusicMachine`, change_music_maybe of both games' SOUND.C).

Touch points (lines start with `Combat music mod:`):

1. `UWDataImport/UWData/UWMusicMachine.cs`: `FightMusicOff`, `IsFightTheme`, and in `ChangeMusicMaybe` the fight's request
   dropped, the weapon counted as put away, a fight theme still playing giving way (about 12 lines).
2. `UWMusicSelector.cs` and `UWMusicSelectorUw2.cs`: `IsFightTheme` adds the victory (and the first game's fleeing) theme.
3. `UWSetupMenu.Pages.cs` `fBuildSoundPage`: the switch and its hint; `UWTextEnglish.Setup.cs`: their texts.

## True Dark (`Assets/TrueDark`)

On by default; **True Dark** in the effects window (Graphics, Remastered effects...) or the launcher's Mods page
switches it off, and the light and the dungeon are the classic games' again. Kept in `true-dark.json` in the user folder.
While it is on:

- The viewer's **Ambient light** counts up to 50 % only (it can go lower). In the original look the second game's minimum
  light (`DL.DAT`, up to 4) is drawn as 2 at most. The rules (automap exploration, view distance) read the game's own
  levels either way.
- **Wall torches** where people live (`UWWallTorches`): on straight walls within five squares of a person's home square or
  of furniture, at least four squares apart, none by a door, switch, writing, picture, fireplace or another light. The
  picture is the game's own lit torch; it is seen and gives light, nothing to take or look at, nothing saved. Remastered
  lights them as torches without shadows; the original look as a light of level 3, with its light sources on.
- A **chandelier** over the great hall of the second game's castle: a wide warm light high up between the pillars, with
  shadows (it takes one of the shadow lights). Only the light, the games have no picture of one. More can be added to the
  list in `UWWallTorches` (game, level, square). The original look draws it as a light of level 5.
- The second game's painted **fireplaces** give light, and a **campfire** burns near the start of the first game
  (`UWCoop/CoopStartFire.cs`; that one is a thing of the level and stays in a game saved with it).

Touch points (lines start with `Co-op:` or name True Dark):

1. `UWLighting.cs` and `UWLevelLoader.cs`: `UWTrueDark.Ambient` for the viewer's ambient light, the capped minimum, built
   again on a switch.
2. `UWRemasterLights.cs` and `UWPaletteEffects.cs`: the torches', chandeliers' and fireplaces' light.
3. `UWLevelLoader.cs` (`CreatePictureGroup`, `SpawnPicture`) and `Build/UWObjectSpawner.cs` (`SpawnPicture`).
4. `UWEffectsScreen.cs`: the row; `UWTextEnglish.Effects.cs`: its label.

## Recoverable missiles (`Assets/MissileRecovery`)

On by default; **Recoverable missiles** in the Gameplay window. A sling stone, arrow, crossbow bolt, thrown stone or thrown
hand weapon of the player's that hits nobody can be picked up again. The original loses a missile two ways: an impact wears
it out into debris (its hit points against the speed it strikes with, halved per quality class), and as it comes to rest it
breaks by its own chance (an arrow 3 in 8, a sling stone or bolt 4 in 8, the stone 5 in 8). With this on neither happens -
or only the `Chance` per cent of `missile-recovery.json` are saved (100 unless the file says another). One roll per missile.
Water, lava and the Void still take it. A missile that struck a creature is left to the original, as are spells, traps' and
creatures' missiles. A lying missile knocked into the air again (another missile or a walker into it) is kept too. In the co-op each machine decides for its own player's missiles; what comes to rest arrives on the other
machine by the world sync.

Touch points (lines start with `Co-op:`):

1. `UWDataImport/UWData/UWMissileWorld.cs`: `DamageSelf` asks `UWCoopHooks.MissileSpared` before the missile is destroyed;
   `StrikeCreature` and `HitCreatureWalkingIn` mark the flight as having struck a creature.
2. `UWDataImport/UWData/UWMobileObjectMotion.cs`: `fObjectHitsFloorTile` asks `UWCoopHooks.MissileLandingSpared` after the
   original's chance has condemned the missile; `ApplyProjectileMotion` asks it again for one that stopped partly inside a
   solid thing, and `MissileLiesStill` for a kept one launched again and again for want of a footing (it lies still after six
   tries, or it could never be picked up).
3. `UWFlight.cs` (`StruckCreature`, `KnockedLoose`, `Recovery`), `UWMissileWorld.KnockLoose` and `UWCoopHooks.cs` (the
   hooks).
4. `UWSetupMenu.Pages.cs` (Gameplay page row) and `UWTextEnglish.Setup.cs`.

## Held shield (`Assets/HeldShield`)

On by default; **Held shield** in the Gameplay window. The first-person view draws the shield you wear: the game has no
picture of one held up, so its inventory picture is drawn larger, by a whole number of screen pixels, at the lower left of
the view. It hangs low while the weapon is put away and lifts as the weapon is drawn (0.18 s), and sways with the weapon.
In all three views: the first game's classic screen (`UWClassicHud`), the second game's (`UWGameScreenUw2`), and the
modern interface (`UWModernWeaponView`, also with the classic frame). The shield is the one in the shield hand
(`UWArmourProtection.GetShieldSlot`), objects 0x3B to 0x3F. Kept in `held-shield.json`.

## Ambient beds (`Assets/AmbientBeds`)

On by default, and silent until a recording exists: the game brings none. **Ambient beds** and **Ambient volume** (Quiet,
Normal, Loud) in the Sound window; the beds follow the sound effects' volume and switch. The system is built so that
recordings can be dropped in later; nothing of it goes over the co-op's wire (each machine plays its own player's place).
Files are `.ogg` or `.wav`, looped, in `Ambient/<game>/` ("uw1", "uw2") in the folder of a mod in force for the game, or in
the user folder (which wins). A later mod wins over an earlier one; zip mods are not read.

| File | Plays |
|---|---|
| `level01.ogg` ... | the bed of a level, by the number the game shows (UW1 1 to 9; the second game's levels from 1) |
| `water.ogg`, `lava.ogg` | a loop from the nearest water (or lava) square within five squares, in the world, quieter with distance |
| `ambient.json` | optional, below |

```json
{ "FadeSeconds": 2.5, "Volume": 1.0,
  "Levels": [ { "Level": 3, "File": "caves.ogg", "Volume": 0.8 } ],
  "Zones":  [ { "Name": "Great hall", "Level": 3, "X0": 10, "Y0": 12, "X1": 22, "Y1": 30, "File": "hall.ogg", "Volume": 1.0 } ],
  "Water": "river.ogg", "Lava": "furnace.ogg" }
```

A zone is a rectangle of squares on a level (both corners included); while the player stands in it, its bed replaces the
level's, and the later zone wins where two overlap. Beds crossfade over `FadeSeconds`. The folders are listed again every
five seconds, so a file put in is heard soon. A pack is a mod folder with a `mod.json` (kind `content`, games `["uw1","uw2"]`)
and an `Ambient/uw1/` folder. Kept in `ambient-beds.json` (`On`, `Volume` in per cent).

Touch points: `UWSetupMenu.Pages.cs` (`fBuildSoundPage`) and `UWTextEnglish.Setup.cs` only; the rest is the mod's own folder.

## Settings baked into the build (`Assets/StreamingAssets/CoopDefaults`)

Part of the co-op (`UWCoop/CoopDefaults.cs`): a copy with no `settings.json` or `graphics.json` of its own starts from
these, the settings of the user's host copy on 2026-12-10 without the installation paths, the save folder, the last game
and the window's size and mode. `tools/play_coop.ps1` makes a new copy's `settings.json` from the same file.
