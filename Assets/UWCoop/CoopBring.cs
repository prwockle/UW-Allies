using UnityEngine;
using UnityEngine.InputSystem;
using UWDataImport.UWData;

namespace UWCoop
{
    // Calling the other player to this one's side, as DFU Allies' Teleport Ally ("calls a friend to you, if they agree"):
    // /bring in the chat line asks them with the question box ("Host calls you to their side." Go / Stay); their yes takes
    // them here by the game's own teleport on the level (CoopSession.GoToPartner, as their /goto would). Nobody is moved
    // without their yes. A player who cannot answer (down, talking, another question open) answers at once; no answer in
    // 30 s counts as staying.
    public sealed class CoopBring
    {
        private const float WaitSeconds = 32f;
        private const float AnswerSeconds = 30f;

        public enum Answer : byte
        {
            Go = 0,
            Stay = 1,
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
        private readonly CoopHud.Question mOQuestion = new CoopHud.Question { Yes = "Go", No = "Stay" };

        // For the log and the tests.
        public int Brought { get; private set; }

        public Answer LastAnswer { get; private set; } = Answer.NoAnswer;

        public bool QuestionOpen => meState == StateEnum.Asked;

        public bool Asking => meState == StateEnum.Asking;

        // The question on screen, null while there is none.
        public CoopHud.Question Question => meState == StateEnum.Asked ? mOQuestion : null;

        public void Reset()
        {
            meState = StateEnum.Idle;
        }

        // /bring: asks the other player to come; false (and the reason in the scroll) when it cannot be asked now.
        public bool Ask(CoopSession pOSession)
        {
            string lsPeer = pOSession.PeerName.Length > 0 ? pOSession.PeerName : "Nobody";

            if (!pOSession.InGame || pOSession.Loader == null || !pOSession.HelloOk || !pOSession.PartnerInWorld || !pOSession.Join.InWorld)
            {
                CoopGame.Say("* " + lsPeer + " is not in the dungeon with you.");

                return false;
            }

            if (pOSession.Down.IsDown)
            {
                CoopGame.Say("* Not while you are down.");

                return false;
            }

            if (pOSession.Remote.Level != pOSession.Loader.CurrentLevelIndex)
            {
                CoopGame.Say("* " + lsPeer + " is on another level: one of you follows the other there.");

                return false;
            }

            if (meState != StateEnum.Idle)
                return false;

            meState = StateEnum.Asking;
            mfSince = Time.unscaledTime;
            fSend(pOSession, CoopProtocol.BringKind.Ask, Answer.Go);
            CoopGame.Say("You call " + lsPeer + " to your side.");
            Debug.Log("[Coop] bring: asked " + lsPeer + " to come");

            return true;
        }

        public void OnMessage(CoopSession pOSession, CoopProtocol.Bring pOBring)
        {
            string lsPeer = pOSession.PeerName;

            switch (pOBring.Kind)
            {
                case CoopProtocol.BringKind.Ask:
                    Answer leCannot = fCannot(pOSession);

                    if (leCannot != Answer.Go || meState != StateEnum.Idle)
                    {
                        fSend(pOSession, CoopProtocol.BringKind.Answer, meState != StateEnum.Idle ? Answer.Busy : leCannot);
                        Debug.Log("[Coop] bring: " + lsPeer + " calls, answered " + (meState != StateEnum.Idle ? Answer.Busy : leCannot) + " at once");

                        return;
                    }

                    meState = StateEnum.Asked;
                    mfSince = Time.unscaledTime;
                    mOQuestion.Text = lsPeer + " calls you to their side.";
                    CoopGame.Say(lsPeer + " calls you to their side. Enter: go, Esc: stay.");
                    Debug.Log("[Coop] bring: " + lsPeer + " calls, the question is on screen");
                    break;

                case CoopProtocol.BringKind.Answer:
                    if (meState != StateEnum.Asking)
                        return;

                    meState = StateEnum.Idle;
                    LastAnswer = (Answer)pOBring.Answer;
                    CoopGame.Say(fSaid(LastAnswer, lsPeer));
                    Debug.Log("[Coop] bring: " + lsPeer + " answered " + LastAnswer);
                    break;

                case CoopProtocol.BringKind.Cancel:
                    if (meState == StateEnum.Asked)
                    {
                        meState = StateEnum.Idle;
                        Debug.Log("[Coop] bring: " + lsPeer + " stopped waiting");
                    }

                    break;
            }
        }

        // Every frame: the question's keys and clicks, and the waits running out.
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
                    fSend(pOSession, CoopProtocol.BringKind.Cancel, Answer.Go);

                    if (lbTogether && !pOSession.Down.IsDown)
                        CoopGame.Say(fSaid(Answer.NoAnswer, pOSession.PeerName));

                    Debug.Log("[Coop] bring: stopped waiting for " + pOSession.PeerName);
                }

                return;
            }

            if (!lbTogether || pOSession.Down.IsDown || lfAge > AnswerSeconds)
            {
                Answer leAnswer = pOSession.Down.IsDown ? Answer.Down : lbTogether ? Answer.NoAnswer : Answer.Busy;

                meState = StateEnum.Idle;
                fSend(pOSession, CoopProtocol.BringKind.Answer, leAnswer);
                Debug.Log("[Coop] bring: the question went unanswered (" + leAnswer + ")");

                return;
            }

            if (pOSession.Follow.AnswersYes(pOSession, mfSince, "call to their side"))
            {
                Choose(pOSession, true);

                return;
            }

            if (CoopSession.IsTypingChat)
                return;

            // Enter or a click on Go: go; Escape or a click on Stay: stay.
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

        // The answer to the other player's call (the keys, a click, or a test).
        public bool Choose(CoopSession pOSession, bool pbGo)
        {
            if (meState != StateEnum.Asked)
                return false;

            meState = StateEnum.Idle;

            if (!pbGo)
            {
                fSend(pOSession, CoopProtocol.BringKind.Answer, Answer.Stay);
                Debug.Log("[Coop] bring: answered stay");

                return true;
            }

            // Asked again now: some seconds may have passed since the call came.
            Answer leMine = fCannot(pOSession);

            if (leMine == Answer.Go && !pOSession.GoToPartner(out string lsWhy))
            {
                CoopGame.Say("* " + lsWhy);
                leMine = Answer.Busy;
            }

            if (leMine == Answer.Go)
                Brought++;

            fSend(pOSession, CoopProtocol.BringKind.Answer, leMine);
            Debug.Log("[Coop] bring: answered go" + (leMine == Answer.Go ? string.Empty : ", but " + leMine));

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
                case Answer.Go: return psPeer + " comes to you.";
                case Answer.Stay: return psPeer + " stays where they are.";
                case Answer.Down: return psPeer + " is down.";
                case Answer.Talking: return psPeer + " is talking with someone.";
                case Answer.NoAnswer: return psPeer + " did not answer.";
                default: return psPeer + " cannot come now.";
            }
        }

        private static void fSend(CoopSession pOSession, CoopProtocol.BringKind peKind, Answer peAnswer)
        {
            pOSession.Net.Send(CoopProtocol.EncodeBring(new CoopProtocol.Bring { Kind = peKind, Answer = (byte)peAnswer }));
        }
    }
}
