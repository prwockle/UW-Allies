using UnityEngine;
using UnityEngine.InputSystem;
using UWDataImport.UWData;

namespace UWCoop
{
    // The co-op save, as DFU Allies' CO-OP SAVE ("the host's save saves every player's game at the same moment"). When
    // the host saves into a slot (the game's own save, UWCoopHooks.GameSaved), the client is asked with the question box:
    // "Host saved the game in slot 2. Save yours there too?" Save / Not now. Asked, because a slot of the client's own
    // may hold something it wants to keep. Its yes saves the client's game (its character in the host's world) into its
    // own slot of the same number under the host's description, so both load the same slot to go on: the host loads its
    // save, the client loads its own and is in the host's world again. The host is told what the client did. A client who
    // cannot answer now (down, talking, another question open) is told in the message scroll instead; no answer in 30 s
    // counts as not now.
    public sealed class CoopSave
    {
        private const float AnswerSeconds = 30f;

        private bool mbAsked;
        private float mfSince;
        private int miSlot;
        private string msDescription = string.Empty;
        private readonly CoopHud.Question mOQuestion = new CoopHud.Question { Yes = "Save", No = "Not now" };

        // For the log and the tests.
        public int SavedHere { get; private set; }

        public string LastHeard { get; private set; } = string.Empty;

        // The slot both players last saved into together (0: none this session) - where a party that is down for good can go
        // back to (CoopWipe).
        public int SharedSlot { get; private set; }

        public bool QuestionOpen => mbAsked;

        public CoopHud.Question Question => mbAsked ? mOQuestion : null;

        public void Reset()
        {
            mbAsked = false;
        }

        // Host: its game was saved into a slot.
        public void OnHostSaved(CoopSession pOSession, int piSlot, string psDescription)
        {
            if (!pOSession.HelloOk || !pOSession.SameGame)
                return;

            pOSession.Net.Send(CoopProtocol.EncodeSaved(CoopProtocol.SavedKind.HostSaved, piSlot, psDescription));
            Debug.Log("[Coop] save: saved into slot " + piSlot + " ('" + psDescription + "'), " + pOSession.PeerName + " is asked to save too");
        }

        public void OnMessage(CoopSession pOSession, CoopProtocol.SavedKind peKind, int piSlot, string psDescription)
        {
            string lsPeer = pOSession.PeerName;

            switch (peKind)
            {
                case CoopProtocol.SavedKind.HostSaved:
                    if (pOSession.IsHost)
                        return;

                    if (!pOSession.InGame || !pOSession.Join.InWorld || pOSession.Down.IsDown || CoopGame.IsTalking || pOSession.LookScreen.IsOpen
                        || pOSession.QuestionOpen)
                    {
                        CoopGame.Say("* " + lsPeer + " saved the game in slot " + piSlot + ": save yours there too when you can.");
                        pOSession.Net.Send(CoopProtocol.EncodeSaved(CoopProtocol.SavedKind.NotSaved, piSlot, psDescription));
                        Debug.Log("[Coop] save: " + lsPeer + " saved into slot " + piSlot + ", this player cannot be asked now");

                        return;
                    }

                    mbAsked = true;
                    mfSince = Time.unscaledTime;
                    miSlot = piSlot;
                    msDescription = psDescription ?? string.Empty;
                    mOQuestion.Text = lsPeer + " saved the game in slot " + piSlot + ". Save yours there too?";
                    CoopGame.Say(lsPeer + " saved the game in slot " + piSlot + ". Enter: save yours there too, Esc: not now.");
                    Debug.Log("[Coop] save: " + lsPeer + " saved into slot " + piSlot + ", the question is on screen");
                    break;

                case CoopProtocol.SavedKind.Saved:
                    SharedSlot = piSlot;
                    LastHeard = lsPeer + " saved too (slot " + piSlot + ").";
                    CoopGame.Say("* " + LastHeard);
                    Debug.Log("[Coop] save: " + LastHeard);
                    break;

                case CoopProtocol.SavedKind.NotSaved:
                    LastHeard = lsPeer + " did not save.";
                    CoopGame.Say("* " + LastHeard);
                    Debug.Log("[Coop] save: " + LastHeard);
                    break;
            }
        }

        // Every frame: the question's keys and clicks, and the wait running out.
        public void Tick(CoopSession pOSession)
        {
            if (!mbAsked)
                return;

            if (!pOSession.InGame || !pOSession.HelloOk || pOSession.Down.IsDown || Time.unscaledTime - mfSince > AnswerSeconds)
            {
                Choose(pOSession, false);

                return;
            }

            if (CoopSession.IsTypingChat)
                return;

            if (pOSession.Follow.AnswersYes(pOSession, mfSince, "co-op save"))
            {
                Choose(pOSession, true);

                return;
            }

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

        // The answer (the keys, a click, the wait, or a test).
        public bool Choose(CoopSession pOSession, bool pbSave)
        {
            if (!mbAsked)
                return false;

            mbAsked = false;

            string lsError = pbSave ? CoopGame.SaveSlot(miSlot, msDescription) : null;
            bool lbSaved = pbSave && lsError == null;

            if (lbSaved)
            {
                SavedHere++;
                SharedSlot = miSlot;
                CoopGame.Say("* Your game is saved in slot " + miSlot + ".");
            }
            else if (pbSave)
            {
                CoopGame.Say("* Your game could not be saved: " + lsError);
            }

            pOSession.Net.Send(CoopProtocol.EncodeSaved(lbSaved ? CoopProtocol.SavedKind.Saved : CoopProtocol.SavedKind.NotSaved, miSlot, msDescription));
            Debug.Log("[Coop] save: answered " + (pbSave ? "save" : "not now") + (pbSave ? " -> " + (lsError ?? "saved into slot " + miSlot) : string.Empty));

            return true;
        }
    }
}
