using System;

namespace UWDataImport.UWData
{
	// Co-op: callbacks the co-op layer (Assets/UWCoop) sets; all null in a single-player game.
	public static class UWCoopHooks
	{
		// For a creature (by index): the other machine's player as the creature sees him, or null when the
		// creature's player is the local one.
		public static Func<int, CritterTarget?> RemotePlayerFor;

		// A creature's blow on "the player" (creature index, attack, charge, flank): true when it was handed to
		// the other machine and must not land here.
		public static Func<int, int, int, int, bool> StrikeRemote;

		// A creature's missile (creature index, object id, damage type, pitch, launch sound): true when it flies on
		// the other machine instead.
		public static Func<int, int, int, int, int, bool> LaunchRemote;

		// A creature died by a player's hand (object id, strong individual, dungeon level 1-9), asked before this
		// machine's character gets the experience: true when it must not (the other player gets it instead).
		public static Func<int, bool, int, bool> KillRewarded;

		// The player's hit points reached zero and the game is about to start his death: true when the co-op layer takes
		// it over (the player goes down and can be revived by the other one instead).
		public static Func<bool> PlayerDown;

		// The game was saved into a slot (slot 1-4, the name typed).
		public static Action<int, string> GameSaved;
	}
}
