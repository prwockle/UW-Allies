using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UWDataImport.UWData;

namespace UWCoop
{
    // Death with a partner alive. A player whose hit points reach zero goes down instead of dying: no input, 0 hit points,
    // drawn lying on the floor for the other player, who can stand next to them and hold the revive key to bring them
    // back with half their hit points. The game's own death (the silver tree, or the end) comes when
    //   - the time runs out (-coop-downed, 60 s),
    //   - the other player is down too (or already dead), or
    //   - the other player is gone for a few seconds.
    public sealed class CoopDowned
    {
        private const string InputHold = "coop downed";
        private const float ReviveSeconds = 3f;
        private const float ReachTiles = 2.5f;
        private const float AloneSeconds = 3f;

        private float mfReviveHeld;
        private float mfNextReviveSend;
        private float mfAloneSince = -1f;

        public bool IsDown { get; private set; }

        public float DownSince { get; private set; }

        public int Downs { get; private set; }

        public int RevivesGiven { get; private set; }

        public int RevivesTaken { get; private set; }

        // 0..1 while this player is reviving the other.
        public float Progress => Mathf.Clamp01(mfReviveHeld / ReviveSeconds);

        // Whether the other player is down and within reach of this one (for the on-screen prompt).
        public bool PartnerNear { get; private set; }

        // The game asks (UWCoopHooks.PlayerDown): true = this player goes down instead of dying.
        public bool TryTakeDeath(CoopSession pOSession)
        {
            if (IsDown || pOSession == null || !pOSession.HelloOk || !pOSession.PartnerInWorld || !pOSession.Join.InWorld || pOSession.Remote.Downed || pOSession.Remote.HitPoints <= 0)
                return false;

            IsDown = true;
            DownSince = Time.unscaledTime;
            Downs++;
            mfAloneSince = -1f;
            mfReviveHeld = 0f;

            if (UWControlScheme.Shared != null)
                UWControlScheme.Shared.HoldInput(InputHold);

            if (UWScene.Interaction != null)
                UWScene.Interaction.IsCombatModeActive = false;

            if (UWScene.Character != null)
                UWScene.Character.AddMessage("You are down. " + pOSession.PeerName + " can revive you.");

            Debug.Log("[Coop] this player is down (0 hit points); " + pOSession.PeerName + " can revive them for " + pOSession.Options.DownSeconds.ToString("F0") + " s");

            return true;
        }

        // Every frame while in the dungeon.
        public void Tick(CoopSession pOSession, UWLevelLoader pOLoader)
        {
            if (IsDown)
            {
                fTickDown(pOSession, pOLoader);

                return;
            }

            fTickReviver(pOSession, pOLoader);
        }

        // Left the dungeon (menu, restart): nothing may stay locked.
        public void Reset()
        {
            if (IsDown && UWControlScheme.Shared != null)
                UWControlScheme.Shared.ReleaseInput(InputHold);

            IsDown = false;
            mfReviveHeld = 0f;
            PartnerNear = false;
        }

        // The other player revived this one.
        public void OnRevive(CoopSession pOSession)
        {
            UWCharacter lOPlayer = UWScene.Character;

            if (!IsDown || lOPlayer == null || lOPlayer.Vitals == null)
                return;

            UWPlayerVitals lOVitals = lOPlayer.Vitals;
            int liHitPoints = Mathf.Max(1, lOVitals.MaxHP / 2);

            lOVitals.ApplyConversationValues(lOVitals.Hunger, liHitPoints, lOVitals.CurrentMana, lOVitals.Poison);
            fEnd();
            RevivesTaken++;
            lOPlayer.AddMessage(pOSession.PeerName + " revives you.");
            Debug.Log("[Coop] revived by " + pOSession.PeerName + ": hit points 0 -> " + lOVitals.CurrentHP + " after " + (Time.unscaledTime - DownSince).ToString("F1") + " s down");
        }

        // The notice for the screen, as short lines (CoopHud draws them in the game's font); nothing when there is none.
        public void Overlay(CoopSession pOSession, List<string> pOLines)
        {
            if (IsDown)
            {
                float lfLeft = Mathf.Max(0f, pOSession.Options.DownSeconds - (Time.unscaledTime - DownSince));

                pOLines.Add("YOU ARE DOWN - " + lfLeft.ToString("F0") + " s");
                pOLines.Add(pOSession.PeerName + " can revive you:");
                pOLines.Add("stand next to you and hold " + pOSession.Options.ReviveKey);

                return;
            }

            if (pOSession.HasRemote && pOSession.Remote.Downed)
            {
                if (PartnerNear && Progress > 0f)
                {
                    pOLines.Add("Reviving " + pOSession.PeerName + "... " + Mathf.CeilToInt(mfReviveHeld) + "/" + Mathf.RoundToInt(ReviveSeconds));

                    return;
                }

                pOLines.Add(pOSession.PeerName + " is down");
                pOLines.Add(PartnerNear ? "hold " + pOSession.Options.ReviveKey + " to revive" : "go to them");
            }
        }

        private void fEnd()
        {
            if (UWControlScheme.Shared != null)
                UWControlScheme.Shared.ReleaseInput(InputHold);

            IsDown = false;
            mfReviveHeld = 0f;
        }

        private void fTickDown(CoopSession pOSession, UWLevelLoader pOLoader)
        {
            UWCharacter lOPlayer = UWScene.Character;

            // Healed by something else: up again.
            if (lOPlayer != null && lOPlayer.Vitals != null && lOPlayer.Vitals.CurrentHP > 0)
            {
                fEnd();
                Debug.Log("[Coop] up again (hit points " + lOPlayer.Vitals.CurrentHP + ")");

                return;
            }

            bool lbAlone = !pOSession.HelloOk || !pOSession.HasRemote;

            if (lbAlone)
            {
                if (mfAloneSince < 0f)
                    mfAloneSince = Time.unscaledTime;
            }
            else
            {
                mfAloneSince = -1f;
            }

            string lsReason = null;

            if (pOSession.HasRemote && (pOSession.Remote.Downed || pOSession.Remote.HitPoints <= 0))
                lsReason = pOSession.PeerName + " is down too";
            else if (mfAloneSince >= 0f && Time.unscaledTime - mfAloneSince > AloneSeconds)
                lsReason = "nobody is there to revive";
            else if (Time.unscaledTime - DownSince > pOSession.Options.DownSeconds)
                lsReason = "time ran out";

            if (lsReason == null)
                return;

            fEnd();
            Debug.Log("[Coop] down for good: " + lsReason + " - the game's death follows");

            UWDeath lODeath = pOLoader != null ? pOLoader.GetComponent<UWDeath>() : null;

            if (lODeath != null)
                lODeath.CoopDieNow();
        }

        private void fTickReviver(CoopSession pOSession, UWLevelLoader pOLoader)
        {
            PartnerNear = false;

            UWCharacter lOPlayer = UWScene.Character;

            if (!pOSession.HelloOk || !pOSession.PartnerInWorld || !pOSession.Join.InWorld || !pOSession.Remote.Downed || pOLoader == null || lOPlayer == null || lOPlayer.Vitals == null
                || lOPlayer.Vitals.CurrentHP <= 0 || pOSession.Remote.Level != pOLoader.CurrentLevelIndex)
            {
                mfReviveHeld = 0f;

                return;
            }

            Vector3 lOLocal = pOSession.LocalFeet;
            float lfTiles = Vector2.Distance(new Vector2(lOLocal.x, lOLocal.z), new Vector2(pOSession.Remote.X, pOSession.Remote.Z)) / UWWorldScale.TileSize;

            PartnerNear = lfTiles <= ReachTiles;

            Keyboard lOKeyboard = Keyboard.current;
            bool lbHeld = PartnerNear && !CoopSession.IsTypingChat
                && (pOSession.Options.AutoRevive || (lOKeyboard != null && lOKeyboard[pOSession.Options.ReviveKey].isPressed));

            if (lbHeld)
                mfReviveHeld += Time.unscaledDeltaTime;
            else
                mfReviveHeld = Mathf.Max(0f, mfReviveHeld - Time.unscaledDeltaTime * 2f);

            if (mfReviveHeld < ReviveSeconds || Time.unscaledTime < mfNextReviveSend)
                return;

            // Sent again until their pose says they are up (the message could be lost around a level change).
            mfNextReviveSend = Time.unscaledTime + 2f;
            RevivesGiven++;
            pOSession.Net.Send(CoopProtocol.EncodeRevive());
            Debug.Log("[Coop] reviving " + pOSession.PeerName + " (" + lfTiles.ToString("F1") + " tiles away)");
        }
    }
}
