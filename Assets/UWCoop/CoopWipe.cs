using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UWDataImport.UWData;

namespace UWCoop
{
    // The whole party down, as DFU Allies' "if nobody can revive, the party votes whether to go back to the last co-op
    // save". Once both players have saved into one slot together (the co-op save, CoopSave.SharedSlot), a player who goes
    // down while the other is down already goes down too instead of dying, and the host is asked with the question box:
    // "You are both down. Go back to the co-op save in slot 2?" Go back / Die. Go back: each loads its own save in that
    // slot (the client first, the host a moment later; the client then fetches the host's world as after any load). Die:
    // the game's own death for both, as without a co-op save. No answer in 30 s counts as dying; a client that hears
    // nothing for 40 s dies by itself.
    public sealed class CoopWipe
    {
        private const float AnswerSeconds = 30f;
        private const float WaitSeconds = 40f;
        private const float LoadAfterSeconds = 1f;

        private enum StateEnum
        {
            Idle,
            Asked,
            Loading
        }

        private StateEnum meState = StateEnum.Idle;
        private float mfSince;
        private float mfBothDownSince = -1f;
        private int miSlot;
        private readonly CoopHud.Question mOQuestion = new CoopHud.Question { Yes = "Go back", No = "Die" };

        // For the log and the tests.
        public int Loads { get; private set; }

        public string LastLoad { get; private set; } = string.Empty;

        // When this machine last went back to the co-op save (the unscaled clock), -1 before.
        public float LastLoadAt { get; private set; } = -1f;

        public bool QuestionOpen => meState == StateEnum.Asked;

        // Host: about to go back to the co-op save. A world asked for now would be the old one, down and all: the client,
        // quicker to load, asks before the host has loaded; the host tells it of the new world once it stands in it.
        public bool HostGoingBack => meState == StateEnum.Loading;

        public CoopHud.Question Question => meState == StateEnum.Asked ? mOQuestion : null;

        public void Reset()
        {
            meState = StateEnum.Idle;
            mfBothDownSince = -1f;
        }

        // Whether a player may stay down beside a downed partner and wait for the choice, instead of the game's death. Not
        // under the host's rule RESPAWN: there both wait and wake again (CoopDowned), no choice is needed.
        public static bool CanWait(CoopSession pOSession)
        {
            return pOSession.Save.SharedSlot > 0 && !pOSession.Rules.Respawn && pOSession.HelloOk && pOSession.PartnerInWorld && pOSession.Join.InWorld && pOSession.Remote.Downed;
        }

        // Both are down and the choice is coming: CoopDowned leaves the death to it.
        public bool Holds(CoopSession pOSession)
        {
            // The host going back holds its own death while the client, already loading, no longer looks down.
            if (meState == StateEnum.Loading)
                return true;

            return pOSession.Down.IsDown && CanWait(pOSession) && (pOSession.IsHost || mfBothDownSince < 0f || Time.unscaledTime - mfBothDownSince <= WaitSeconds);
        }

        public void Tick(CoopSession pOSession)
        {
            bool lbBothDown = pOSession.Down.IsDown && CanWait(pOSession);

            if (!lbBothDown)
                mfBothDownSince = -1f;
            else if (mfBothDownSince < 0f)
                mfBothDownSince = Time.unscaledTime;

            if (!pOSession.IsHost)
                return;

            switch (meState)
            {
                case StateEnum.Idle:
                    if (!lbBothDown)
                        return;

                    meState = StateEnum.Asked;
                    mfSince = Time.unscaledTime;
                    miSlot = pOSession.Save.SharedSlot;
                    mOQuestion.Text = "You are both down. Go back to the co-op save in slot " + miSlot + "?";
                    CoopGame.Say("You are both down. Enter: go back to the co-op save in slot " + miSlot + ", Esc: die.");
                    Debug.Log("[Coop] wipe: both players are down, the host is asked about slot " + miSlot);
                    break;

                case StateEnum.Asked:
                    if (!lbBothDown)
                    {
                        meState = StateEnum.Idle;
                        Debug.Log("[Coop] wipe: not both down any more, the question is gone");

                        return;
                    }

                    if (Time.unscaledTime - mfSince > AnswerSeconds)
                    {
                        Choose(pOSession, false);

                        return;
                    }

                    fInput(pOSession);
                    break;

                case StateEnum.Loading:
                    if (Time.unscaledTime - mfSince < LoadAfterSeconds)
                        return;

                    meState = StateEnum.Idle;
                    fLoad(pOSession, miSlot);
                    break;
            }
        }

        private void fInput(CoopSession pOSession)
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

        // The host's answer (the keys, a click, the wait, or a test).
        public bool Choose(CoopSession pOSession, bool pbGoBack)
        {
            if (meState != StateEnum.Asked)
                return false;

            Debug.Log("[Coop] wipe: the host chose " + (pbGoBack ? "to go back to slot " + miSlot : "death"));

            if (!pbGoBack)
            {
                meState = StateEnum.Idle;
                pOSession.Net.Send(CoopProtocol.EncodeWipe(CoopProtocol.WipeKind.Die, miSlot));
                pOSession.Down.DieForGood(pOSession.Loader, "the host chose death");

                return true;
            }

            // The client loads at once; the host a moment later, so the message is out before its scene goes.
            meState = StateEnum.Loading;
            mfSince = Time.unscaledTime;
            pOSession.Net.Send(CoopProtocol.EncodeWipe(CoopProtocol.WipeKind.Load, miSlot));
            CoopGame.Say("Back to the co-op save in slot " + miSlot + "...");

            return true;
        }

        public void OnMessage(CoopSession pOSession, CoopProtocol.WipeKind peKind, int piSlot)
        {
            if (pOSession.IsHost)
                return;

            if (peKind == CoopProtocol.WipeKind.Die)
            {
                Debug.Log("[Coop] wipe: " + pOSession.PeerName + " chose death");

                if (pOSession.Down.IsDown)
                    pOSession.Down.DieForGood(pOSession.Loader, pOSession.PeerName + " chose death");

                return;
            }

            Debug.Log("[Coop] wipe: " + pOSession.PeerName + " goes back to the co-op save in slot " + piSlot);
            fLoad(pOSession, piSlot);
        }

        private void fLoad(CoopSession pOSession, int piSlot)
        {
            string lsRoot = UnderworldRevisited.UWSettings.Instance != null ? UnderworldRevisited.UWSettings.Instance.SavegameRoot : null;

            pOSession.Down.Reset();
            mfBothDownSince = -1f;
            Loads++;
            LastLoadAt = Time.unscaledTime;

            bool lbLoaded = lsRoot != null && UWGameStart.LoadSlot(lsRoot, piSlot);

            LastLoad = "slot " + piSlot + (lbLoaded ? " loaded" : " could not be loaded");
            Debug.Log("[Coop] wipe: " + LastLoad + " (" + lsRoot + ")");

            if (!lbLoaded)
            {
                CoopGame.Say("* The co-op save in slot " + piSlot + " could not be loaded.");
                pOSession.Down.DieForGood(pOSession.Loader, "the co-op save could not be loaded");
            }
        }

        // The client's notice while the host chooses.
        public void Overlay(CoopSession pOSession, List<string> pOLines)
        {
            if (!pOSession.IsHost && pOSession.Down.IsDown && CanWait(pOSession))
                pOLines.Add(pOSession.PeerName + " chooses: the co-op save or death");
        }
    }
}
