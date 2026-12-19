using System;
using System.Globalization;
using UnityEngine.InputSystem;

namespace UWCoop
{
    // Command-line switches. Nothing starts without -coop-host or -coop-join.
    //
    //   -coop-host [port]          listen (default 7777)
    //   -coop-join host[:port]     connect
    //   -coop-name NAME            name shown to the other player
    //   -coop-chatkey KEY          opens the chat line (default Y); Enter sends, Esc cancels
    //   -coop-nohud                no party panel, map mark or status lines over the view (the Network window of the menu bar has the link)
    //   -coop-nosolid              the players walk through each other (they are solid by default)
    //   -coop-follow yes|glued     client, as DFU Allies' Follow the leader: yes answers the host's questions (party rest, a call
    //                              to their side, the co-op save) with yes by itself; glued also pulls this player to the
    //                              host's side whenever they are farther than the tether on one level (default: no)
    //   -coop-tether SQUARES       how far a glued player may stray from the host (default 8)
    //   -coop-damage-dealt X       host, as DFU Allies' co-op rules: the players' blows on creatures do X times the damage
    //                              (0.1 to 10, default 1: the original); the client takes the host's dials
    //   -coop-damage-taken X       host: the players take X times the damage (0.1 to 10, default 1)
    //   -coop-game uw1|uw2         switch to this game of the two at the start (as the menu bar's Game window does)
    //   -coop-saves FOLDER         save slots of this copy's own (two copies on one PC otherwise share the game's four)
    //   -coop-join-wait SECONDS    client: time in the dungeon before it fetches the host's world (default 2)
    //   -coop-downed SECONDS      how long a player stays down before really dying (default 60); "forever" or 0: until
    //                              revived, as long as the other player is there and up
    //   -coop-respawn              host's rule (DFU Allies' Permadeath RESPAWN): a downed player nobody revives wakes again
    //                              instead of dying, at the cost of the game's own resurrection (CoopDowned)
    //   -coop-revivekey KEY        hold it next to a downed player to revive them (default R)
    //   -coop-xp killer           experience for a kill goes to whoever struck the blow (default: both players get it)
    //   -coop-lookkey KEY          opens the appearance screen, how the other player sees this one (default L)
    //   -coop-callkey KEY          calls out to the other player, who hears where from (default Period, the full stop)
    //   -coop-vanitykey KEY        the vanity camera: look at your own character from in front (default Backslash)
    //   -coop-ps1 PATH             the Japanese PlayStation disc (a .cue, .bin or .iso, or a folder holding one; default: the
    //                              PS1 folder of the user folder): the PSX Content Injector makes its mod from it once (faces and
    //                              bodies, offered in the appearance screen); the mod then needs no disc
    //   -coop-ps1-music            with the disc: also makes the mod's music (the first game's pieces 02-07, 10, 11 and 15 as the
    //                              disc arranges them, a level's piece may be one of the extras: two more sequences, the CD's two
    //                              long tracks); it plays while the mod is on in the Mods window (/music psx and /music pc here)
    //   -psx-music-off             start with the mods' music left out (read by CoopModMusic, single player too)
    //   -start-fire                the first game: a campfire a step or two from where a new character starts, added once
    //                              and saved with the level (CoopStartFire; single player and the host)
    //
    //   -coop-companion            client: a windowless second player that takes orders from the other player's chat:
    //                              1 wander about, 2 hunt down every hostile creature on the level (CoopCompanion;
    //                              with -coop-autostart)
    //
    // Test switches (unattended runs, see CoopTest):
    //   -coop-autostart           skip intro, make a character, start
    //   -coop-female               with -coop-autostart: make a woman (default: a man)
    //   -coop-say TEXT             one chat line once both are in
    //   -coop-tele DX,DY           teleport near the other player
    //   -coop-stand X,Y,YAW        this player stands on square X,Y of its level, facing YAW degrees, and shoots the view
    //   -coop-face                 turn to the other player (or the creature)
    //   -coop-creature             go next to the nearest creature
    //   -coop-kill                 with -coop-creature: the host kills it after a while; shots wait for the remains
    //   -coop-fight                with -coop-creature: nearest hostile creature; the host stays, the client goes
    //                              next to it and hits it a few times
    //   -coop-down                 this player's hit points drop to zero 12 s in (goes down)
    //   -coop-jail                 second game, with -coop-down: first note one of the castle's people as the last to hit
    //                              (the death that follows is the jail)
    //   -coop-level N              the host goes to level N at the start (the client follows); creature and down
    //                              scenarios begin once both are there
    //   -coop-swing                second game, with -coop-fight: real swings through the game's own attack code
    //   -coop-autorevive           as if the revive key were held whenever the other player is down and near
    //   -coop-slay                with -coop-fight: the client's third blow kills it (experience goes to the client)
    //   -coop-fight-host           the same with the roles swapped: the host goes, the client stays (control run)
    //   -coop-door                 both go next to the nearest shut door; the host opens it; shots wait for it
    //   -coop-door-client          with -coop-door: the client opens it instead
    //   -coop-slots                the client carries a thing, the host puts a torch down under the freed number
    //   -coop-lever                the client uses a lever and a switch, then the host two others; both log the level
    //   -coop-quests               each player sets quest flags and variables of its own (second game: an X clock too)
    //                              and both log all of them
    //   -coop-talk                 the client talks to the nearest creature with a conversation, gives it a torch as a
    //                              trade would and ends the talk; the host logs that creature
    //   -coop-gate-refuse          with -coop-travel: the client refuses the host's first wish to go (both must stay on level 1);
    //                              the host asks again 6 s later and the client agrees
    //   -coop-travel               second game: the host goes through the blackrock gem's first facet (the Prison Tower)
    //                              the way its trip does; the client must follow and know the world as visited
    //   -coop-party                the host takes a longsword in hand, fights, loses health and is poisoned; the client
    //                              shows the party panel's card (as with the pointer on the face) for the shot
    //   -coop-rest                 both lose half their health; the client asks to sleep, the host says not yet, then
    //                              the client asks again and the host says sleep: both log the shared night
    //   -coop-spawn                the host makes a creature as a trap makes one (a copy of one of the level's); the client
    //                              must make it too
    //   -coop-map                  the client opens its map of the level and logs where the host's mark is drawn
    //   -coop-call                 the host calls out at 8 s, again at 9 s (too soon, not sent) and at 12 s; the client
    //                              logs the calls it heard and what they said
    //   -coop-goto                 the client types /goto 10 s after both stand on one level and logs how far it stood from
    //                              the host before and after
    //   -coop-bring                the host types /bring 10 s after both stand on one level; the client's question is shot
    //                              and answered Go; both log the outcome
    //   -coop-coopsave             the host saves into slot 2 of its save folder; the client's question is shot and answered
    //                              Save (needs -coop-saves on both); both log the outcome
    //   -coop-invisible            this player's pose says invisible, as with the Invisibility spell (the other draws a ghost)
    //   -coop-solid                client, with -coop-tele 1,0 -coop-face: 10 s after both stand on one level, four of the
    //                              game's easy steps forward into the host; logs how many were refused and where it stands
    //   -coop-wipe                 with -coop-coopsave on both: after the co-op save first the client goes down, then the host;
    //                              the host answers the party's question Go back, and both log how they come back
    //   -coop-rules                client, with -coop-creature -coop-fight against a host with damage dials: 8 s in, a plain
    //                              hit of 10 through the game's damage pipeline; logs what it took
    //   -coop-menu                 host: 10 s after both are in one world, the options panel's hold on the game clock for 2 s;
    //                              logs whether the world still runs
    //   -coop-warm                 host: a lit torch on the floor ahead, then shots at light warmth 0, 50 and 100 %
    //                              (PATH_warm0.png ... next to -coop-shot; the warm light mod, Assets/WarmLight)
    //   -coop-effects              host: the effects window opens (the port's own window, the game font menus mod); logs how
    //                              many of its texts are in the game's font; shot PATH_effects.png; then the graphics, sound,
    //                              gameplay and Network windows (PATH_graphics.png ... PATH_network.png)
    //   -coop-music                host: a fight's music asked for with combat music off (the piece must stay), then on (a
    //                              combat theme must come), then off again (the combat music mod, Assets/CombatMusic)
    //   -coop-portraits            client: at the creation chooses the first named face in the portrait grid (shot
    //                              PATH_creation.png); in the game opens the appearance screen, Portrait, the grid shot at
    //                              the top and at the bottom (PATH_portraits1/2.png), chooses the last face, Done
    //   -coop-dwarf                at the creation answers the race question Mountain-folk (shot PATH_race.png and, at the
    //                              portrait question, PATH_creation.png); in the game logs the eye; the other copy logs the
    //                              figure and shoots it from 2 squares (test of the mountain folk, CoopTest)
    //   -coop-levels              10 s in the host changes to level 2 (the client must follow by itself); at 35 s the client
    //                              goes back to level 1 (the host must follow)
    //   -coop-items                both go next to the nearest loose item; the client takes it out of the world and
    //                              later puts a candle there, the way its pickup and drop would
    //   -coop-pace                 walk about: two steps forward, a half turn, two steps, a half turn back (the game's own
    //                              easy-movement steps, from 12 s after the start); the other window sees the walking figure
    //   -coop-burst N              with -coop-shot: N shots 0.4 s apart (PATH_2.png ...), to catch a walking figure
    //   -coop-look SPEC            this player's look for the run instead of the saved one (nothing is saved): comma
    //                              separated - an object id (0x70), a part and its colour (top=200/0/0: the hue in degrees
    //                              or -, then saturation and brightness in the sliders' steps, -20 to 20; parts: skin,
    //                              hair, armor, top, sleeves, legs, boots, trim), a size (short, average, tall) and
    //                              figurebody (the paperdoll shows the figure)
    //   -coop-lookmenu             8 s in the appearance screen opens, steps through its choices and is shot
    //                              (PATH_look.png next to -coop-shot), then closes
    //   -coop-sheet PATH           write a contact sheet of every creature's standing and walking pictures (+ PATH.txt)
    //   -coop-shot PATH           save a screenshot of the game's picture
    //   -coop-shot-delay SECONDS   wait before the shot
    //   -coop-quit SECONDS         quit after this long
    public sealed class CoopOptions
    {
        public enum FollowMode
        {
            No,
            Yes,
            Glued
        }

        public bool Host;
        public int Port = 7777;
        public string JoinHost;
        public string Name = Environment.UserName;
        public Key ChatKey = Key.Y;
        public bool NoHud;
        public bool NoSolid;
        public FollowMode Follow;
        public float TetherSquares = 8f;
        public int DamageDealtPercent = 100;
        public int DamageTakenPercent = 100;
        public bool Rules;
        public bool Menu;

        // -coop-warm, -coop-effects (tests of the two mods beside the co-op, CoopTest).
        public bool Warm;
        public bool Effects;

        // -coop-music (test of the combat music mod, CoopTest).
        public bool Music;
        public bool Portraits;
        public bool Dwarf;

        // -coop-goblin and -coop-trilkhai: the race the character is made as (with -coop-dwarf: the mountain folk).
        public bool Goblin;
        public bool Trilkhai;

        public byte Race => Dwarf ? CoopLook.RaceMountainFolk : Goblin ? CoopLook.RaceGoblin : Trilkhai ? CoopLook.RaceTrilkhai : CoopLook.RaceHuman;

        // -coop-healother (test): the client is hurt, the host casts a heal at it (CoopTest.fHealScenario).
        public bool HealOther;

        // -coop-swingsync (test): the client begins every kind of swing, the host draws its figure's attack (CoopTest.fSwingScenario).
        public bool SwingSync;

        // Proximity voice chat (CoopVoice). -coop-voice: the microphone is on from the start (else the key V asks for it);
        // -coop-voice-ptt: only while the push-to-talk key is held (-coop-voicepushkey, B); -coop-voice-sens 0-100 the input
        // sensitivity (70); -coop-voice-volume 0-100 how loud the other player is (100); -coop-voice-range TILES how far a voice
        // carries (20); -coop-voice-device NAME a part of the microphone's name; -coop-voice-noecho no dungeon echo;
        // -coop-voicetest (test): a 440 Hz tone is the voice, the log says what arrived.
        public bool Voice;
        public bool VoiceTest;
        public bool VoicePushToTalk;
        public bool VoiceEcho = true;
        public Key VoiceKey = Key.V;
        public Key VoicePushKey = Key.B;
        public int VoiceSensitivity = 70;
        public int VoiceVolume = 100;
        public float VoiceRange = 20f;
        public string VoiceDevice;

        // -coop-bring-after SECONDS (test): with -coop-bring, how long after both stand in one world the host types /bring.
        public float BringAfter = 10f;
        public string Game;
        public bool XpKillerOnly;
        public float DownSeconds = 60f;
        public bool Respawn;
        public string SavesFolder;
        public float JoinWait = 2f;
        public bool WorldChange;
        public bool Carry;
        public bool SaveLoad;
        public bool Notes;
        public bool Throw;
        public bool Inspect;
        public bool Shield;
        public bool Arrows;
        public bool Drops;
        public bool Ambient;
        public Key ReviveKey = Key.R;
        public Key LookKey = Key.L;
        public Key CallKey = Key.Period;
        public Key InspectKey = Key.Comma;
        public Key VanityKey = Key.Backslash;
        public CoopLook Look;
        public bool LookMenu;
        public bool DownSelf;
        public bool AutoRevive;

        public bool AutoStart;
        public bool Companion;
        public bool Female;
        public string Say;
        public bool HasTele;
        public bool HasStand;
        public int StandX, StandY, StandYaw;
        public int TeleDx = 2, TeleDy;
        public bool Face;
        public bool Creature;
        public bool Kill;
        public bool Fight;
        public bool FightHost;
        public bool Slay;
        public bool Door;
        public bool DoorByClient;
        public bool Lever;
        public bool Quests;
        public bool Talk;
        public bool Travel;

        // -coop-gate-refuse (test): the level gate's question is answered Not yet the first time (CoopLevelGate).
        public bool GateRefuse;
        public bool Party;
        public bool Rest;
        public bool Spawn;
        public bool Map;
        public bool Call;
        public bool Goto;
        public bool Bring;
        public bool CoopSave;
        public bool Invisible;
        public bool Solid;
        public bool Wipe;
        public bool Slots;
        public bool Items;
        public bool Pace;
        public bool Levels;
        public int Level;
        public bool Swing;
        public bool Jail;
        public int Burst = 1;
        public string SheetPath;
        public string ShotPath;
        public float ShotDelay = 4f;
        public float QuitAfter;

        public bool Requested => Host || JoinHost != null;

        public bool HasTestSwitches => AutoStart || Say != null || HasStand || HasTele || Face || Creature || Kill || Fight || Door || Lever || Quests || Talk || Travel || Party || Rest || Spawn || Map || Call || Goto || Solid || Wipe || Rules || Menu || Warm || Effects || Music || Portraits || Dwarf || Goblin || Trilkhai || HealOther || SwingSync || VoiceTest || Bring || CoopSave || Invisible || Slots || Items || Pace || Levels || DownSelf || AutoRevive || Look != null || LookMenu || WorldChange || Carry || SaveLoad || Notes || Throw || Inspect || Shield || Arrows || Drops || Ambient || SheetPath != null || ShotPath != null || QuitAfter > 0f;

        public static CoopOptions Parse(string[] pyArgs)
        {
            CoopOptions lOOptions = new CoopOptions();

            if (fHas(pyArgs, "-coop-host"))
            {
                lOOptions.Host = true;

                if (int.TryParse(fValue(pyArgs, "-coop-host"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int liPort))
                    lOOptions.Port = liPort;
            }

            string lsJoin = fValue(pyArgs, "-coop-join");

            if (fHas(pyArgs, "-coop-join") && !string.IsNullOrEmpty(lsJoin))
            {
                int liColon = lsJoin.LastIndexOf(':');

                if (liColon > 0 && int.TryParse(lsJoin.Substring(liColon + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int liJoinPort))
                {
                    lOOptions.Port = liJoinPort;
                    lsJoin = lsJoin.Substring(0, liColon);
                }

                lOOptions.JoinHost = lsJoin;
            }

            string lsName = fValue(pyArgs, "-coop-name");

            if (!string.IsNullOrEmpty(lsName))
                lOOptions.Name = lsName;

            string lsKey = fValue(pyArgs, "-coop-chatkey");

            if (!string.IsNullOrEmpty(lsKey) && Enum.TryParse(lsKey, true, out Key leKey))
                lOOptions.ChatKey = leKey;

            lOOptions.NoHud = fHas(pyArgs, "-coop-nohud");
            lOOptions.NoSolid = fHas(pyArgs, "-coop-nosolid");

            string lsFollow = fValue(pyArgs, "-coop-follow");

            if (string.Equals(lsFollow, "yes", StringComparison.OrdinalIgnoreCase))
                lOOptions.Follow = FollowMode.Yes;
            else if (string.Equals(lsFollow, "glued", StringComparison.OrdinalIgnoreCase))
                lOOptions.Follow = FollowMode.Glued;

            lOOptions.DamageDealtPercent = fPercent(fValue(pyArgs, "-coop-damage-dealt"));
            lOOptions.DamageTakenPercent = fPercent(fValue(pyArgs, "-coop-damage-taken"));
            lOOptions.Rules = fHas(pyArgs, "-coop-rules");
            lOOptions.Menu = fHas(pyArgs, "-coop-menu");
            lOOptions.Warm = fHas(pyArgs, "-coop-warm");
            lOOptions.Effects = fHas(pyArgs, "-coop-effects");
            lOOptions.Music = fHas(pyArgs, "-coop-music");
            CoopPs1.Path = fValue(pyArgs, "-coop-ps1");
            CoopPsx.MusicWanted = fHas(pyArgs, "-coop-ps1-music");
            lOOptions.Portraits = fHas(pyArgs, "-coop-portraits");
            lOOptions.Dwarf = fHas(pyArgs, "-coop-dwarf");
            lOOptions.Goblin = fHas(pyArgs, "-coop-goblin");
            lOOptions.Trilkhai = fHas(pyArgs, "-coop-trilkhai");
            lOOptions.HealOther = fHas(pyArgs, "-coop-healother");
            lOOptions.SwingSync = fHas(pyArgs, "-coop-swingsync");
            lOOptions.Voice = fHas(pyArgs, "-coop-voice") || fHas(pyArgs, "-coop-voice-ptt");
            lOOptions.VoiceTest = fHas(pyArgs, "-coop-voicetest");
            lOOptions.VoicePushToTalk = fHas(pyArgs, "-coop-voice-ptt");
            lOOptions.VoiceEcho = !fHas(pyArgs, "-coop-voice-noecho");
            lOOptions.VoiceDevice = fValue(pyArgs, "-coop-voice-device");

            if (Enum.TryParse(fValue(pyArgs, "-coop-voicekey"), true, out Key leVoiceKey))
                lOOptions.VoiceKey = leVoiceKey;

            if (Enum.TryParse(fValue(pyArgs, "-coop-voicepushkey"), true, out Key leVoicePushKey))
                lOOptions.VoicePushKey = leVoicePushKey;

            if (int.TryParse(fValue(pyArgs, "-coop-voice-sens"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int liVoiceSens))
                lOOptions.VoiceSensitivity = Math.Max(0, Math.Min(100, liVoiceSens));

            if (int.TryParse(fValue(pyArgs, "-coop-voice-volume"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int liVoiceVolume))
                lOOptions.VoiceVolume = Math.Max(0, Math.Min(100, liVoiceVolume));

            if (float.TryParse(fValue(pyArgs, "-coop-voice-range"), NumberStyles.Float, CultureInfo.InvariantCulture, out float lfVoiceRange) && lfVoiceRange >= 3f)
                lOOptions.VoiceRange = lfVoiceRange;

            if (float.TryParse(fValue(pyArgs, "-coop-bring-after"), NumberStyles.Float, CultureInfo.InvariantCulture, out float lfBringAfter) && lfBringAfter > 0f)
                lOOptions.BringAfter = lfBringAfter;

            if (float.TryParse(fValue(pyArgs, "-coop-tether"), NumberStyles.Float, CultureInfo.InvariantCulture, out float lfTether) && lfTether >= 1f)
                lOOptions.TetherSquares = lfTether;

            string lsGame = fValue(pyArgs, "-coop-game");

            if (!string.IsNullOrEmpty(lsGame))
                lOOptions.Game = string.Equals(lsGame, "uw2", StringComparison.OrdinalIgnoreCase) ? "uw2" : "uw1";

            lOOptions.SavesFolder = fValue(pyArgs, "-coop-saves");
            lOOptions.WorldChange = fHas(pyArgs, "-coop-world");
            lOOptions.Carry = fHas(pyArgs, "-coop-carry");
            lOOptions.SaveLoad = fHas(pyArgs, "-coop-saveload");
            lOOptions.Notes = fHas(pyArgs, "-coop-notes");
            lOOptions.Throw = fHas(pyArgs, "-coop-throw");

            if (float.TryParse(fValue(pyArgs, "-coop-join-wait"), NumberStyles.Float, CultureInfo.InvariantCulture, out float lfJoinWait) && lfJoinWait >= 0f)
                lOOptions.JoinWait = lfJoinWait;

            lOOptions.DownSelf = fHas(pyArgs, "-coop-down");
            lOOptions.AutoRevive = fHas(pyArgs, "-coop-autorevive");

            string lsDowned = fValue(pyArgs, "-coop-downed");

            // "forever" (or 0): a downed player waits for help as long as it takes (DFU Allies' Permadeath NO).
            if (lsDowned != null && (lsDowned.Equals("forever", StringComparison.OrdinalIgnoreCase) || lsDowned == "0"))
                lOOptions.DownSeconds = float.PositiveInfinity;
            else if (float.TryParse(lsDowned, NumberStyles.Float, CultureInfo.InvariantCulture, out float lfDown) && lfDown > 0f)
                lOOptions.DownSeconds = lfDown;

            lOOptions.Respawn = fHas(pyArgs, "-coop-respawn");

            string lsReviveKey = fValue(pyArgs, "-coop-revivekey");

            if (!string.IsNullOrEmpty(lsReviveKey) && Enum.TryParse(lsReviveKey, true, out Key leReviveKey))
                lOOptions.ReviveKey = leReviveKey;

            string lsLookKey = fValue(pyArgs, "-coop-lookkey");

            if (!string.IsNullOrEmpty(lsLookKey) && Enum.TryParse(lsLookKey, true, out Key leLookKey))
                lOOptions.LookKey = leLookKey;

            string lsVanityKey = fValue(pyArgs, "-coop-vanitykey");

            if (!string.IsNullOrEmpty(lsVanityKey) && Enum.TryParse(lsVanityKey, true, out Key leVanityKey))
                lOOptions.VanityKey = leVanityKey;

            string lsInspectKey = fValue(pyArgs, "-coop-inspectkey");

            if (!string.IsNullOrEmpty(lsInspectKey) && Enum.TryParse(lsInspectKey, true, out Key leInspectKey))
                lOOptions.InspectKey = leInspectKey;

            lOOptions.Inspect = fHas(pyArgs, "-coop-inspect");
            lOOptions.Shield = fHas(pyArgs, "-coop-shield");
            lOOptions.Arrows = fHas(pyArgs, "-coop-arrows");
            lOOptions.Drops = fHas(pyArgs, "-coop-drops");
            lOOptions.Ambient = fHas(pyArgs, "-coop-ambient");

            string lsCallKey = fValue(pyArgs, "-coop-callkey");

            if (!string.IsNullOrEmpty(lsCallKey) && Enum.TryParse(lsCallKey, true, out Key leCallKey))
                lOOptions.CallKey = leCallKey;

            lOOptions.Look = fParseLook(fValue(pyArgs, "-coop-look"));
            lOOptions.LookMenu = fHas(pyArgs, "-coop-lookmenu");
            lOOptions.XpKillerOnly = string.Equals(fValue(pyArgs, "-coop-xp"), "killer", StringComparison.OrdinalIgnoreCase);
            lOOptions.AutoStart = fHas(pyArgs, "-coop-autostart");
            lOOptions.Companion = fHas(pyArgs, "-coop-companion");
            lOOptions.Female = fHas(pyArgs, "-coop-female");
            lOOptions.Say = fValue(pyArgs, "-coop-say");
            lOOptions.Face = fHas(pyArgs, "-coop-face");
            lOOptions.Creature = fHas(pyArgs, "-coop-creature");
            lOOptions.Kill = fHas(pyArgs, "-coop-kill");
            lOOptions.Door = fHas(pyArgs, "-coop-door");
            lOOptions.DoorByClient = fHas(pyArgs, "-coop-door-client");
            lOOptions.Lever = fHas(pyArgs, "-coop-lever");
            lOOptions.Quests = fHas(pyArgs, "-coop-quests");
            lOOptions.Talk = fHas(pyArgs, "-coop-talk");
            lOOptions.Travel = fHas(pyArgs, "-coop-travel");
            lOOptions.GateRefuse = fHas(pyArgs, "-coop-gate-refuse");
            lOOptions.Party = fHas(pyArgs, "-coop-party");
            lOOptions.Rest = fHas(pyArgs, "-coop-rest");
            lOOptions.Spawn = fHas(pyArgs, "-coop-spawn");
            lOOptions.Map = fHas(pyArgs, "-coop-map");
            lOOptions.Call = fHas(pyArgs, "-coop-call");
            lOOptions.Goto = fHas(pyArgs, "-coop-goto");
            lOOptions.Bring = fHas(pyArgs, "-coop-bring");
            lOOptions.CoopSave = fHas(pyArgs, "-coop-coopsave");
            lOOptions.Invisible = fHas(pyArgs, "-coop-invisible");
            lOOptions.Solid = fHas(pyArgs, "-coop-solid");
            lOOptions.Wipe = fHas(pyArgs, "-coop-wipe");
            lOOptions.Slots = fHas(pyArgs, "-coop-slots");
            lOOptions.Items = fHas(pyArgs, "-coop-items");
            lOOptions.Pace = fHas(pyArgs, "-coop-pace");
            lOOptions.Levels = fHas(pyArgs, "-coop-levels");
            lOOptions.Swing = fHas(pyArgs, "-coop-swing");
            lOOptions.Jail = fHas(pyArgs, "-coop-jail");

            if (int.TryParse(fValue(pyArgs, "-coop-level"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int liLevel) && liLevel > 0)
                lOOptions.Level = liLevel;

            if (int.TryParse(fValue(pyArgs, "-coop-burst"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int liBurst) && liBurst > 1)
                lOOptions.Burst = Math.Min(liBurst, 20);
            lOOptions.SheetPath = fValue(pyArgs, "-coop-sheet");
            lOOptions.FightHost = fHas(pyArgs, "-coop-fight-host");
            lOOptions.Slay = fHas(pyArgs, "-coop-slay");
            lOOptions.Fight = fHas(pyArgs, "-coop-fight") || lOOptions.FightHost;
            lOOptions.ShotPath = fValue(pyArgs, "-coop-shot");

            if (float.TryParse(fValue(pyArgs, "-coop-shot-delay"), NumberStyles.Float, CultureInfo.InvariantCulture, out float lfDelay))
                lOOptions.ShotDelay = lfDelay;

            if (float.TryParse(fValue(pyArgs, "-coop-quit"), NumberStyles.Float, CultureInfo.InvariantCulture, out float lfQuit))
                lOOptions.QuitAfter = lfQuit;

            string[] lsStand = (fValue(pyArgs, "-coop-stand") ?? string.Empty).Split(',');

            lOOptions.HasStand = lsStand.Length == 3 && int.TryParse(lsStand[0], out lOOptions.StandX) && int.TryParse(lsStand[1], out lOOptions.StandY)
                && int.TryParse(lsStand[2], out lOOptions.StandYaw);

            string lsTele = fValue(pyArgs, "-coop-tele");

            if (!string.IsNullOrEmpty(lsTele))
            {
                string[] lsParts = lsTele.Split(',');

                if (lsParts.Length == 2 && int.TryParse(lsParts[0], out int liDx) && int.TryParse(lsParts[1], out int liDy))
                {
                    lOOptions.HasTele = true;
                    lOOptions.TeleDx = liDx;
                    lOOptions.TeleDy = liDy;
                }
            }

            return lOOptions;
        }

        // "0x70,top=200/0/0,tall"; null when there is nothing usable.
        private static CoopLook fParseLook(string psSpec)
        {
            if (string.IsNullOrEmpty(psSpec))
                return null;

            CoopLook lOLook = new CoopLook();
            bool lbAny = false;

            foreach (string lsRaw in psSpec.Split(','))
            {
                string lsPart = lsRaw.Trim().ToLowerInvariant();
                int liSize = Array.IndexOf(new[] { "short", "average", "tall" }, lsPart);

                if (liSize >= 0)
                {
                    lOLook.Size = (byte)liSize;
                    lbAny = true;
                }
                else if (lsPart == "figurebody")
                {
                    lOLook.Body = CoopBodies.Figure; // the paperdoll shows the figure
                    lbAny = true;
                }
                else if (lsPart.StartsWith("0x") && ushort.TryParse(lsPart.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort luId))
                {
                    lOLook.ObjectId = luId;
                    lbAny = true;
                }
                else if (lsPart.Contains("="))
                {
                    string[] lsField = lsPart.Split('=');
                    int liPart = 0;

                    while (liPart < CoopColours.Parts && CoopColours.PartName(liPart).ToLowerInvariant() != lsField[0])
                        liPart++;

                    string[] lsValues = lsField[1].Split('/');
                    int liHue = -1, liSaturation = 0, liBrightness = 0;

                    if (liPart >= CoopColours.Parts
                        || (lsValues[0] != "-" && !int.TryParse(lsValues[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out liHue))
                        || (lsValues.Length > 1 && !int.TryParse(lsValues[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out liSaturation))
                        || (lsValues.Length > 2 && !int.TryParse(lsValues[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out liBrightness)))
                        continue;

                    lOLook.Colours[liPart] = new CoopPartColour
                    {
                        Hue = (byte)(liHue < 0 ? 0 : 1 + ((liHue % 360) * CoopColours.HueSteps / 360)),
                        Saturation = (byte)Math.Max(0, Math.Min(CoopColours.LevelSteps, CoopPartColour.Drawn + liSaturation)),
                        Brightness = (byte)Math.Max(0, Math.Min(CoopColours.LevelSteps, CoopPartColour.Drawn + liBrightness))
                    };
                    lbAny = true;
                }
            }

            return lbAny ? lOLook : null;
        }

        private static bool fHas(string[] pyArgs, string psName)
        {
            foreach (string lsArg in pyArgs)
            {
                if (string.Equals(lsArg, psName, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        // Token after the switch; a following switch is no value.
        private static string fValue(string[] pyArgs, string psName)
        {
            for (int liAt = 0; liAt < pyArgs.Length - 1; liAt++)
            {
                if (string.Equals(pyArgs[liAt], psName, StringComparison.OrdinalIgnoreCase))
                    return pyArgs[liAt + 1].StartsWith("-") ? null : pyArgs[liAt + 1];
            }

            return null;
        }

        // A damage dial (a factor, 0.1 to 10) in percent; 100 when there is none.
        private static int fPercent(string psValue)
        {
            if (!float.TryParse(psValue, NumberStyles.Float, CultureInfo.InvariantCulture, out float lfFactor) || float.IsNaN(lfFactor))
                return 100;

            return (int)Math.Round(Math.Min(Math.Max(lfFactor, 0.1f), 10f) * 100f);
        }
    }
}
