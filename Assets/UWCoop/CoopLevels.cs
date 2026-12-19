using UnityEngine;
using UnityEngine.InputSystem;
using UWDataImport.UWData;

namespace UWCoop
{
    // Both players stay on one level, and nobody is moved without their yes. When one of them changes level (stairs, a pit, a
    // teleport trap, a spell), the other is asked a moment later with the question box ("Prw has gone to another level."
    // Follow / Stay). Yes: they go after the other and arrive at their tile. Stay (or no answer in 30 s): they stay where they
    // are, playing on by themselves - the creatures there run their own brains and what they do is not sent to the host
    // (CoopSession.fPuppetGate) - until they type /goto, or both stand on one level again. A player who stays is not asked again
    // for as long as they stay on that level.
    //
    // Who is asked: the level both were last on is the shared one. The player who is no longer on it has moved; the other is
    // asked. If neither is on it any more (both moved at once), the client is asked about the host. Both machines run the same
    // rule, so exactly one of them is asked. Players who never met (a client that has just joined, a loaded game) are not
    // asked: joining the other's world is the yes, and the client goes to where the host is at once.
    public sealed class CoopLevels
    {
        // A level change shows in the pose at once, but the mover's own arrival may still shuffle; wait this long.
        private const float SettleSeconds = 1f;

        // The game refuses a second change within its transition cooldown; try again after this.
        private const float RetrySeconds = 2.5f;

        // No answer in this long counts as staying.
        private const float AnswerSeconds = 30f;

        // A level change that does not come (the game keeps refusing) is given up after this long.
        private const float GoingSeconds = 30f;

        // The tests answer yes by themselves after this long.
        private const float TestAnswerSeconds = 1.5f;

        private enum StateEnum
        {
            Idle,
            Asked,
            Going
        }

        private StateEnum meState = StateEnum.Idle;
        private float mfSplitSince = -1f;
        private float mfNextTry;
        private float mfSince;
        private int miAskedLocal = -1;
        private int miStayLocal = -1;
        private readonly CoopHud.Question mOQuestion = new CoopHud.Question { Yes = "Follow", No = "Stay" };

        public int Shared { get; private set; } = -1;

        // For the log and the tests: levels gone after, questions answered with stay.
        public int Follows { get; private set; }

        public int Stayed { get; private set; }

        public bool QuestionOpen => meState == StateEnum.Asked;

        // The question on screen, null while there is none.
        public CoopHud.Question Question => meState == StateEnum.Asked ? mOQuestion : null;

        public void Reset()
        {
            Shared = -1;
            mfSplitSince = -1f;
            meState = StateEnum.Idle;
            miStayLocal = -1;
        }

        public void Tick(CoopSession pOSession, UWLevelLoader pOLoader)
        {
            if (!pOSession.HelloOk || !pOSession.PartnerInWorld || !pOSession.Join.InWorld || !pOSession.InGame || pOLoader == null || pOLoader.CurrentLevel == null)
            {
                mfSplitSince = -1f;
                meState = StateEnum.Idle;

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
                meState = StateEnum.Idle;
                miStayLocal = -1;

                return;
            }

            if (mfSplitSince < 0f)
                mfSplitSince = Time.unscaledTime;

            // This player moved on by themselves: what they chose about the other level does not hold for this one.
            if (miStayLocal >= 0 && liLocal != miStayLocal)
                miStayLocal = -1;

            switch (meState)
            {
                case StateEnum.Asked:
                    fAsked(pOSession, liLocal);

                    return;

                case StateEnum.Going:
                    if (Time.unscaledTime - mfSince > GoingSeconds)
                    {
                        meState = StateEnum.Idle;
                        miStayLocal = liLocal;
                        CoopGame.Say("* You could not go after " + pOSession.PeerName + ". /goto tries again.");
                        Debug.Log("[Coop] level follow: gave up going to level " + (liRemote + 1));
                    }
                    else if (Time.unscaledTime >= mfNextTry)
                        fTravel(pOSession, pOLoader, liLocal, liRemote);

                    return;
            }

            if (Time.unscaledTime - mfSplitSince < SettleSeconds || liLocal == miStayLocal)
                return;

            bool lbIAmAsked;

            if (Shared >= 0 && liLocal == Shared)
                lbIAmAsked = true;
            else if (Shared >= 0 && liRemote == Shared)
                lbIAmAsked = false;
            else
                lbIAmAsked = !pOSession.IsHost;

            if (!lbIAmAsked)
                return;

            // Players who never met: the client goes where the host is, without a question.
            if (Shared < 0)
            {
                fBegin(StateEnum.Going);
                Debug.Log("[Coop] " + pOSession.PeerName + " is on level " + (liRemote + 1) + " (this player on " + (liLocal + 1) + "), they never met: going there");

                return;
            }

            // Not while something else has this player's screen or they cannot answer; the question comes when it can.
            if (pOSession.QuestionOpen || pOSession.LookScreen.IsOpen || pOSession.Down.IsDown || CoopGame.IsTalking)
                return;

            meState = StateEnum.Asked;
            mfSince = Time.unscaledTime;
            miAskedLocal = liLocal;
            mOQuestion.Text = pOSession.PeerName + " has gone to another level.";
            CoopGame.Say(pOSession.PeerName + " has gone to another level. Enter: follow, Esc: stay.");
            Debug.Log("[Coop] " + pOSession.PeerName + " is on level " + (liRemote + 1) + " (this player on " + (liLocal + 1) + "): the question is on screen");
        }

        // The question is open: the keys and clicks, the test's yes, and the waits running out.
        private void fAsked(CoopSession pOSession, int piLocal)
        {
            // Both on one level again is handled by Tick; this player went somewhere else by themselves, or cannot answer.
            if (piLocal != miAskedLocal || pOSession.Down.IsDown)
            {
                meState = StateEnum.Idle;
                Debug.Log("[Coop] level follow: the question lapsed");

                return;
            }

            if (Time.unscaledTime - mfSince > AnswerSeconds)
            {
                Debug.Log("[Coop] level follow: the question went unanswered");
                Choose(pOSession, false);

                return;
            }

            if (pOSession.Follow.AnswersYes(pOSession, mfSince, "level change")
                || (pOSession.Options.HasTestSwitches && Time.unscaledTime - mfSince > TestAnswerSeconds))
            {
                Choose(pOSession, true);

                return;
            }

            if (CoopSession.IsTypingChat)
                return;

            // Enter or a click on Follow: follow; Escape or a click on Stay: stay.
            Keyboard lOKeyboard = Keyboard.current;
            int liChoice = -1;

            if (lOKeyboard != null && (lOKeyboard.enterKey.wasPressedThisFrame || lOKeyboard.numpadEnterKey.wasPressedThisFrame))
                liChoice = 0;
            else if (UWBack.Takes(UWBackOwner.CharacterCreation))
                liChoice = 1;
            else if (UWScreenUi.WasLeftClicked())
                liChoice = pOSession.Hud.AskPointed;

            if (liChoice >= 0)
                Choose(pOSession, liChoice == 0);
        }

        // The answer to the question (the keys, a click, the wait, or a test).
        public bool Choose(CoopSession pOSession, bool pbFollow)
        {
            if (meState != StateEnum.Asked)
                return false;

            if (pbFollow)
            {
                fBegin(StateEnum.Going);
                Debug.Log("[Coop] level follow: answered follow");

                return true;
            }

            meState = StateEnum.Idle;
            miStayLocal = miAskedLocal;
            Stayed++;
            CoopGame.Say("You stay here. /goto takes you to " + pOSession.PeerName + ".");
            Debug.Log("[Coop] level follow: answered stay");

            return true;
        }

        // /goto while the other player is on another level: go after them now, without a question.
        public bool GoNow(CoopSession pOSession, out string psWhy)
        {
            psWhy = null;

            if (!pOSession.InGame || pOSession.Loader == null || !pOSession.HelloOk || !pOSession.PartnerInWorld || !pOSession.Join.InWorld)
                psWhy = (pOSession.PeerName.Length > 0 ? pOSession.PeerName : "Nobody") + " is not in the dungeon with you.";
            else if (pOSession.Down.IsDown)
                psWhy = "Not while you are down.";
            else if (pOSession.Remote.Level == pOSession.Loader.CurrentLevelIndex)
                psWhy = pOSession.PeerName + " is on this level.";

            if (psWhy != null)
                return false;

            fBegin(StateEnum.Going);
            Debug.Log("[Coop] level follow: /goto after " + pOSession.PeerName + " to level " + (pOSession.Remote.Level + 1));

            return true;
        }

        private void fBegin(StateEnum peState)
        {
            meState = peState;
            mfSince = Time.unscaledTime;
            mfNextTry = 0f;
            miStayLocal = -1;
        }

        private void fTravel(CoopSession pOSession, UWLevelLoader pOLoader, int piLocal, int piRemote)
        {
            mfNextTry = Time.unscaledTime + RetrySeconds;

            UWTilePos lOTile = UWTileQueries.WorldToTile(pOSession.Remote.X, pOSession.Remote.Z);

            Follows++;
            Debug.Log("[Coop] " + pOSession.PeerName + " is on level " + (piRemote + 1) + " (this player on " + (piLocal + 1) + "): following to tile ("
                + lOTile.X + "," + lOTile.Y + ")");
            pOLoader.TravelTo(piRemote, lOTile.X, lOTile.Y);
        }
    }
}
