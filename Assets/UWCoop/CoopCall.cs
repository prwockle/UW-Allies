using UnityEngine;
using UnityEngine.InputSystem;
using UWDataImport.UWData;

namespace UWCoop
{
    // Calling out to the other player, as DFU Allies' whistle calls the party together. A key (Options.CallKey, the full
    // stop by default) sends a call; the other player hears the game's chime (the intro's, SOUNDS.DAT 17) and reads in the
    // message scroll where it came from: the compass direction and how many squares away, or that it came from a level above
    // or below, or from another world of the second game. Nobody is moved; it only tells where. One call every two seconds
    // at most, so a held key does not ring on. On the same level the caller's name and distance also stand in the view for
    // a few seconds (CoopFlare), over them or at the view's edge on their side.
    public sealed class CoopCall
    {
        private const float Pause = 2f;

        public const float FlareSeconds = 6f;

        // Until when (the unscaled clock) the last heard call's flare stands.
        public float FlareUntil { get; private set; } = -1f;

        // Closer than this the caller stands beside the listener.
        private const float BesideSquares = 1.5f;

        private static readonly string[] Directions = { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" };

        private float mfLastSent = -Pause;

        // For the log and the tests.
        public int Sent { get; private set; }

        public int Heard { get; private set; }

        public string LastHeard { get; private set; } = string.Empty;

        // The key, each frame in the dungeon (not while typing, nor over a screen of the game's or the co-op's).
        public void Tick(CoopSession pOSession, bool pbKeyAllowed)
        {
            Keyboard lOKeyboard = Keyboard.current;

            if (pbKeyAllowed && lOKeyboard != null && lOKeyboard[pOSession.Options.CallKey].wasPressedThisFrame)
                Send(pOSession);
        }

        // Calls out; false when not connected or too soon after the last call.
        public bool Send(CoopSession pOSession)
        {
            if (!pOSession.HelloOk || !pOSession.SameGame || Time.unscaledTime - mfLastSent < Pause)
                return false;

            if (!pOSession.Net.Send(CoopProtocol.EncodeCall()))
                return false;

            mfLastSent = Time.unscaledTime;
            Sent++;
            CoopGame.Say("You call out to " + pOSession.PeerName + ".");
            Debug.Log("[Coop] call: called out to " + pOSession.PeerName);

            return true;
        }

        // The other player called: the chime, and where from.
        public void OnCall(CoopSession pOSession)
        {
            Heard++;
            LastHeard = Where(pOSession);
            FlareUntil = Time.unscaledTime + FlareSeconds;
            UWAudioService.PlayEffect(UWSoundEffectId.Chime);
            CoopGame.Say(LastHeard);
            Debug.Log("[Coop] call: heard " + pOSession.PeerName + ": " + LastHeard);
        }

        // "NAME calls out from the north-east, 12 squares away." and the like.
        public static string Where(CoopSession pOSession)
        {
            string lsName = pOSession.PeerName.Length > 0 ? pOSession.PeerName : "Someone";

            if (!pOSession.PartnerInWorld || pOSession.Loader == null)
                return lsName + " calls out from far away.";

            int liHere = pOSession.Loader.CurrentLevelIndex;
            int liThere = pOSession.Remote.Level;

            if (liThere != liHere)
            {
                if (CoopGame.IsUw2 && liThere / UWScheduleRulesUw2.LevelsPerWorld != liHere / UWScheduleRulesUw2.LevelsPerWorld)
                    return lsName + " calls out from another world.";

                // Level indices count downward: the first level is the top one.
                return lsName + " calls out from " + (liThere < liHere ? "a level above." : "a level below.");
            }

            Vector3 lOHere = pOSession.LocalFeet;
            float lfEast = pOSession.Remote.X - lOHere.x;
            float lfNorth = pOSession.Remote.Z - lOHere.z;
            float lfSquares = Mathf.Sqrt((lfEast * lfEast) + (lfNorth * lfNorth)) / UWWorldScale.TileSize;

            if (lfSquares < BesideSquares)
                return lsName + " calls out right beside you.";

            // North is up the map (+Z), east to its right (+X).
            float lfDegrees = Mathf.Atan2(lfEast, lfNorth) * Mathf.Rad2Deg;
            int liDirection = ((Mathf.RoundToInt(lfDegrees / 45f) % 8) + 8) % 8;
            int liSquares = Mathf.RoundToInt(lfSquares);

            return lsName + " calls out from the " + Directions[liDirection] + ", " + liSquares + (liSquares == 1 ? " square" : " squares") + " away.";
        }
    }
}
