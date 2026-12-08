using UnityEngine;
using UWDataImport.UWData;

namespace UWCoop
{
    // Following the leader, as DFU Allies' Follow the leader (the client's choice here, -coop-follow): YES answers the host's
    // questions - party rest, a call to their side, the co-op save - with yes by itself once the question has been on screen
    // a moment (so the player sees what was agreed); GLUED also pulls this player to the host's side, by the game's own
    // teleport on the level (CoopSession.GoToPartner, as /goto), whenever they stray farther than the tether
    // (-coop-tether, default 8 squares). The level follow already takes a client to the host's level.
    public sealed class CoopFollow
    {
        // How long a question stands before a follower's yes, and how long between two pulls.
        private const float AnswerAfterSeconds = 1.5f;
        private const float PullEverySeconds = 5f;
        private const float SettleSeconds = 10f;

        private float mfLastPull = -100f;

        // For the log and the tests.
        public int Answered { get; private set; }

        public int Pulled { get; private set; }

        // Whether a question that has stood since pfAskedAt is answered yes now by itself (and counts it).
        public bool AnswersYes(CoopSession pOSession, float pfAskedAt, string psWhat)
        {
            if (pOSession.IsHost || pOSession.Options.Follow == CoopOptions.FollowMode.No || Time.unscaledTime - pfAskedAt < AnswerAfterSeconds)
                return false;

            Answered++;
            Debug.Log("[Coop] follow: answered yes to " + pOSession.PeerName + "'s " + psWhat + " by itself (" + Answered + ")");

            return true;
        }

        public void Tick(CoopSession pOSession)
        {
            if (pOSession.IsHost || pOSession.Options.Follow != CoopOptions.FollowMode.Glued || Time.unscaledTime - mfLastPull < PullEverySeconds)
                return;

            if (!pOSession.InGame || pOSession.Loader == null || !pOSession.HelloOk || !pOSession.PartnerInWorld || !pOSession.Join.InWorld
                || Time.unscaledTime - pOSession.InGameSince < SettleSeconds || pOSession.Remote.Level != pOSession.Loader.CurrentLevelIndex
                || pOSession.Down.IsDown || pOSession.QuestionOpen || pOSession.LookScreen.IsOpen || CoopGame.IsTalking)
                return;

            Vector3 lOHere = pOSession.LocalFeet;
            float lfSquares = Vector2.Distance(new Vector2(lOHere.x, lOHere.z), new Vector2(pOSession.Remote.X, pOSession.Remote.Z)) / UWWorldScale.TileSize;

            if (lfSquares <= pOSession.Options.TetherSquares)
                return;

            mfLastPull = Time.unscaledTime;

            if (!pOSession.GoToPartner(out string lsWhy))
            {
                Debug.Log("[Coop] follow: " + lfSquares.ToString("F1") + " squares from " + pOSession.PeerName + ", not pulled: " + lsWhy);

                return;
            }

            Pulled++;
            CoopGame.Say("You are pulled to " + pOSession.PeerName + "'s side.");
            Debug.Log("[Coop] follow: " + lfSquares.ToString("F1") + " squares from " + pOSession.PeerName + ": pulled to their side (" + Pulled + ")");
        }
    }
}
