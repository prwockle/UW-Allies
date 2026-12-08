using System.Collections.Generic;
using UnityEngine;
using UWDataImport.UWData;

namespace UWCoop
{
    // World state a game changes in place, which the world sync's object lists do not carry from client to host (or, for
    // terrain, locks and flags, at all): tiles moved by levers and triggers, switches, eight-position levers and locks,
    // quest flags and game variables. The second game keeps its quests, variables and X clocks in the player record
    // (PLAYER.DAT), so there the record's world bytes are compared instead.
    //
    // Both machines do the same: each sends what changed on it since the last state both agreed on, and applies what the
    // other sends. The agreed state starts as the world a joining player received, for every level. Only the time of
    // day (the second game's X clock 0, which each machine's own clock steps) goes one way: the host's stands.
    public sealed class CoopState
    {
        private const float Seconds = 0.25f;

        private const int LockObjectId = 0x10F;
        private const int LeverObjectId = 0x161;
        private const int SwitchPictureId = 0x162;
        private const int SwitchClass = 0x170;
        private const int ClassMask = 0x1F0;
        private const int PressedBit = 8;
        private const int FirstStaticIndex = 256;

        // The second game's player record: what of it is the world's, as (first byte, last byte, bits). The rest is the
        // character's own (vitals, skills, inventory, place, the pits, the map scrap, the automap kept for the Void).
        private static readonly int[][] RecordShared =
        {
            new[] { UWPlayerRecordUw2.MoonstonesOffset, UWPlayerRecordUw2.MoonstonesOffset + UWPlayerRecordUw2.MoonstoneCount - 1, 0xFF },
            new[] { 0x61, 0x61, 0x08 },                                                                // Armageddon was cast
            new[] { UWPlayerRecordUw2.QuestsOffset, UWPlayerRecordUw2.QuestBytesF6Offset, 0xFF },       // quests, quest bytes, bF6
            new[] { UWPlayerRecordUw2.VariablesOffset, UWPlayerRecordUw2.VariablesOffset + 0x1FF, 0xFF }, // 256 variables
            new[] { UWPlayerRecordUw2.XClocksOffset + 1, UWPlayerRecordUw2.XClocksOffset + 15, 0xFF }  // X clocks 1-15
        };

        private const int DayClockOffset = UWPlayerRecordUw2.XClocksOffset;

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

        // Second game: the record's bytes as both last agreed; the host's time of day (client, -1 until it came).
        private byte[] myRecord;
        private int miHostDay = -1;

        public int Sent { get; private set; }

        public int Applied { get; private set; }

        public void Forget()
        {
            mbBaseline = false;
            mOLevels.Clear();
            myRecord = null;
            miHostDay = -1;
        }

        // The second game's running player record, null in the first game.
        private static byte[] fRecord()
        {
            UWPlayerFile lOFile = CoopGame.IsUw2 && UWGameSession.Current != null ? UWGameSession.Current.PlayerFileUw2 : null;

            return lOFile != null ? lOFile.Record : null;
        }

        // The bits of a record byte that belong to the world, 0 for the character's own.
        private static int fSharedBits(int piAt)
        {
            foreach (int[] liRange in RecordShared)
            {
                if (piAt >= liRange[0] && piAt <= liRange[1])
                    return liRange[2];
            }

            return 0;
        }

        // Sends what changed at once (before something that depends on it, such as a conversation's end).
        public void SendNow(CoopSession pOSession, UWLevelLoader pOLoader)
        {
            mfNext = 0f;
            Tick(pOSession, pOLoader);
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

            byte[] lyRecord = fRecord();

            myRecord = lyRecord != null ? (byte[])lyRecord.Clone() : null;
            miHostDay = -1;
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

            if (CoopGame.IsUw2)
            {
                fTickRecord(pOSession, liLevel);

                return;
            }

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

        // Second game: the record's world bytes that changed here; the time of day from the host only (a client puts the
        // host's back when its own clock stepped it).
        private void fTickRecord(CoopSession pOSession, int piLevel)
        {
            byte[] lyNow = fRecord();

            if (lyNow == null)
                return;

            if (myRecord == null || myRecord.Length != lyNow.Length)
            {
                myRecord = (byte[])lyNow.Clone();

                return;
            }

            foreach (int[] liRange in RecordShared)
            {
                for (int liAt = liRange[0]; liAt <= liRange[1]; liAt++)
                {
                    // Only the bits that changed go (value | changed << 8): four quests share a byte, and the other player
                    // may have changed one of the others at the same moment.
                    int liChanged = (lyNow[liAt] ^ myRecord[liAt]) & liRange[2];

                    if (liChanged == 0)
                        continue;

                    myRecord[liAt] = (byte)((myRecord[liAt] & ~liChanged) | (lyNow[liAt] & liChanged));
                    mOChanges.Add(new KeyValuePair<ushort, ulong>((ushort)liAt, (ulong)((lyNow[liAt] & liChanged) | (liChanged << 8))));
                }
            }

            if (pOSession.IsHost)
            {
                if (lyNow[DayClockOffset] != myRecord[DayClockOffset])
                {
                    myRecord[DayClockOffset] = lyNow[DayClockOffset];
                    mOChanges.Add(new KeyValuePair<ushort, ulong>(DayClockOffset, lyNow[DayClockOffset]));
                }
            }
            else if (miHostDay >= 0 && lyNow[DayClockOffset] != miHostDay)
            {
                lyNow[DayClockOffset] = (byte)miHostDay;
            }

            fSend(pOSession, CoopProtocol.StateKind.Record, piLevel);
        }

        private void fApplyRecord(CoopSession pOSession, List<KeyValuePair<ushort, ulong>> pOChanges)
        {
            byte[] lyRecord = fRecord();

            if (lyRecord == null || myRecord == null || myRecord.Length != lyRecord.Length)
                return;

            System.Text.StringBuilder lOSeen = new System.Text.StringBuilder();
            int liDone = 0;

            foreach (KeyValuePair<ushort, ulong> lOChange in pOChanges)
            {
                int liAt = lOChange.Key;
                int liValue = (int)(lOChange.Value & 0xFF);

                if (liAt >= lyRecord.Length)
                    continue;

                if (liAt == DayClockOffset)
                {
                    if (pOSession.IsHost)
                        continue;

                    miHostDay = liValue;
                    myRecord[liAt] = (byte)liValue;
                    lyRecord[liAt] = (byte)liValue;

                    continue;
                }

                int liBits = fSharedBits(liAt) & (int)((lOChange.Value >> 8) & 0xFF);

                if (liBits == 0)
                    continue;

                myRecord[liAt] = (byte)((myRecord[liAt] & ~liBits) | (liValue & liBits));
                lyRecord[liAt] = (byte)((lyRecord[liAt] & ~liBits) | (liValue & liBits));
                liDone++;

                if (liDone <= 8)
                    lOSeen.Append(" 0x").Append(liAt.ToString("X3")).Append('=').Append(liValue);
            }

            Applied += liDone;

            if (liDone > 0)
                Debug.Log("[Coop] record bytes changed by " + pOSession.PeerName + ": " + liDone + lOSeen + (liDone > 8 ? " ..." : string.Empty));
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

            if (peKind == CoopProtocol.StateKind.Record)
            {
                fApplyRecord(pOSession, pOChanges);

                return;
            }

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
            return pOObject != null && (pOObject.ID == LockObjectId || pOObject.ID == LeverObjectId || pOObject.ID == SwitchPictureId
                || (pOObject.ID & ClassMask) == SwitchClass);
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
