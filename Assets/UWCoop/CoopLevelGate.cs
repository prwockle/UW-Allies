using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UWDataImport.UWData;

namespace UWCoop
{
    // NOBODY CHANGES LEVEL WITHOUT THE OTHER (per user 2026-12-19): the two players share one level, and the world is fed for one
    // level at a time, so a player who stayed behind would play alone in a world nothing is fed to. A change of level the player
    // makes on purpose (stairs, a pit or a teleport trap, Gate Travel, the second game's traps and spells) is therefore HELD at
    // the moment it would happen (UWCoopHooks.LevelChangeGate): the other player is asked with the question box ("Prw wants to go
    // to another level." Go / Not yet). Their yes lets the change happen - the level follow (CoopLevels) then brings them after
    // - and their no, a busy answer, or no answer in 30 s leaves BOTH where they are; the one who asked is told why.
    //
    // Not asked: what nobody can refuse (a death and what follows it, the jail, the Void, a conversation's teleport, a loaded
    // game, a joining client's first meeting with the host - they go through the loader, not the world's entry points) and a
    // change while the other player is not here to ask (not connected, not in the host's world yet, on another level already).
    public sealed class CoopLevelGate
    {
        private const float WaitSeconds = 32f;
        private const float AnswerSeconds = 30f;

        // The tests answer yes by themselves after this long.
        private const float TestAnswerSeconds = 1.5f;

        // After a refusal the trigger the player still stands on may fire again: that is not asked about again for this long.
        private const float QuietSeconds = 4f;

        // The player who asked has to be still about where they asked when the yes comes, or the change is dropped.
        private const float StayWithinTiles = 2f;

        public enum Answer : byte
        {
            Go = 0,
            NotYet = 1,
            Busy = 2,
            Down = 3,
            Talking = 4,
            NoAnswer = 5
        }

        private enum StateEnum
        {
            Idle,
            Asking,
            Asked
        }

        private StateEnum meState = StateEnum.Idle;
        private float mfSince;
        private float mfQuietUntil;
        private bool mbPassing;
        private bool mbTestRefused;
        private Action mOHeld;
        private Vector3 mOAskedAt;
        private readonly CoopHud.Question mOQuestion = new CoopHud.Question { Yes = "Go", No = "Not yet" };

        // For the log and the tests.
        public int Allowed { get; private set; }

        public int Refused { get; private set; }

        public Answer LastAnswer { get; private set; } = Answer.NoAnswer;

        public bool QuestionOpen => meState == StateEnum.Asked;

        public bool Asking => meState == StateEnum.Asking;

        // The question on screen, null while there is none.
        public CoopHud.Question Question => meState == StateEnum.Asked ? mOQuestion : null;

        public void Reset()
        {
            meState = StateEnum.Idle;
            mOHeld = null;
        }

        // UWCoopHooks.LevelChangeGate: this player is about to change level on purpose (from level, to level, the same change to
        // make again). True: it goes at once. False: it is held here and made (pOAgain) when the other player has agreed.
        public bool Gate(CoopSession pOSession, int piFrom, int piTo, Action pOAgain)
        {
            if (mbPassing)
                return true;

            // Nobody to ask: alone, not yet in the host's world, or already apart.
            if (!pOSession.HelloOk || !pOSession.PartnerInWorld || !pOSession.Join.InWorld || !pOSession.InGame || pOSession.Loader == null
                || pOSession.Remote.Level != piFrom)
                return true;

            if (meState == StateEnum.Asking || Time.unscaledTime < mfQuietUntil)
                return false;

            if (meState == StateEnum.Asked)
            {
                mfQuietUntil = Time.unscaledTime + QuietSeconds;
                CoopGame.Say("* Answer " + pOSession.PeerName + "'s question first.");

                return false;
            }

            meState = StateEnum.Asking;
            mfSince = Time.unscaledTime;
            mOHeld = pOAgain;
            mOAskedAt = pOSession.LocalFeet;
            fSend(pOSession, CoopProtocol.LevelGateKind.Ask, Answer.Go, piTo);
            CoopGame.Say("You wait for " + pOSession.PeerName + " to agree to go to another level.");
            Debug.Log("[Coop] level gate: held the change from level " + (piFrom + 1) + " to " + (piTo + 1) + ", asked " + pOSession.PeerName);

            return false;
        }

        public void OnMessage(CoopSession pOSession, CoopProtocol.LevelGateMessage pOMessage)
        {
            string lsPeer = pOSession.PeerName;

            switch (pOMessage.Kind)
            {
                case CoopProtocol.LevelGateKind.Ask:
                    // Both asked at once: the host's wish goes first, the client's is dropped (it is asked again by the next step).
                    if (meState == StateEnum.Asking && !pOSession.IsHost)
                    {
                        meState = StateEnum.Idle;
                        mOHeld = null;
                        mfQuietUntil = Time.unscaledTime + QuietSeconds;
                        CoopGame.Say(lsPeer + " goes first.");
                    }

                    if (meState != StateEnum.Idle)
                    {
                        fSend(pOSession, CoopProtocol.LevelGateKind.Answer, Answer.Busy, 0);
                        Debug.Log("[Coop] level gate: " + lsPeer + " asks, answered Busy at once");

                        return;
                    }

                    Answer leCannot = fCannot(pOSession);

                    if (leCannot != Answer.Go)
                    {
                        fSend(pOSession, CoopProtocol.LevelGateKind.Answer, leCannot, 0);
                        Debug.Log("[Coop] level gate: " + lsPeer + " asks, answered " + leCannot + " at once");

                        return;
                    }

                    // Not on one level already: nothing to hold on this side.
                    if (pOSession.Loader == null || pOSession.Remote.Level != pOSession.Loader.CurrentLevelIndex)
                    {
                        fSend(pOSession, CoopProtocol.LevelGateKind.Answer, Answer.Go, 0);

                        return;
                    }

                    meState = StateEnum.Asked;
                    mfSince = Time.unscaledTime;
                    mOQuestion.Text = lsPeer + " wants to go to another level.";
                    CoopGame.Say(lsPeer + " wants to go to another level. Enter: go, Esc: not yet.");
                    Debug.Log("[Coop] level gate: " + lsPeer + " wants to go to level " + (pOMessage.Level + 1) + ", the question is on screen");
                    break;

                case CoopProtocol.LevelGateKind.Answer:
                    if (meState != StateEnum.Asking)
                        return;

                    meState = StateEnum.Idle;
                    LastAnswer = (Answer)pOMessage.Answer;
                    Debug.Log("[Coop] level gate: " + lsPeer + " answered " + LastAnswer);

                    if (LastAnswer == Answer.Go)
                    {
                        fMakeTheChange(pOSession);

                        return;
                    }

                    Refused++;
                    mOHeld = null;
                    mfQuietUntil = Time.unscaledTime + QuietSeconds;
                    CoopGame.Say(fSaid(LastAnswer, lsPeer));
                    break;

                case CoopProtocol.LevelGateKind.Cancel:
                    if (meState == StateEnum.Asked)
                    {
                        meState = StateEnum.Idle;
                        Debug.Log("[Coop] level gate: " + lsPeer + " stopped waiting");
                    }

                    break;
            }
        }

        // The yes came: the held change is made now - unless this player moved away from where they asked (the stairs they
        // stood on) or went down meanwhile.
        private void fMakeTheChange(CoopSession pOSession)
        {
            Action lOAgain = mOHeld;

            mOHeld = null;

            if (lOAgain == null)
                return;

            Vector3 lOHere = pOSession.LocalFeet;
            float lfAway = Vector2.Distance(new Vector2(lOHere.x, lOHere.z), new Vector2(mOAskedAt.x, mOAskedAt.z)) / UWWorldScale.TileSize;

            if (pOSession.Down.IsDown || (pOSession.HasLocal && lfAway > StayWithinTiles))
            {
                CoopGame.Say("You moved away: no change of level.");
                Debug.Log("[Coop] level gate: the yes came, but this player is " + lfAway.ToString("F1") + " squares from where they asked");

                return;
            }

            Allowed++;
            mbPassing = true;

            try
            {
                lOAgain();
            }
            finally
            {
                mbPassing = false;
            }
        }

        // Every frame: the question's keys and clicks, the test's yes, and the waits running out.
        public void Tick(CoopSession pOSession)
        {
            if (meState == StateEnum.Idle)
                return;

            float lfAge = Time.unscaledTime - mfSince;
            bool lbTogether = pOSession.HelloOk && pOSession.PartnerInWorld && pOSession.InGame;

            if (meState == StateEnum.Asking)
            {
                if (!lbTogether || pOSession.Down.IsDown || lfAge > WaitSeconds)
                {
                    meState = StateEnum.Idle;
                    mOHeld = null;
                    mfQuietUntil = Time.unscaledTime + QuietSeconds;
                    fSend(pOSession, CoopProtocol.LevelGateKind.Cancel, Answer.Go, 0);

                    if (lbTogether && !pOSession.Down.IsDown)
                        CoopGame.Say(fSaid(Answer.NoAnswer, pOSession.PeerName));

                    Debug.Log("[Coop] level gate: stopped waiting for " + pOSession.PeerName);
                }

                return;
            }

            if (!lbTogether || pOSession.Down.IsDown || lfAge > AnswerSeconds)
            {
                Answer leAnswer = pOSession.Down.IsDown ? Answer.Down : lbTogether ? Answer.NoAnswer : Answer.Busy;

                meState = StateEnum.Idle;
                fSend(pOSession, CoopProtocol.LevelGateKind.Answer, leAnswer, 0);
                Debug.Log("[Coop] level gate: the question went unanswered (" + leAnswer + ")");

                return;
            }

            // -coop-gate-refuse: a test says not yet to the first wish and yes to the next.
            if (pOSession.Options.GateRefuse && !mbTestRefused && lfAge > TestAnswerSeconds)
            {
                mbTestRefused = true;
                Choose(pOSession, false);

                return;
            }

            if (pOSession.Follow.AnswersYes(pOSession, mfSince, "wish to go to another level")
                || (pOSession.Options.HasTestSwitches && lfAge > TestAnswerSeconds))
            {
                Choose(pOSession, true);

                return;
            }

            if (CoopSession.IsTypingChat)
                return;

            // Enter or a click on Go: go; Escape or a click on Not yet: not yet.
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

        // The answer to the other player's wish (the keys, a click, or a test).
        public bool Choose(CoopSession pOSession, bool pbGo)
        {
            if (meState != StateEnum.Asked)
                return false;

            meState = StateEnum.Idle;

            if (!pbGo)
            {
                fSend(pOSession, CoopProtocol.LevelGateKind.Answer, Answer.NotYet, 0);
                Debug.Log("[Coop] level gate: answered not yet");

                return true;
            }

            // Asked again now: some seconds may have passed since the question came.
            Answer leMine = fCannot(pOSession);

            fSend(pOSession, CoopProtocol.LevelGateKind.Answer, leMine, 0);
            Debug.Log("[Coop] level gate: answered go" + (leMine == Answer.Go ? string.Empty : ", but " + leMine));

            return true;
        }

        // The notice while this player waits for the answer.
        public void Overlay(CoopSession pOSession, System.Collections.Generic.List<string> pOLines)
        {
            if (meState == StateEnum.Asking)
                pOLines.Add("Waiting for " + pOSession.PeerName + "...");
        }

        private static Answer fCannot(CoopSession pOSession)
        {
            if (!pOSession.InGame || pOSession.LookScreen.IsOpen || pOSession.QuestionOpen)
                return Answer.Busy;

            if (pOSession.Down.IsDown)
                return Answer.Down;

            if (CoopGame.IsTalking)
                return Answer.Talking;

            return Answer.Go;
        }

        private static string fSaid(Answer peAnswer, string psPeer)
        {
            switch (peAnswer)
            {
                case Answer.NotYet: return psPeer + " is not ready to go yet. You stay.";
                case Answer.Down: return psPeer + " is down. You stay.";
                case Answer.Talking: return psPeer + " is talking with someone. You stay.";
                case Answer.NoAnswer: return psPeer + " did not answer. You stay.";
                default: return psPeer + " cannot answer now. You stay.";
            }
        }

        private static void fSend(CoopSession pOSession, CoopProtocol.LevelGateKind peKind, Answer peAnswer, int piLevel)
        {
            pOSession.Net.Send(CoopProtocol.EncodeLevelGate(new CoopProtocol.LevelGateMessage
            {
                Kind = peKind,
                Answer = (byte)peAnswer,
                Level = (byte)Mathf.Clamp(piLevel, 0, 255)
            }));
        }
    }
}
