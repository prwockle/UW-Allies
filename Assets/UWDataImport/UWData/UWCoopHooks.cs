using System;

namespace UWDataImport.UWData
{
	// Co-op: callbacks the co-op layer (Assets/UWCoop) sets; all null in a single-player game.
	public static class UWCoopHooks
	{
		// For a creature (by index): the other machine's player as the creature sees him, or null when the
		// creature's player is the local one.
		public static Func<int, CritterTarget?> RemotePlayerFor;

		// A creature swings at "the player" (creature index, attack, charge, flank, the third of its body the blow comes
		// from): true when its player is the other machine's and the blow reaches him, so it was handed over. The other
		// player has no body in this world for the creature's own probe to meet.
		public static Func<int, int, int, int, int, bool> StrikeRemote;

		// A creature's missile (creature index, object id, damage type, pitch, launch sound): true when it flies on
		// the other machine instead.
		public static Func<int, int, int, int, int, bool> LaunchRemote;

		// A creature died by a player's hand (object id, strong individual, dungeon level 1-9), asked before this
		// machine's character gets the experience: true when it must not (the other player gets it instead).
		public static Func<int, bool, int, bool> KillRewarded;

		// The player's hit points reached zero and the game is about to start his death: true when the co-op layer takes
		// it over (the player goes down and can be revived by the other one instead).
		public static Func<bool> PlayerDown;

		// Whether the second game's own panel is held now (its clicks and keys do not go by the input holds): the player
		// is down - somebody lying on the floor neither uses their things nor casts - or a co-op screen lies over it.
		public static Func<bool> PanelHeld;

		// Whether a co-op screen (the appearance screen) is open: it counts as a screen menu, as the character creation
		// does, so the world, the game's keys and its own menu leave the keys and the pointer to it.
		public static Func<bool> ScreenOpen;

		// The second game put this machine's player in jail; what that did to the world has to happen on the host too.
		public static Action PlayerJailed;

		// The player is about to change level ON PURPOSE (a teleport trap's stairs or pit, Gate Travel, the second game's traps and
		// spells): from level, to level (indexes), and the same change to make again. True when it goes at once; false when the
		// co-op layer holds it - the other player has to agree first - and makes it itself (the third argument) when they do.
		// Deaths, the jail, the Void, conversations' teleports and loading a game do not ask: nobody can refuse those.
		public static Func<int, int, Action, bool> LevelChangeGate;

		// Whether a change of level may go now (always, unless a co-op layer holds it).
		public static bool MayChangeLevel(int piFrom, int piTo, Action pOAgain)
		{
			return piFrom == piTo || LevelChangeGate == null || LevelChangeGate(piFrom, piTo, pOAgain);
		}

		// How far this machine's view stands above the game's (UWWorldScale.EyeHeight with its view offset), in our units,
		// negative below: every player sees from about their figure's eyes (CoopEye, per user 2026-12-08). The camera takes
		// it (UWPlayerTerrain), a raise never through the ceiling. 0: the game's own.
		public static float EyeRaise;

		// This machine shows another machine's world (a client in the host's level): what runs the world by itself, the
		// second game's timer triggers and its characters' schedules, runs there and not here.
		public static Func<bool> WorldRunsElsewhere;

		// A conversation ended and wrote back what it changed (memory, partner, trade): the other machine has to know.
		public static Action<UWConversationSession> ConversationEnded;

		/// <summary>Recoverable missiles (UWMissileRecovery, Assets/MissileRecovery): whether the missile of this flight that its
		/// impact would have destroyed comes through instead (the flight, its item's chance to break on landing). Null: never.
		/// </summary>
		public static Func<UWFlight, int, bool> MissileSpared;

		// Co-op: the same for a missile that is breaking by chance as it comes to rest (its record's number, the chance).
		public static Func<int, int, bool> MissileLandingSpared;

		// Co-op: whether a kept missile that would be launched again for want of a footing lies where it is (its record's number).
		public static Func<int, bool> MissileLiesStill;

		// Co-op: an impact wore a thing in flight (item id, damage, quality class, hit points before, destroyed by it).
		public static Action<int, int, int, int, bool> MissileImpact;

		// The other player's square on this level, null when there is none: a second place the second game's timer
		// triggers count as near.
		public static Func<UWTilePos?> OtherPlayerTile;

		// The other player's body (UWMobileWorld.OtherPlayerIndex) added to a square's bodies (x, y) when it stands there:
		// the scans of the cores that move this machine's player and its creatures (those with a pass test) meet it, so
		// nobody walks through the other player. Adding nothing: nobody else is solid.
		public static Action<int, int, System.Collections.Generic.List<UWMotionBody>> AddOtherPlayer;

		// The host's damage dials (x1.00 is the original): a player's blow on a creature (the amount before the creature's
		// own resistances), and damage to this machine's player (after the armour and the halving, before the proof).
		public static Func<int, int> ScaleDamageDealt;
		public static Func<int, int> ScaleDamageTaken;

		// Heal Other: whether a heal the player casts with the runes goes to the other player standing right in front, and
		// that heal (the hit points rolled, or a full heal) sent to them.
		public static Func<bool> HealGoesToOther;
		public static Action<int, bool> HealOther;

		// The level loader made the object lists' edit object of a new level build, before anything is placed through it.
		public static Action<UWWorldEdit> WorldEditMade;

		// The game was saved into a slot (slot 1-4, the name typed).
		public static Action<int, string> GameSaved;

		// The folder holding the second game's save slots in a copy given slots of its own; null or empty otherwise.
		public static string SecondGameSavegameRoot;

		// The player chose to sleep (in a bedroll, in a bed) - not passing out, not a trap's night: true when the co-op layer
		// takes it over. It asks the other player first and begins the night itself once they agree.
		public static Func<bool, bool, bool> SleepWanted;

		// The night two players sleep at once, while it runs on this machine; null otherwise (UWSleepRules.Sleep).
		public static UWCoopNight Night;

		// THE RACES (CoopRaces, 2026-12-08: goblins and Trilkhai). True: the local player's race cannot put this thing in this
		// place (UWInventoryModel.Fits): the goblins' armour, the Trilkhai's weapons and shields.
		public static Func<UWObject, UWArmorItemMap.BodySlot, bool> CannotEquip;

		// What the race adds to the maximum vitality, at the character's creation and at every level (UWPlayerVitals).
		public static Func<int> MaxHealthBonus;

		// The race's share of the walking speed and of the jump's push, 1 for none (UWPlayerMotion).
		public static Func<float> SpeedFactor;
		public static Func<float> JumpFactor;

		// What the bite adds to a blow without a weapon (UWPlayerAttack.ResolveMelee).
		public static Func<int> UnarmedBonus;

		// Levels were just gained (from, to): a race that grows by itself raises its numbers (CoopTrilkhai), before the new
		// maxima are worked out (UWPlayerVitals).
		public static Action<UWPlayerVitals, int, int> LevelsGained;

		// The local player's class as the screens name it where the race has none of the game's classes, else null.
		public static Func<string> ClassShown;

		/// <summary>The player's swing, shot or cast began (CoopAvatar draws it on the other player's screen): 0 a slash, 1 a bash,
		/// 2 a stab, 3 a missile launched, 4 a spell cast.</summary>
		public static Action<int> PlayerSwing;
	}

	// Co-op: a night two players sleep at once. The host's night runs first and writes down here what it was; the other
	// machine's night then takes the same: the hours, whether it was interrupted, the dream and the dream bits, the clock.
	public sealed class UWCoopNight
	{
		public const int NoDream = -1;

		// The second game's dream plant: the night went into the Ethereal Void.
		public const int VoidDream = -2;

		// False: this night writes down what it was (the host's). True: it takes what is written (the other's).
		public bool Given;

		// The night got past the refusals.
		public bool Slept;

		// The hours before the ambush test and after it (-1: the night ended before).
		public int FirstHours = -1;
		public int RestHours = -1;

		public bool Interrupted;

		// The dream that played (the first game's stage, the second game's dream), NoDream or VoidDream, and the dream bits
		// after the night (the first game's quest flag 37, the second game's record byte 0xF7).
		public int Dream = NoDream;
		public int DreamFlags = -1;

		// The game clock after the night (-1: not given).
		public int Clock = -1;
	}
}
