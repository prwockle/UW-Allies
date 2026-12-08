using UnityEngine;
using UnityEngine.InputSystem;
using UWDataImport.UWData;

namespace UWCoop
{
    // Party rest, as DFU Allies' shared rest. When a player chooses to sleep (the sleep key, the bedroll, a bed) while the
    // other player is in the dungeon with them, the other is asked first - "Host wants to sleep." Sleep / Not yet - and
    // nobody's time passes without their yes. Agreed, the night is both players': the host's night runs first, with the
    // world's part of it (the doors that shut, the far junk, the creatures' hours, the respawn, the ambush); the client's
    // then takes the host's hours, whether it was interrupted, its dream and its clock (UWCoopNight). Each player gets their
    // own recovery, by their own hunger, bedroll and fatigue. Nights of one - passing out, a trap's, while the other is not
    // in the dungeon - stay each player's own, but a client's never touches the host's world.
    public sealed class CoopRest
    {
        public enum Answer : byte
        {
            Yes = 0,
            NotYet = 1,
            CannotHere = 2,
            Hostile = 3,
            Talking = 4,
            Down = 5,
            NoAnswer = 6,
            Busy = 7
        }

        private enum StateEnum
        {
            Idle,
            Asking,     // this player asked and waits for the answer (or, on the client, for the host's night)
            Asked,      // the other player asked: the question is on screen
            AwaitNight  // the client said yes: the host's night comes
        }

        private const float AnswerSeconds = 30f;
        private const float WaitSeconds = 40f;
        private const float NightWaitSeconds = 15f;

        // The night's refusals, string block 1 in the port's numbering (UWSleepRules).
        private const int CannotSleepHereLine = 0x15;
        private const int HostileNearLine = 0x0F;

        private StateEnum meState;
        private float mfSince;
        private bool mbBed;
        private bool mbStarting;
        private CoopSession mOSession;
        private readonly CoopHud.Question mOQuestion = new CoopHud.Question { Yes = "Sleep", No = "Not yet" };

        public int NightsTogether { get; private set; }

        // For the tests: the other player's last answer, and the last night together (health before and after, interrupted, the
        // host's clock taken on the client).
        public Answer? LastAnswer { get; private set; }

        public int LastHealthBefore { get; private set; }

        public int LastHealthAfter { get; private set; }

        public bool LastInterrupted { get; private set; }

        public bool LastClockTaken { get; private set; }

        // The other player's question is on screen (it holds the keys and the pointer, as a screen menu does).
        public bool QuestionOpen => meState == StateEnum.Asked;

        public bool IsAsking => meState == StateEnum.Asking;

        public void Install(CoopSession pOSession)
        {
            mOSession = pOSession;
            UWCoopHooks.SleepWanted = fWanted;
        }

        public void Uninstall()
        {
            UWCoopHooks.SleepWanted = null;
            UWCoopHooks.Night = null;
            mOSession = null;
        }

        // The link went down.
        public void Reset()
        {
            if (meState != StateEnum.Idle)
                Debug.Log("[Coop] rest: forgotten (" + meState + ")");

            meState = StateEnum.Idle;
        }

        // ------------------------------------------------------------------ asking

        // The game's own way in: the player chose a night. True when this layer takes it over (the other is asked first).
        private bool fWanted(bool pbBedroll, bool pbBed)
        {
            CoopSession lOSession = mOSession;

            if (mbStarting || lOSession == null || !fTogether(lOSession))
                return false;

            switch (meState)
            {
                case StateEnum.Asking:
                    CoopGame.Say("You are waiting for " + lOSession.PeerName + " to answer.");

                    return true;

                case StateEnum.Asked:
                case StateEnum.AwaitNight:
                    return true;
            }

            // What the night itself would refuse, it refuses with its own line; the other is not bothered.
            Answer leMine = Refusal(lOSession.Loader);

            if (leMine != Answer.Yes)
                return false;

            meState = StateEnum.Asking;
            mfSince = Time.unscaledTime;
            mbBed = pbBed;
            fSend(lOSession, CoopProtocol.RestKind.Ask, Answer.Yes);
            CoopGame.Say("You ask " + lOSession.PeerName + " to sleep too.");
            Debug.Log("[Coop] rest: asked " + lOSession.PeerName + " to sleep" + (pbBed ? " (in a bed)" : pbBedroll ? " (in the bedroll)" : string.Empty));

            return true;
        }

        // Both players are in the dungeon of the host's world: a night is to be both players'.
        private static bool fTogether(CoopSession pOSession)
        {
            return pOSession.HelloOk && pOSession.SameGame && pOSession.InGame && pOSession.Join.InWorld && pOSession.PartnerInWorld
                && pOSession.HasRemote;
        }

        // Why this player cannot lie down now, as the night itself would refuse (UWSleepRules.Sleep); Yes when nothing stands
        // in the way. The second game's Void wakes whoever sleeps there instead: no night to share.
        public static Answer Refusal(UWLevelLoader pOLoader)
        {
            UWWorld lOWorld = pOLoader != null ? UWWorld.Of(pOLoader) : null;
            IUWWorld lIWorld = lOWorld;

            if (lOWorld == null || lIWorld.Session == null || lIWorld.Player == null)
                return Answer.Busy;

            int liLevel = UWWorldLevels.NumberOr(lIWorld, 1);
            IUWPlayerVariant lIGame = lIWorld.Session.Game.Player;

            if (CoopGame.IsUw2)
            {
                UWPlayerFile lOFile = UWGameSession.Current != null ? UWGameSession.Current.PlayerFileUw2 : null;

                if (UWSleepUw2.Current == null || UWSleepUw2.Current.IsNight)
                    return Answer.Busy;

                if (lOFile != null && UWVoidRulesUw2.SleepWakes(lOFile, liLevel))
                    return Answer.CannotHere;
            }

            if (!UWSleepRules.CanSleepHere(lIWorld.Player) || !lIWorld.Player.IsOnGround || !lIGame.MaySleepAt(lIWorld.Session.Rules, liLevel))
                return Answer.CannotHere;

            if (UWSleepRules.IsHostileNear(lIWorld) || lIGame.IsHeldAwake)
                return Answer.Hostile;

            return Answer.Yes;
        }

        // ------------------------------------------------------------------ messages

        public void OnMessage(CoopSession pOSession, CoopProtocol.Rest pORest)
        {
            string lsPeer = pOSession.PeerName;

            switch (pORest.Kind)
            {
                case CoopProtocol.RestKind.Ask:
                    fOnAsk(pOSession);
                    break;

                case CoopProtocol.RestKind.Answer:
                    if (meState != StateEnum.Asking)
                        break;

                    Answer leAnswer = (Answer)pORest.Answer;

                    LastAnswer = leAnswer;

                    Debug.Log("[Coop] rest: " + lsPeer + " answered " + leAnswer);

                    // The client's yes: the host's night now. (The host's yes is its night, which comes as Night.)
                    if (leAnswer == Answer.Yes)
                    {
                        if (pOSession.IsHost)
                            fHostNight(pOSession, mbBed);

                        break;
                    }

                    meState = StateEnum.Idle;
                    CoopGame.Say(fWhyNot(leAnswer, lsPeer));
                    break;

                case CoopProtocol.RestKind.Night:
                    if (pOSession.IsHost)
                        break;

                    if (meState != StateEnum.Asking && meState != StateEnum.AwaitNight)
                    {
                        Debug.Log("[Coop] rest: the host's night came unasked (" + meState + "), left alone");

                        break;
                    }

                    bool lbBed = meState == StateEnum.Asking && mbBed;

                    meState = StateEnum.Idle;

                    if (!pORest.Slept)
                    {
                        CoopGame.Say(lsPeer + " could not sleep after all.");
                        Debug.Log("[Coop] rest: " + lsPeer + " could not sleep after all");

                        break;
                    }

                    fClientNight(pOSession, pORest, lbBed);
                    break;

                case CoopProtocol.RestKind.Cancel:
                    if (meState == StateEnum.Asked)
                    {
                        meState = StateEnum.Idle;
                        CoopGame.Say(lsPeer + " stopped waiting.");
                        Debug.Log("[Coop] rest: " + lsPeer + " stopped waiting");
                    }

                    break;
            }
        }

        private void fOnAsk(CoopSession pOSession)
        {
            string lsPeer = pOSession.PeerName;

            // Both asked at once: both want the night. The host begins it; the client agrees.
            if (meState == StateEnum.Asking)
            {
                Debug.Log("[Coop] rest: " + lsPeer + " asked too");

                if (pOSession.IsHost)
                {
                    fHostNight(pOSession, mbBed);
                }
                else
                {
                    meState = StateEnum.AwaitNight;
                    mfSince = Time.unscaledTime;
                    fSend(pOSession, CoopProtocol.RestKind.Answer, Answer.Yes);
                }

                return;
            }

            if (meState != StateEnum.Idle)
                return;

            Answer leAnswer = fCannot(pOSession);

            if (leAnswer != Answer.Yes)
            {
                fSend(pOSession, CoopProtocol.RestKind.Answer, leAnswer);
                Debug.Log("[Coop] rest: " + lsPeer + " asks to sleep, answered " + leAnswer + " at once");

                if (leAnswer == Answer.CannotHere || leAnswer == Answer.Hostile)
                    CoopGame.Say(lsPeer + " wants to sleep, but you cannot now.");

                return;
            }

            meState = StateEnum.Asked;
            mfSince = Time.unscaledTime;
            mOQuestion.Text = lsPeer + " wants to sleep.";
            CoopGame.Say(lsPeer + " wants to sleep. Enter: sleep too, Esc: not yet.");
            Debug.Log("[Coop] rest: " + lsPeer + " asks to sleep, the question is on screen");
        }

        // What keeps this player from answering at all.
        private static Answer fCannot(CoopSession pOSession)
        {
            if (!pOSession.InGame || pOSession.LookScreen.IsOpen || pOSession.QuestionOpen)
                return Answer.Busy;

            if (pOSession.Down.IsDown)
                return Answer.Down;

            if (CoopGame.IsTalking)
                return Answer.Talking;

            return Refusal(pOSession.Loader);
        }

        private static string fWhyNot(Answer peAnswer, string psPeer)
        {
            switch (peAnswer)
            {
                case Answer.NotYet: return psPeer + " is not ready to sleep yet.";
                case Answer.CannotHere: return psPeer + " cannot sleep there.";
                case Answer.Hostile: return "There are hostile creatures near " + psPeer + "!";
                case Answer.Talking: return psPeer + " is talking with someone.";
                case Answer.Down: return psPeer + " is down.";
                case Answer.NoAnswer: return psPeer + " did not answer.";
                default: return psPeer + " cannot sleep now.";
            }
        }

        private static void fSend(CoopSession pOSession, CoopProtocol.RestKind peKind, Answer peAnswer)
        {
            pOSession.Net.Send(CoopProtocol.EncodeRest(new CoopProtocol.Rest { Kind = peKind, Answer = (byte)peAnswer }));
        }

        // ------------------------------------------------------------------ the question

        // Every frame: the question's keys and clicks, and the waits running out.
        public void Tick(CoopSession pOSession)
        {
            if (meState == StateEnum.Idle)
                return;

            string lsPeer = pOSession.PeerName;
            float lfAge = Time.unscaledTime - mfSince;
            bool lbTogether = fTogether(pOSession);

            switch (meState)
            {
                case StateEnum.Asking:
                    if (!lbTogether || pOSession.Down.IsDown || lfAge > WaitSeconds)
                    {
                        meState = StateEnum.Idle;
                        fSend(pOSession, CoopProtocol.RestKind.Cancel, Answer.Yes);

                        if (lbTogether && !pOSession.Down.IsDown)
                            CoopGame.Say(fWhyNot(Answer.NoAnswer, lsPeer));

                        Debug.Log("[Coop] rest: stopped waiting for " + lsPeer + " (together " + lbTogether + ", " + lfAge.ToString("F0") + " s)");
                    }

                    break;

                case StateEnum.Asked:
                    if (!lbTogether || pOSession.Down.IsDown || lfAge > AnswerSeconds)
                    {
                        Answer leAnswer = pOSession.Down.IsDown ? Answer.Down : lbTogether ? Answer.NoAnswer : Answer.Busy;

                        meState = StateEnum.Idle;
                        fSend(pOSession, CoopProtocol.RestKind.Answer, leAnswer);
                        Debug.Log("[Coop] rest: the question went unanswered (" + leAnswer + ")");

                        break;
                    }

                    if (pOSession.Follow.AnswersYes(pOSession, mfSince, "party rest"))
                    {
                        Choose(pOSession, true);

                        break;
                    }

                    fQuestionInput(pOSession);
                    break;

                case StateEnum.AwaitNight:
                    if (!lbTogether || lfAge > NightWaitSeconds)
                    {
                        meState = StateEnum.Idle;
                        Debug.Log("[Coop] rest: the host's night did not come");
                    }

                    break;
            }
        }

        // Enter or a click on Sleep: yes; Escape or a click on Not yet: not yet. Not while the chat line is typed into.
        private void fQuestionInput(CoopSession pOSession)
        {
            if (CoopSession.IsTypingChat)
                return;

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

        // The answer to the other player's question (the keys, a click, or a test).
        public bool Choose(CoopSession pOSession, bool pbSleep)
        {
            if (meState != StateEnum.Asked)
                return false;

            meState = StateEnum.Idle;

            if (!pbSleep)
            {
                fSend(pOSession, CoopProtocol.RestKind.Answer, Answer.NotYet);
                Debug.Log("[Coop] rest: answered not yet");

                return true;
            }

            // Asked again now: a minute may have passed since the question came.
            Answer leMine = fCannot(pOSession);

            if (leMine != Answer.Yes)
            {
                if (leMine == Answer.CannotHere || leMine == Answer.Hostile)
                    CoopGame.Say(CoopGame.GeneralLine(pOSession.Loader, leMine == Answer.Hostile ? HostileNearLine : CannotSleepHereLine));

                fSend(pOSession, CoopProtocol.RestKind.Answer, leMine);
                Debug.Log("[Coop] rest: answered sleep, but " + leMine);

                return true;
            }

            Debug.Log("[Coop] rest: answered sleep");

            if (pOSession.IsHost)
            {
                fHostNight(pOSession, false);
            }
            else
            {
                meState = StateEnum.AwaitNight;
                mfSince = Time.unscaledTime;
                fSend(pOSession, CoopProtocol.RestKind.Answer, Answer.Yes);
            }

            return true;
        }

        // The question on screen, null while there is none.
        public CoopHud.Question Question => meState == StateEnum.Asked ? mOQuestion : null;

        // The notice while this player waits for the answer.
        public void Overlay(CoopSession pOSession, System.Collections.Generic.List<string> pOLines)
        {
            if (meState == StateEnum.Asking)
                pOLines.Add("Waiting for " + pOSession.PeerName + "...");
        }

        // ------------------------------------------------------------------ the night

        // The host's night, which the client's takes over.
        private void fHostNight(CoopSession pOSession, bool pbBed)
        {
            meState = StateEnum.Idle;

            UWPlayerVitals lOVitals = CoopGame.Vitals;
            int liHealth = lOVitals != null ? lOVitals.CurrentHP : 0;
            int liClock = lOVitals != null ? lOVitals.ClockValue : 0;
            UWCoopNight lONight = new UWCoopNight();

            if (!pOSession.Down.IsDown)
                fRun(lONight, pbBed);

            lONight.Clock = lOVitals != null ? lOVitals.ClockValue : -1;

            pOSession.Net.Send(CoopProtocol.EncodeRest(new CoopProtocol.Rest
            {
                Kind = CoopProtocol.RestKind.Night,
                Slept = lONight.Slept,
                Interrupted = lONight.Interrupted,
                FirstHours = (sbyte)Mathf.Clamp(lONight.FirstHours, -1, 100),
                RestHours = (sbyte)Mathf.Clamp(lONight.RestHours, -1, 100),
                Dream = (short)lONight.Dream,
                DreamFlags = lONight.DreamFlags,
                Clock = lONight.Clock
            }));

            fLogNight(pOSession, lONight, liHealth, liClock, null);
        }

        // The client's night: the host's hours, interruption, dream and clock.
        private void fClientNight(CoopSession pOSession, CoopProtocol.Rest pORest, bool pbBed)
        {
            UWPlayerVitals lOVitals = CoopGame.Vitals;

            if (!pOSession.InGame || lOVitals == null)
            {
                Debug.Log("[Coop] rest: the host's night came while this player is not in the dungeon, left alone");

                return;
            }

            int liHealth = lOVitals.CurrentHP;
            int liClock = lOVitals.ClockValue;
            UWCoopNight lONight = new UWCoopNight
            {
                Given = true,
                FirstHours = pORest.FirstHours,
                RestHours = pORest.RestHours,
                Interrupted = pORest.Interrupted,
                Dream = pORest.Dream,
                DreamFlags = pORest.DreamFlags,
                Clock = pORest.Clock
            };

            fRun(lONight, pbBed);
            fLogNight(pOSession, lONight, liHealth, liClock, pORest.Clock);
        }

        // The night through the game's own way in, with this layer's hook stepping aside.
        private void fRun(UWCoopNight pONight, bool pbBed)
        {
            UWCoopHooks.Night = pONight;
            mbStarting = true;

            try
            {
                CoopGame.Camp(pbBed);
            }
            finally
            {
                mbStarting = false;
                UWCoopHooks.Night = null;
            }
        }

        private void fLogNight(CoopSession pOSession, UWCoopNight pONight, int piHealthBefore, int piClockBefore, int? piHostClock)
        {
            UWPlayerVitals lOVitals = CoopGame.Vitals;

            if (!pONight.Slept)
            {
                Debug.Log("[Coop] rest: this player could not sleep after all (the game said why)");

                return;
            }

            NightsTogether++;

            int liClock = lOVitals != null ? lOVitals.ClockValue : 0;

            LastHealthBefore = piHealthBefore;
            LastHealthAfter = lOVitals != null ? lOVitals.CurrentHP : 0;
            LastInterrupted = pONight.Interrupted;
            LastClockTaken = piHostClock.HasValue && piHostClock.Value == liClock;

            int liHours = (liClock - piClockBefore) / UWDataImport.UWData.UWGameClock.UnitsPerHour;

            Debug.Log("[Coop] rest: slept with " + pOSession.PeerName + ": " + pONight.FirstHours + "+" + Mathf.Max(0, pONight.RestHours) + " hours, interrupted "
                + pONight.Interrupted + ", dream " + pONight.Dream + ", health " + piHealthBefore + "->" + (lOVitals != null ? lOVitals.CurrentHP : 0)
                + ", clock +" + liHours + " h" + (piHostClock.HasValue ? ", the host's clock " + (piHostClock.Value == liClock ? "taken" : "NOT taken") : string.Empty));
        }
    }
}
