using System.Collections.Generic;
using UnityEngine;
using UWDataImport.UWData;

namespace UWCoop
{
    // Combat between the two players and the host's creatures.
    //
    // Host: each creature picks the nearer player (with some hysteresis). When that is the client's player, the
    // creature sees him through RemotePlayerFor (position, height, loudness, visibility, hit points from his
    // pose) and its blows are handed to his machine (StrikeRemote); his machine resolves them with his own
    // character (UWCreatureActor.StrikePlayerHere on the puppet).
    //
    // Client: blows on creatures land on the host (CoopSession.RedirectDamage); the host applies them.
    public static class CoopCombat
    {
        // Tiles of extra distance before a creature drops its player for the other one.
        private const float SwitchTiles = 1.5f;

        private static readonly Dictionary<int, bool> mOChoice = new Dictionary<int, bool>();
        private static readonly HashSet<int> mOAnnounced = new HashSet<int>();

        public static void Install()
        {
            UWCoopHooks.RemotePlayerFor = RemotePlayerFor;
            UWCoopHooks.StrikeRemote = StrikeRemote;
            UWCoopHooks.LaunchRemote = LaunchRemote;
            UWCoopHooks.KillRewarded = KillRewarded;
        }

        public static void Uninstall()
        {
            UWCoopHooks.RemotePlayerFor = null;
            UWCoopHooks.StrikeRemote = null;
            UWCoopHooks.LaunchRemote = null;
            UWCoopHooks.KillRewarded = null;
            mOChoice.Clear();
            mOAnnounced.Clear();
        }

        private static bool fActive(CoopSession pOSession)
        {
            return pOSession != null && pOSession.IsHost && pOSession.HelloOk && pOSession.PartnerInWorld && pOSession.InGame && pOSession.Loader != null
                && pOSession.Remote.Level == pOSession.Loader.CurrentLevelIndex && pOSession.Remote.HitPoints > 0;
        }

        // Host side: whether this creature's player is the client's.
        private static bool fChoosesRemote(CoopSession pOSession, UWCritter pOCritter)
        {
            Vector3 lOAt = pOCritter.transform.position;
            Vector3 lORemote = new Vector3(pOSession.Remote.X, 0f, pOSession.Remote.Z);
            float lfRemote = Vector2.Distance(new Vector2(lOAt.x, lOAt.z), new Vector2(lORemote.x, lORemote.z));

            UWCharacter lOHost = UWScene.Character;
            bool lbHostDown = lOHost == null || lOHost.Vitals == null || lOHost.Vitals.CurrentHP <= 0;

            if (lbHostDown || !pOSession.HasLocal)
                return mOChoice[pOCritter.Index] = true;

            float lfHost = Vector2.Distance(new Vector2(lOAt.x, lOAt.z), new Vector2(pOSession.LocalFeet.x, pOSession.LocalFeet.z));
            float lfSwitch = SwitchTiles * UWWorldScale.TileSize;

            mOChoice.TryGetValue(pOCritter.Index, out bool lbRemote);

            if (!lbRemote && lfRemote + lfSwitch < lfHost)
                lbRemote = true;
            else if (lbRemote && lfHost + lfSwitch < lfRemote)
                lbRemote = false;

            mOChoice[pOCritter.Index] = lbRemote;

            return lbRemote;
        }

        public static CritterTarget? RemotePlayerFor(int piCreatureIndex)
        {
            CoopSession lOSession = CoopSession.Instance;

            if (!fActive(lOSession))
                return null;

            UWCritter lOCritter = UWCritter.AtIndex(piCreatureIndex);

            if (lOCritter == null || !fChoosesRemote(lOSession, lOCritter))
                return null;

            CoopProtocol.Pose lOPose = lOSession.Remote;
            UWTilePos lOTile = UWTileQueries.WorldToTile(lOPose.X, lOPose.Z);

            if (mOAnnounced.Add(piCreatureIndex))
                Debug.Log("[Coop] creature " + piCreatureIndex + " takes " + lOSession.PeerName + " as its player: tile (" + lOTile.X + "," + lOTile.Y + "), feet " + lOPose.FeetZ
                    + ", height " + lOPose.BodyHeightZ + ", loudness " + lOPose.Loudness + ", visibility " + lOPose.Visibility + ", hit points " + lOPose.HitPoints
                    + ", weapon " + (lOPose.WeaponDrawn ? "drawn" : "away"));

            return new CritterTarget
            {
                Exists = true,
                Index = UWCritterBrain.PlayerIndex,
                IsPlayer = true,
                IsCreature = true,
                ItemId = UWCritterBrain.PlayerItemId,
                X = UWTileQueries.WorldToEighths(lOPose.X),
                Y = UWTileQueries.WorldToEighths(lOPose.Z),
                ZPos = lOPose.FeetZ,
                TileX = lOTile.X,
                TileY = lOTile.Y,
                ObjectHeight = lOPose.BodyHeightZ,
                FacingEighth = lOPose.FacingEighth,
                Loudness = lOPose.Loudness,
                Visibility = lOPose.Visibility,
                HitPoints = lOPose.HitPoints,
                Goal = 0,
                IsAlly = false,
                Kind = 0,
                WeaponDrawn = lOPose.WeaponDrawn
            };
        }

        // How far a creature's swing reaches the other player, in eighths of a tile from its middle to his: the probe of
        // the original's blow (2 and 3 eighths ahead, radius 3) and his own radius of 2. And how far off its facing.
        private const float ReachEighths = 10f;
        private const float ReachDegrees = 75f;
        private const int ReachHeight = 24;

        public static bool StrikeRemote(int piCreatureIndex, int piAttack, int piCharge, int piFlank, int piNinth)
        {
            CoopSession lOSession = CoopSession.Instance;

            if (!fActive(lOSession))
                return false;

            UWCritter lOCritter = UWCritter.AtIndex(piCreatureIndex);

            if (lOCritter == null || lOCritter.Record == null || !fChoosesRemote(lOSession, lOCritter) || !fReaches(lOCritter, lOSession.Remote))
                return false;

            CoopProtocol.Strike lOStrike = new CoopProtocol.Strike
            {
                Creature = (byte)piCreatureIndex,
                Attack = (byte)piAttack,
                Charge = (short)Mathf.Clamp(piCharge, short.MinValue, short.MaxValue),
                Flank = (short)Mathf.Clamp(piFlank, short.MinValue, short.MaxValue),
                Ninth = (byte)Mathf.Clamp(piNinth, 0, 255)
            };

            lOSession.Net.Send(CoopProtocol.EncodeStrike(lOStrike));
            lOSession.StrikesSent++;
            Debug.Log("[Coop] creature " + piCreatureIndex + " strikes " + lOSession.PeerName + " (attack " + piAttack + ", charge " + piCharge + ", flank " + piFlank + ")");

            return true;
        }

        private static bool fReaches(UWCritter pOCritter, CoopProtocol.Pose pOPose)
        {
            UWCritterRecord lORecord = pOCritter.Record;
            float lfAcross = UWTileQueries.WorldToEighths(pOPose.X) - ((lORecord.TileX * 8) + lORecord.FineX);
            float lfAlong = UWTileQueries.WorldToEighths(pOPose.Z) - ((lORecord.TileY * 8) + lORecord.FineY);
            float lfDistance = Mathf.Sqrt((lfAcross * lfAcross) + (lfAlong * lfAlong));

            if (lfDistance > ReachEighths || Mathf.Abs(pOPose.FeetZ - lORecord.ZPos) > ReachHeight)
                return false;

            // On top of him there is no direction to speak of. 0 is north, clockwise.
            return lfDistance <= 3f || Mathf.Abs(Mathf.DeltaAngle(Mathf.Atan2(lfAcross, lfAlong) * Mathf.Rad2Deg, pOCritter.FacingDegrees)) <= ReachDegrees;
        }

        public static bool LaunchRemote(int piCreatureIndex, int piObjectId, int piDamageType, int piPitch, int piSound)
        {
            CoopSession lOSession = CoopSession.Instance;

            if (!fActive(lOSession))
                return false;

            UWCritter lOCritter = UWCritter.AtIndex(piCreatureIndex);

            if (lOCritter == null || !fChoosesRemote(lOSession, lOCritter))
                return false;

            lOSession.Net.Send(CoopProtocol.EncodeLaunch(new CoopProtocol.Launch
            {
                Creature = (byte)piCreatureIndex,
                ObjectId = (ushort)piObjectId,
                DamageType = (byte)Mathf.Clamp(piDamageType, 0, 255),
                Pitch = (short)Mathf.Clamp(piPitch, short.MinValue, short.MaxValue),
                Sound = (ushort)Mathf.Clamp(piSound, 0, ushort.MaxValue)
            }));
            lOSession.LaunchesSent++;
            Debug.Log("[Coop] creature " + piCreatureIndex + " fires object 0x" + piObjectId.ToString("X2") + " at " + lOSession.PeerName + " (pitch " + piPitch + ")");

            return true;
        }

        // True while the host applies the client's blow: a death it causes is the client's kill.
        private static bool mbClientBlow;

        // Host side: a creature died by a player's hand. The client gets the experience too, unless only the killer
        // is to have it (-coop-xp killer): then a kill by the client's blow is his alone and the host's character gets
        // none. True = this machine's character gets none.
        private static bool KillRewarded(int piObjectId, bool pbStrong, int piDungeonLevel)
        {
            CoopSession lOSession = CoopSession.Instance;

            if (lOSession == null || !lOSession.IsHost || !lOSession.HelloOk || !lOSession.PartnerInWorld || !lOSession.InGame || lOSession.Loader == null
                || lOSession.Remote.Level != lOSession.Loader.CurrentLevelIndex)
                return false;

            if (lOSession.Options.XpKillerOnly && !mbClientBlow)
                return false;

            lOSession.Net.Send(CoopProtocol.EncodeKillReward(new CoopProtocol.KillReward
            {
                ObjectId = (ushort)piObjectId,
                Strong = pbStrong,
                DungeonLevel = (byte)Mathf.Clamp(piDungeonLevel, 0, 255)
            }));
            Debug.Log("[Coop] kill of object 0x" + piObjectId.ToString("X2") + (mbClientBlow ? " by " + lOSession.PeerName : " by the host") + ": experience sent to "
                + lOSession.PeerName + (lOSession.Options.XpKillerOnly && mbClientBlow ? " alone" : string.Empty));

            return lOSession.Options.XpKillerOnly && mbClientBlow;
        }

        // Client side: the experience for a kill the host's world reports.
        public static void OnKillReward(CoopProtocol.KillReward pOReward)
        {
            UWCharacter lOPlayer = UWScene.Character;
            UWLevelLoader lOLoader = UWScene.LevelLoader;

            if (lOPlayer == null || lOPlayer.Vitals == null || lOLoader == null || lOLoader.UWDataImporter == null
                || !lOLoader.UWDataImporter.ObjectClassProperties.TryGetCritter(pOReward.ObjectId, out UWObjectClassProperties.Critter lOStats))
                return;

            int liBefore = lOPlayer.Vitals.Experience;
            int liLevelBefore = lOPlayer.Vitals.Level;

            lOPlayer.Vitals.AwardKillExperience(lOStats, pOReward.Strong, pOReward.DungeonLevel);
            Debug.Log("[Coop] experience for the kill of object 0x" + pOReward.ObjectId.ToString("X2") + ": " + liBefore + " -> " + lOPlayer.Vitals.Experience
                + " (level " + liLevelBefore + " -> " + lOPlayer.Vitals.Level + ")");
        }

        // Client side: the host's creature fires at this machine's player; the missile flies here.
        public static void OnLaunch(CoopProtocol.Launch pOLaunch)
        {
            UWCritter lOCritter = UWCritter.AtIndex(pOLaunch.Creature);

            if (lOCritter == null || lOCritter.Actor == null)
                return;

            lOCritter.Actor.LaunchProjectileHere(pOLaunch.ObjectId, pOLaunch.DamageType, pOLaunch.Pitch, pOLaunch.Sound);
            Debug.Log("[Coop] missile 0x" + pOLaunch.ObjectId.ToString("X2") + " from creature " + pOLaunch.Creature + " flies at this player");
        }

        // Client side: the host's creature strikes this machine's player.
        public static void OnStrike(CoopProtocol.Strike pOStrike)
        {
            UWCritter lOCritter = UWCritter.AtIndex(pOStrike.Creature);
            UWCharacter lOPlayer = UWScene.Character;

            if (lOCritter == null || lOCritter.Actor == null || lOPlayer == null || lOPlayer.Vitals == null)
                return;

            int liBefore = lOPlayer.Vitals.CurrentHP;

            lOCritter.Actor.StrikePlayerHere(pOStrike.Attack, pOStrike.Charge, pOStrike.Flank, pOStrike.Ninth);
            Debug.Log("[Coop] struck by creature " + pOStrike.Creature + ": hit points " + liBefore + " -> " + lOPlayer.Vitals.CurrentHP);
        }

        // Host side: the client's blow on a creature.
        public static void OnDamage(CoopProtocol.Damage pODamage)
        {
            UWCritter lOCritter = UWCritter.AtIndex(pODamage.Creature);

            if (lOCritter == null || lOCritter.Damageable == null || lOCritter.Record == null)
                return;

            int liBefore = lOCritter.Record.HitPoints;

            mbClientBlow = true;

            try
            {
                lOCritter.Damageable.ApplyDamage(pODamage.Amount, pODamage.Type, UWCritterBrain.PlayerIndex);
            }
            finally
            {
                mbClientBlow = false;
            }

            Debug.Log("[Coop] " + (CoopSession.Instance != null ? CoopSession.Instance.PeerName : "client") + " hits creature " + pODamage.Creature + " for " + pODamage.Amount
                + " (type " + pODamage.Type + "): hit points " + liBefore + " -> " + lOCritter.Record.HitPoints);
        }
    }
}
