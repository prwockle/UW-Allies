using UnityEngine;
using UWDataImport.UWData;

namespace UWCoop
{
    // Both players stay on one level. When one of them changes level (stairs, a pit, a teleport trap, a spell), the other
    // goes after them a moment later and arrives at their tile. A change the player makes on purpose is held until the other
    // player has agreed to it (CoopLevelGate), so this follow only carries out what both agreed to - and the changes nobody
    // can refuse (a death, the jail, the Void, a loaded game, the first meeting of a joining client).
    //
    // Who goes after whom: the level both were last on is the shared one. The player who is no longer on it has moved; the
    // other follows. If neither is on it any more (both moved at once) or they never met, the client follows the host.
    // Both machines run the same rule, so exactly one of them follows.
    public sealed class CoopLevels
    {
        // A level change shows in the pose at once, but the mover's own arrival may still shuffle; wait this long.
        private const float SettleSeconds = 1f;

        // The game refuses a second change within its transition cooldown; try again after this.
        private const float RetrySeconds = 2.5f;

        private float mfSplitSince = -1f;
        private float mfNextTry;

        public int Shared { get; private set; } = -1;

        public int Follows { get; private set; }

        public void Reset()
        {
            Shared = -1;
            mfSplitSince = -1f;
        }

        public void Tick(CoopSession pOSession, UWLevelLoader pOLoader)
        {
            if (!pOSession.HelloOk || !pOSession.PartnerInWorld || !pOSession.Join.InWorld || !pOSession.InGame || pOLoader == null || pOLoader.CurrentLevel == null)
            {
                mfSplitSince = -1f;

                return;
            }

            int liLocal = pOLoader.CurrentLevelIndex;
            int liRemote = pOSession.Remote.Level;

            if (liLocal == liRemote)
            {
                if (Shared != liLocal)
                    Debug.Log("[Coop] both players are on level " + (liLocal + 1));

                Shared = liLocal;
                mfSplitSince = -1f;

                return;
            }

            if (mfSplitSince < 0f)
                mfSplitSince = Time.unscaledTime;

            if (Time.unscaledTime - mfSplitSince < SettleSeconds || Time.unscaledTime < mfNextTry)
                return;

            bool lbIFollow;

            if (Shared >= 0 && liLocal == Shared)
                lbIFollow = true;
            else if (Shared >= 0 && liRemote == Shared)
                lbIFollow = false;
            else
                lbIFollow = !pOSession.IsHost;

            if (!lbIFollow)
                return;

            mfNextTry = Time.unscaledTime + RetrySeconds;

            UWTilePos lOTile = UWTileQueries.WorldToTile(pOSession.Remote.X, pOSession.Remote.Z);

            Follows++;
            Debug.Log("[Coop] " + pOSession.PeerName + " is on level " + (liRemote + 1) + " (this player on " + (liLocal + 1) + "): following to tile ("
                + lOTile.X + "," + lOTile.Y + ")");
            pOLoader.TravelTo(liRemote, lOTile.X, lOTile.Y);
        }
    }
}
