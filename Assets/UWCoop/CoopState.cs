using System.Collections.Generic;
using UnityEngine;
using UWDataImport.UWData;

namespace UWCoop
{
    // World state a game changes in place, which the world sync's object lists do not carry from client to host (or, for
    // terrain, locks and flags, at all): tiles moved by levers and triggers, switches, eight-position levers and locks,
    // quest flags and game variables.
    //
    // Both machines do the same: each sends what changed on it since the last state both agreed on, and applies what the
    // other sends. The agreed state starts as the world a joining player received, for every level.
    public sealed class CoopState
    {
        private const float Seconds = 0.25f;

        private const int LockObjectId = 0x10F;
        private const int LeverObjectId = 0x161;
        private const int SwitchClass = 0x170;
        private const int ClassMask = 0x1F0;
        private const int PressedBit = 8;
        private const int FirstStaticIndex = 256;

        private sealed class LevelState
        {
            public ulong[] Tiles;
            public Dictionary<int, ulong> Things;
        }

        private readonly Dictionary<int, LevelState> mOLevels = new Dictionary<int, LevelState>();
        private readonly int[] miQuests = new int[UWPlayerData.QuestFlagCount];
        private readonly int[] miVariables = new int[UWPlayerData.GameVariableCount];
        private readonly List<KeyValuePair<ushort, ulong>> mOChanges = new List<KeyValuePair<ushort, ulong>>();
        private bool mbBaseline;
        private float mfNext;

        public int Sent { get; private set; }

        public int Applied { get; private set; }

        public void Forget()
        {
            mbBaseline = false;
            mOLevels.Clear();
        }

        // What both have now.
        public void Baseline(UWLevelLoader pOLoader)
        {
            if (pOLoader == null || pOLoader.UWDataImporter == null)
                return;

            mOLevels.Clear();

            for (int liLevel = 0; liLevel < pOLoader.UWDataImporter.Levels.Count; liLevel++)
            {
                UWLevel lOLevel = pOLoader.UWDataImporter.Levels[liLevel];

                if (lOLevel == null || lOLevel.TileData == null || lOLevel.Masterlist == null)
                    continue;

                LevelState lOState = new LevelState { Tiles = new ulong[lOLevel.TileData.Length], Things = new Dictionary<int, ulong>() };

                for (int liAt = 0; liAt < lOLevel.TileData.Length; liAt++)
                    lOState.Tiles[liAt] = fPackTile(lOLevel.TileData[liAt]);

                for (int liAt = FirstStaticIndex; liAt < lOLevel.Masterlist.Count; liAt++)
                {
                    if (fIsKept(lOLevel.Masterlist[liAt]))
                        lOState.Things[liAt] = fPackThing(lOLevel.Masterlist[liAt]);
                }

                mOLevels[liLevel] = lOState;
            }

            for (int liAt = 0; liAt < miQuests.Length; liAt++)
                miQuests[liAt] = UWQuestFlags.Get(liAt);

            for (int liAt = 0; liAt < miVariables.Length; liAt++)
                miVariables[liAt] = UWGameVariables.Get(liAt);

            mbBaseline = true;
        }

        public void Tick(CoopSession pOSession, UWLevelLoader pOLoader)
        {
            if (!pOSession.IsHost && !pOSession.Join.InWorld)
                return;

            if (!mbBaseline)
            {
                Baseline(pOLoader);

                return;
            }

            if (Time.unscaledTime < mfNext || !pOSession.HelloOk || !pOSession.PartnerInWorld)
                return;

            mfNext = Time.unscaledTime + Seconds;

            int liLevel = pOLoader.CurrentLevelIndex;
            UWLevel lOLevel = pOLoader.CurrentLevel;

            if (lOLevel != null && mOLevels.TryGetValue(liLevel, out LevelState lOState))
            {
                mOChanges.Clear();

                for (int liAt = 0; liAt < lOLevel.TileData.Length && liAt < lOState.Tiles.Length; liAt++)
                {
                    ulong luNow = fPackTile(lOLevel.TileData[liAt]);

                    if (luNow != lOState.Tiles[liAt])
                    {
                        lOState.Tiles[liAt] = luNow;
                        mOChanges.Add(new KeyValuePair<ushort, ulong>((ushort)liAt, luNow));
                    }
                }

                fSend(pOSession, CoopProtocol.StateKind.Tiles, liLevel);
                mOChanges.Clear();

                for (int liAt = FirstStaticIndex; liAt < lOLevel.Masterlist.Count; liAt++)
                {
                    if (!fIsKept(lOLevel.Masterlist[liAt]))
                        continue;

                    ulong luNow = fPackThing(lOLevel.Masterlist[liAt]);

                    // One that was not there at the start is the world sync's business.
                    if (lOState.Things.TryGetValue(liAt, out ulong luBefore) && luBefore != luNow)
                        mOChanges.Add(new KeyValuePair<ushort, ulong>((ushort)liAt, luNow));

                    lOState.Things[liAt] = luNow;
                }

                fSend(pOSession, CoopProtocol.StateKind.Things, liLevel);
            }

            mOChanges.Clear();

            for (int liAt = 0; liAt < miQuests.Length; liAt++)
            {
                int liNow = UWQuestFlags.Get(liAt);

                if (liNow != miQuests[liAt])
                {
                    miQuests[liAt] = liNow;
                    mOChanges.Add(new KeyValuePair<ushort, ulong>((ushort)liAt, (ulong)(uint)liNow));
                }
            }

            fSend(pOSession, CoopProtocol.StateKind.Quests, liLevel);
            mOChanges.Clear();

            for (int liAt = 0; liAt < miVariables.Length; liAt++)
            {
                int liNow = UWGameVariables.Get(liAt);

                if (liNow != miVariables[liAt])
                {
                    miVariables[liAt] = liNow;
                    mOChanges.Add(new KeyValuePair<ushort, ulong>((ushort)liAt, (ulong)(uint)liNow));
                }
            }

            fSend(pOSession, CoopProtocol.StateKind.Variables, liLevel);
        }

        // Client: the host's world sync just wrote this object; what it is now is agreed, not news.
        public void SetByHost(UWLevelLoader pOLoader, int piIndex)
        {
            UWLevel lOLevel = pOLoader.CurrentLevel;

            if (mbBaseline && lOLevel != null && piIndex >= FirstStaticIndex && piIndex < lOLevel.Masterlist.Count
                && fIsKept(lOLevel.Masterlist[piIndex]) && mOLevels.TryGetValue(pOLoader.CurrentLevelIndex, out LevelState lOState))
                lOState.Things[piIndex] = fPackThing(lOLevel.Masterlist[piIndex]);
        }

        // The other player's changes.
        public void Apply(CoopSession pOSession, UWLevelLoader pOLoader, CoopProtocol.StateKind peKind, int piLevel, List<KeyValuePair<ushort, ulong>> pOChanges)
        {
            if (!mbBaseline || (!pOSession.IsHost && !pOSession.Join.InWorld))
                return;

            int liDone = 0;

            if (peKind == CoopProtocol.StateKind.Quests || peKind == CoopProtocol.StateKind.Variables)
            {
                bool lbQuests = peKind == CoopProtocol.StateKind.Quests;
                int[] liAgreed = lbQuests ? miQuests : miVariables;

                foreach (KeyValuePair<ushort, ulong> lOChange in pOChanges)
                {
                    if (lOChange.Key >= liAgreed.Length)
                        continue;

                    int liValue = (int)(uint)lOChange.Value;

                    liAgreed[lOChange.Key] = liValue;

                    if (lbQuests)
                        UWQuestFlags.Set(lOChange.Key, liValue);
                    else
                        UWGameVariables.Set(lOChange.Key, liValue);

                    liDone++;
                    Debug.Log("[Coop] " + (lbQuests ? "quest flag " : "game variable ") + lOChange.Key + " = " + liValue + " from " + pOSession.PeerName);
                }

                Applied += liDone;

                return;
            }

            UWLevel lOLevel = pOLoader.UWDataImporter != null && piLevel >= 0 && piLevel < pOLoader.UWDataImporter.Levels.Count
                ? pOLoader.UWDataImporter.Levels[piLevel] : null;

            if (lOLevel == null || !mOLevels.TryGetValue(piLevel, out LevelState lOState))
                return;

            bool lbHere = piLevel == pOLoader.CurrentLevelIndex;

            if (peKind == CoopProtocol.StateKind.Tiles)
            {
                foreach (KeyValuePair<ushort, ulong> lOChange in pOChanges)
                {
                    if (lOChange.Key >= lOState.Tiles.Length || lOLevel.TileData[lOChange.Key] == null)
                        continue;

                    lOState.Tiles[lOChange.Key] = lOChange.Value;

                    if (fPackTile(lOLevel.TileData[lOChange.Key]) != lOChange.Value)
                    {
                        fApplyTile(pOSession, pOLoader, lOLevel.TileData[lOChange.Key], lOChange.Value, lbHere);
                        liDone++;
                    }
                }

                if (liDone > 0)
                {
                    if (lbHere)
                        pOLoader.RebuildGeometry();

                    Debug.Log("[Coop] " + liDone + " tiles of level " + (piLevel + 1) + " changed by " + pOSession.PeerName);
                }
            }
            else
            {
                foreach (KeyValuePair<ushort, ulong> lOChange in pOChanges)
                {
                    if (lOChange.Key < FirstStaticIndex || lOChange.Key >= lOLevel.Masterlist.Count)
                        continue;

                    UWObject lOThing = lOLevel.Masterlist[lOChange.Key];

                    if (lOThing == null || (lOThing.ID & ClassMask) != ((int)(lOChange.Value & 0xFFFF) & ClassMask))
                        continue;

                    lOState.Things[lOChange.Key] = lOChange.Value;

                    if (fPackThing(lOThing) == lOChange.Value)
                        continue;

                    fApplyThing(pOLoader, lOThing, lOChange.Value, lbHere);
                    liDone++;
                    Debug.Log("[Coop] object " + lOChange.Key + " (kind 0x" + lOThing.ID.ToString("X2") + ", flags " + lOThing.Flags + ", quality " + lOThing.Quality
                        + ") set by " + pOSession.PeerName);
                }
            }

            Applied += liDone;
        }

        private void fSend(CoopSession pOSession, CoopProtocol.StateKind peKind, int piLevel)
        {
            if (mOChanges.Count == 0)
                return;

            foreach (byte[] lyFrame in CoopProtocol.EncodeState(peKind, (byte)piLevel, mOChanges))
                pOSession.Net.Send(lyFrame);

            Sent += mOChanges.Count;
            Debug.Log("[Coop] " + peKind.ToString().ToLowerInvariant() + " changed here: " + mOChanges.Count + " (level " + (piLevel + 1) + ")");
        }

        private static bool fIsKept(UWObject pOObject)
        {
            return pOObject != null && (pOObject.ID == LockObjectId || pOObject.ID == LeverObjectId || (pOObject.ID & ClassMask) == SwitchClass);
        }

        private static ulong fPackThing(UWObject pOObject)
        {
            return pOObject.ID | ((ulong)pOObject.Flags << 16) | ((ulong)pOObject.Quality << 32) | ((ulong)pOObject.Owner << 48);
        }

        private static ulong fPackTile(UWTile pOTile)
        {
            if (pOTile == null)
                return 0;

            return (ulong)((int)pOTile.TileType & 0xF) | ((ulong)pOTile.Slope << 4) | ((ulong)pOTile.FloorHeight << 12)
                | ((ulong)pOTile.TextureWall << 28) | ((ulong)pOTile.TextureFloor << 44);
        }

        // A tile's new shape. A height change takes what lies there along by the game's own rule (UWTrapRules.SetTileHeight);
        // the pictures, this machine's player and (on the host) the creatures on the tile follow.
        private static void fApplyTile(CoopSession pOSession, UWLevelLoader pOLoader, UWTile pOTile, ulong puValue, bool pbHere)
        {
            UWTile.TileTypeEnum leBefore = pOTile.TileType;
            int liFloor = (int)((puValue >> 12) & 0xFFFF);
            int liOldHeight = pOTile.FloorHeight >> 4;
            int liNewHeight = liFloor >> 4;
            Dictionary<UWObject, int> lOHeights = new Dictionary<UWObject, int>();

            if (pOTile.ObjectsInTile != null)
            {
                foreach (UWObject lOObject in pOTile.ObjectsInTile)
                {
                    if (lOObject != null)
                        lOHeights[lOObject] = lOObject.ZPos;
                }
            }

            if (liNewHeight != liOldHeight)
                UWTrapRules.SetTileHeight(pOTile, liNewHeight, null);

            pOTile.TileType = (UWTile.TileTypeEnum)(puValue & 0xF);
            pOTile.Slope = (byte)((puValue >> 4) & 0xFF);
            pOTile.FloorHeight = (ushort)liFloor;
            pOTile.TextureWall = (ushort)((puValue >> 28) & 0xFFFF);
            pOTile.TextureFloor = (ushort)((puValue >> 44) & 0xFFFF);

            if (!pbHere)
                return;

            foreach (KeyValuePair<UWObject, int> lOEntry in lOHeights)
            {
                if (lOEntry.Key.ZPos != lOEntry.Value && !(lOEntry.Key is UWNpc) && pOLoader.TryGetEntity(lOEntry.Key, out UWEntityInfo lOEntity))
                    lOEntity.transform.position += Vector3.up * (UWUnits.ZPosToWorld(lOEntry.Key.ZPos) - UWUnits.ZPosToWorld(lOEntry.Value));
            }

            if (liNewHeight != liOldHeight)
            {
                int liOldZ = liOldHeight << 3;
                int liNewZ = liNewHeight << 3;
                UWWorld lOWorld = UWWorld.Of(pOLoader);

                if (lOWorld != null && lOWorld.Player != null && lOWorld.Player.HasBody)
                {
                    UWSpot lOFeet = lOWorld.Player.FeetSpot;

                    if (lOFeet.IsOnMap && lOFeet.Tile.X == pOTile.X && lOFeet.Tile.Y == pOTile.Z)
                        lOWorld.Player.FollowFloor(liOldZ, liNewZ, false);
                }

                if (pOSession.IsHost)
                    fMoveCreatures(pOTile.X, pOTile.Z, liOldZ, liNewZ);
            }

            if (leBefore == UWTile.TileTypeEnum.solid && pOTile.TileType != UWTile.TileTypeEnum.solid)
                pOLoader.SpawnPendingObjectsInTile(pOTile.X, pOTile.Z);
        }

        // As the game moves creatures with a floor (UWTriggerSystem.MoveCreaturesWithFloor).
        private static void fMoveCreatures(int piTileX, int piTileY, int piOldZ, int piNewZ)
        {
            foreach (UWCritter lOCritter in UWCritter.Active)
            {
                UWCritterRecord lORecord = lOCritter != null ? lOCritter.Record : null;

                if (lORecord == null || lORecord.TileX != piTileX || lORecord.TileY != piTileY)
                    continue;

                if (piNewZ > piOldZ ? lORecord.ZPos >= piNewZ : lORecord.ZPos != piOldZ)
                    continue;

                int liWas = lORecord.ZPos;

                lORecord.ZPos = piNewZ;
                lOCritter.transform.position += Vector3.up * (UWUnits.ZPosToWorld(piNewZ) - UWUnits.ZPosToWorld(liWas));
            }
        }

        private static void fApplyThing(UWLevelLoader pOLoader, UWObject pOThing, ulong puValue, bool pbHere)
        {
            ushort lyId = (ushort)(puValue & 0xFFFF);
            ushort lyFlags = (ushort)((puValue >> 16) & 0xFFFF);
            UWEntityInfo lOEntity = null;

            if (pbHere)
                pOLoader.TryGetEntity(pOThing, out lOEntity);

            // A switch pressed or let go: its picture flips with it.
            if ((pOThing.ID & ClassMask) == SwitchClass && ((pOThing.ID ^ lyId) & PressedBit) != 0 && lOEntity != null)
            {
                UWSwitchVisual lOSwitch = lOEntity.GetComponent<UWSwitchVisual>();

                if (lOSwitch != null && lOSwitch.IsPressed != ((lyId & PressedBit) != 0))
                    lOSwitch.Toggle();
            }

            pOThing.ID = lyId;
            pOThing.Quality = (ushort)((puValue >> 32) & 0xFFFF);
            pOThing.Owner = (ushort)((puValue >> 48) & 0xFFFF);

            UWHeightLever lOLever = lOEntity != null && lyId == LeverObjectId ? lOEntity.GetComponent<UWHeightLever>() : null;

            if (lOLever != null)
            {
                // One step short of the new position, then the lever's own step shows it.
                pOThing.Flags = (ushort)((lyFlags + 7) & 7);
                lOLever.Advance();
            }

            pOThing.Flags = lyFlags;
        }
    }
}
