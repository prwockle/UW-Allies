using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UWDataImport.UWData;

namespace UWCoop
{
    // Death with a partner alive. A player whose hit points reach zero goes down instead of dying: no input, 0 hit points,
    // drawn lying on the floor for the other player, who can stand next to them and hold the revive key to bring them
    // back with half their hit points. The game's own death (the silver tree, or the end) comes when
    //   - the time runs out (-coop-downed, 60 s; never with -coop-downed forever),
    //   - the other player is down too (or already dead) - with a co-op save to go back to, both stay down and the host
    //     chooses between going back to it and death (CoopWipe) -, or
    //   - the other player is gone for a few seconds.
    // In the second game that death is the jail, the blackrock gem or the end (UWDeathUw2).
    // Under the host's rule RESPAWN (-coop-respawn, DFU Allies' Permadeath RESPAWN) the time running out or the other
    // player gone wakes this one instead, with the price of the game's own coming back from death - the first game's
    // silver tree, the second game's blackrock gem: hit points and mana as after it, the spells ended, the poison gone, an
    // eighth of the experience lost (the second game: a ninth) - beside the other player when they stand up on this level.
    // The other one down too is then no death: both wait out the time.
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

        // For the log and the tests: wakings under RESPAWN, and the last one.
        public int Respawns { get; private set; }

        public string LastRespawn { get; private set; } = string.Empty;

        // 0..1 while this player is reviving the other.
        public float Progress => Mathf.Clamp01(mfReviveHeld / ReviveSeconds);

        // Whether the other player is down and within reach of this one (for the on-screen prompt).
        public bool PartnerNear { get; private set; }

        // The game asks (UWCoopHooks.PlayerDown): true = this player goes down instead of dying.
        public bool TryTakeDeath(CoopSession pOSession)
        {
            if (IsDown || pOSession == null || !pOSession.HelloOk || !pOSession.PartnerInWorld || !pOSession.Join.InWorld)
                return false;

            // The other one down already: only with a co-op save to go back to (CoopWipe), or when the downed wake again
            // (RESPAWN), does this one go down beside them.
            bool lbBoth = pOSession.Remote.Downed;

            if (!pOSession.Rules.Respawn && ((lbBoth && !CoopWipe.CanWait(pOSession)) || (!lbBoth && pOSession.Remote.HitPoints <= 0)))
                return false;

            IsDown = true;
            DownSince = Time.unscaledTime;
            Downs++;
            mfAloneSince = -1f;
            mfReviveHeld = 0f;

            if (UWControlScheme.Shared != null)
                UWControlScheme.Shared.HoldInput(InputHold);

            CoopGame.PutWeaponAway();
            CoopGame.Say(lbBoth ? "You are down, and so is " + pOSession.PeerName + "." : "You are down. " + pOSession.PeerName + " can revive you.");

            Debug.Log("[Coop] this player is down (0 hit points); " + pOSession.PeerName + " can revive them " + (float.IsInfinity(pOSession.Options.DownSeconds) ? "as long as it takes" : "for " + pOSession.Options.DownSeconds.ToString("F0") + " s"));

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
            UWPlayerVitals lOVitals = CoopGame.Vitals;

            if (!IsDown || lOVitals == null)
                return;

            int liHitPoints = Mathf.Max(1, lOVitals.MaxHP / 2);

            lOVitals.ApplyConversationValues(lOVitals.Hunger, liHitPoints, lOVitals.CurrentMana, lOVitals.Poison);
            fEnd();
            RevivesTaken++;
            CoopGame.Say(pOSession.PeerName + " revives you.");
            Debug.Log("[Coop] revived by " + pOSession.PeerName + ": hit points 0 -> " + lOVitals.CurrentHP + " after " + (Time.unscaledTime - DownSince).ToString("F1") + " s down");
        }

        // The notice for the screen, as short lines (CoopHud draws them in the game's font); nothing when there is none.
        public void Overlay(CoopSession pOSession, List<string> pOLines)
        {
            float lfLeft = Mathf.Max(0f, pOSession.Options.DownSeconds - (Time.unscaledTime - DownSince));
            string lsWake = pOSession.Rules.Respawn && !float.IsInfinity(lfLeft) ? "you wake in " + lfLeft.ToString("F0") + " s" : null;

            if (IsDown && pOSession.HasRemote && pOSession.Remote.Downed)
            {
                pOLines.Add("YOU ARE BOTH DOWN");

                if (lsWake != null && !pOSession.Wipe.Holds(pOSession))
                    pOLines.Add(lsWake);

                return;
            }

            if (IsDown)
            {
                pOLines.Add(lsWake != null ? "YOU ARE DOWN - " + lsWake : float.IsInfinity(lfLeft) ? "YOU ARE DOWN" : "YOU ARE DOWN - " + lfLeft.ToString("F0") + " s");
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

        // The game's own death now (the party's choice, or a co-op save that could not be loaded).
        public void DieForGood(UWLevelLoader pOLoader, string psReason)
        {
            fEnd();
            Debug.Log("[Coop] down for good: " + psReason + " - the game's death follows");
            CoopGame.DieNow(pOLoader);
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
            UWPlayerVitals lOVitals = CoopGame.Vitals;

            // Healed by something else: up again.
            if (lOVitals != null && lOVitals.CurrentHP > 0)
            {
                fEnd();
                Debug.Log("[Coop] up again (hit points " + lOVitals.CurrentHP + ")");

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

            // Both down with a co-op save: the host chooses between going back to it and death (CoopWipe).
            if (pOSession.Wipe.Holds(pOSession))
                return;

            bool lbRespawn = pOSession.Rules.Respawn;

            if (!lbRespawn && pOSession.HasRemote && (pOSession.Remote.Downed || pOSession.Remote.HitPoints <= 0))
                lsReason = pOSession.PeerName + " is down too";
            else if (mfAloneSince >= 0f && Time.unscaledTime - mfAloneSince > AloneSeconds)
                lsReason = "nobody is there to revive";
            else if (Time.unscaledTime - DownSince > pOSession.Options.DownSeconds)
                lsReason = "time ran out";

            if (lsReason == null)
                return;

            if (lbRespawn)
            {
                fRespawn(pOSession, pOLoader, lsReason);

                return;
            }

            fEnd();
            Debug.Log("[Coop] down for good: " + lsReason + " - the game's death follows");

            CoopGame.DieNow(pOLoader);
        }

        // RESPAWN: up again at the price of the game's own coming back from death (UWDeath.fRestore and the death's
        // experience, UWDeathUw2's blackrock gem), beside the other player when they stand up on this level.
        private void fRespawn(CoopSession pOSession, UWLevelLoader pOLoader, string psReason)
        {
            UWPlayerVitals lOVitals = CoopGame.Vitals;

            if (lOVitals == null || pOLoader == null)
            {
                DieForGood(pOLoader, psReason + ", and there is no one to wake");

                return;
            }

            int liLoss = CoopGame.IsUw2 ? UWDeathRulesUw2.ExperienceLoss(lOVitals.Experience) : UWDeathRules.ExperienceLoss(lOVitals.Experience);
            int liHitPoints = Mathf.Max(1, UWDeathRules.ResurrectionHitPoints(lOVitals.MaxHP));
            int liMana = UWDeathRules.ResurrectionMana(lOVitals.MaxMana);

            fEnd();
            lOVitals.ChangeExperience(-liLoss, pOLoader.CurrentLevelIndex + 1);
            lOVitals.ApplyConversationValues(lOVitals.Hunger, liHitPoints, liMana, 0);
            lOVitals.EndAllSpells();

            // The second game's vitals write their record each tick and read it back; the record takes the change at once,
            // as after the jail.
            if (CoopGame.IsUw2 && UWVitalsUw2.Current != null)
                UWVitalsUw2.Current.WriteToRecord();

            bool lbBeside = pOSession.HelloOk && pOSession.PartnerInWorld && !pOSession.Remote.Downed && pOSession.Remote.HitPoints > 0
                && pOSession.GoToPartner(out string _);

            Respawns++;
            LastRespawn = psReason + ": hit points " + lOVitals.CurrentHP + " of " + lOVitals.MaxHP + ", " + liLoss + " experience lost"
                + (lbBeside ? ", beside " + pOSession.PeerName : ", where they lay");
            CoopGame.Say(lbBeside ? "You wake again beside " + pOSession.PeerName + "." : "You wake again.");
            Debug.Log("[Coop] respawn: " + LastRespawn);
        }

        private void fTickReviver(CoopSession pOSession, UWLevelLoader pOLoader)
        {
            PartnerNear = false;

            UWPlayerVitals lOVitals = CoopGame.Vitals;

            if (!pOSession.HelloOk || !pOSession.PartnerInWorld || !pOSession.Join.InWorld || !pOSession.Remote.Downed || pOLoader == null || lOVitals == null
                || lOVitals.CurrentHP <= 0 || pOSession.Remote.Level != pOLoader.CurrentLevelIndex)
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
