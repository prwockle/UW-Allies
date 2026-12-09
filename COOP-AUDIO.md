# Voice acting and ambient audio: how viable (assessed 2026-12-09)

Asked by the user on 2026-12-09: "let me know how viable it would be to add voice acting and ambient background audio to
different areas". Nothing is built; this is what the port's code and the games' data say. Short answer: **both are
viable, the engine side of each is small, and the cost is in making the sound** - a lot of it for voices, a little for
ambience.

## What the port already has

- **A recordings mechanism to copy.** `UWMusicRecordings` / `UWMusicRecordingPlayer`: files named by a game's own numbers in
  a folder per game (`UW1/Music/01.ogg`), Ogg Vorbis or WAV, played through `UnityWebRequestMultimedia`, with the old way as
  the fallback. The co-op's PlayStation music (`CoopPs1Music`) already plugs into it. Voice lines and ambient beds would be
  the same shape (`Voice/`, `Ambient/` beside `Music/`).
- **Speech for cutscenes in the second game.** `UWCutsceneRunner.StartSpeech` plays a `BSPnn.VOC` recording with its
  subtitle (`SubtitlesWithSpeech`). The first game has no recorded speech that I found.
- **A looping effect already**, the water the swimmer hears (`StartHeldEffect`), and `UWAudioService.PlayEffectAt` for a sound
  at a place with the original's distance attenuation.
- **My own voice chat** (`CoopVoice`) is a streamed clip on an `AudioSource` of its own, positional by a few lines of code, with
  a low-pass filter and a reverb filter and a wall count between two points on the level's own tiles. That is everything
  a positional ambient bed or a spoken NPC would need on the Unity side.

## Voice acting

**Where the lines are.** Every line a conversation says is `UWConversationSession.Say(text)`, called from
`fGetConversationString(StringBlock, number)`: a (block, string) pair names it in both games, and the second game's
session has the same shape. A hook beside `UWCoopHooks.ConversationEnded` (`NpcSaid(block, number, text, creature)`) would
let a small player look for `Voice/UW1/0E05_0012.ogg` and play it as the line is shown, cutting it when the next line starts.

**How much there is** (counted from the games' own `STRINGS.PAK`, 2026-12-09):

| | conversation blocks | strings | words | at 150 words a minute |
|---|---|---|---|---|
| Ultima Underworld | 82 | 4,636 | about 46,000 | about 5 hours |
| Ultima Underworld II | 107 | 7,506 | about 84,000 | about 9 hours |

The strings are both sides of every talk (the NPC's lines and the player's answers) and nobody hears all of them in one
play, but a recording has to cover them all. About 55 MB (first game) and 100 MB (second game) as 24 kbit/s Ogg.

**Three ways to make them**

1. **Synthesized ahead of time, a voice per speaker.** A local open-source neural synthesizer (Piper is the one I know; most
   such engines run faster than real time on a CPU; the licence of the engine and of each voice must be checked first) turns the 4,636 or 7,506 strings into files in minutes to an hour; the
   speaker is the conversation's creature (one voice per NPC, picked by sex and kind). Quality is audiobook-flat, with no
   acting, but it is uniform and free of licence problems if the voice's licence allows it. A script gives the problems
   up front: a line that holds a placeholder (the player's name, a number, a remembered item) cannot be rendered in advance
   as it is shown, so those lines (a few hundred) are rendered with a stand-in or skipped.
2. **Recorded by people.** Best result; 5 to 9 hours of finished lines is a real production. What the co-op layer can do for
   it is export the script: one file with block, string, the speaker, the text, and the game's own context for each line.
3. **Synthesized while playing.** The line as shown, placeholders filled, spoken by the system's voice. Nothing to store, and it
   works for lines of any translation (the port has languages) - but the quality is that of the voices the player's
   Windows has, they differ from machine to machine, and nothing of it works off Windows without more libraries.

**Work on the engine side:** about a day: the hook, the player (reuse the music player's file loading), the folder, a setting for
volume and "voices on/off", a "skip the line" rule so a spoken line does not hold the player back (the text stays on
screen and the next click goes on), an NPC-positional option for the lines the host's world speaks. Co-op needs nothing:
a talk is each player's own, and the other player's "talking" state already shows. If the other player stands near, hearing
the NPC through the voice chat's positional playback would be one more small step.

**Risks.** Placeholders and variants (above). A recorded pack follows the game's own text, so
it is the user's own pack to use, and sharing one needs the voices' licences and the rights to the game's text looked at; nothing of the game's own files would ever ship. Lip
movement does not exist (portraits are still pictures), so a voice is heard only, and a line's length varies with the
actor, so the game's own pace (the text appears at once) is the pace.

## Ambient background audio, per area

**What the games have:** music and sound effects on events only; no ambient beds at all (the held water loop is the one
exception). So everything here is new content, and no choice of the original's is changed by adding it.

**Where "area" can come from**

- **The level.** Nine levels in the first game, the second game's castle and its worlds: a bed per level
  (`Ambient/UW1/level03.ogg`), crossfaded as the level changes (the co-op already knows when each player does).
  The simplest thing, and most of the value.
- **The surface under and around the player.** The port knows the terrain: water, lava, the tile textures. "Near water" or
  "near lava" within a few tiles would start a loop (a drip, a rush, a crackle) at the nearest such tile, positional, with
  the level's own tile data deciding. No data file needed.
- **Hand-drawn zones.** A small `zones.json` per level (rectangles of tiles, each with a bed and a volume): the Abyss's
  chambers, the lizard-men's caves, the crypts, the prison's drip. Cheap to write for the first game's nine levels.
- **Where co-op comes in:** nothing travels over the wire. Each machine plays the beds of where its own player stands; a
  bed is not shared (the other player's place is not what you should hear).

**Work on the engine side:** about a day: a small `UWAmbientBeds` (a few `AudioSource`s, one per bed, looped, crossfaded by
the player's level, tile and what is near), the folder, the setting, volume by the music's or the effects' slider.
The one real design question is mixing: a bed under the music and under the effects (the effects are on a digital channel of
their own in the second game), which is a matter of a volume (low) not of code.

**Making the sound:** a few minutes of seamless loop per level is enough if it is quiet. Sources: recorded or generated (a
generator such as a diffusion audio model, with its licence checked), a free sound library with a licence that allows
redistribution (CC0 is clean), or the PlayStation disc's CD audio tracks which the co-op already extracts (they are music,
not ambience, and not shareable). The pack would ship separately from the port, as the user's own, because of licences.

## What I would do first

1. Ambient beds by level plus water and lava loops (the smallest thing that is heard in every minute of play), with the folder
   and the setting.
2. The export of the conversation script (block, string, speaker, text) and the playback hook, with files named by block and
   string, so any voice pack - synthesized or recorded - drops in. The synthesized pack is a separate tool the user runs, not
   part of the game.
3. Only then a decision on live synthesis.
