using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UWDataImport.UWData;

namespace UWCoop
{
    // World-object sync, host to client, by diff over the tile lists. Creatures are CoopCreatures'.
    //
    // Objects made while playing have no slot in the level's master list (UWWorldEdit gives them none until a
    // save), so identity is a net id: a loaded object's master index, or a number the host hands out (1024 up).
    //
    // Entry = net id (u16), flag, then for flag 1: tile x, tile y and the 8-byte common record (chain link zeroed).
    // Flag 0 = no longer in the world. Objects that are carried or inside containers are in no tile list and are
    // never touched.
    public sealed class CoopWorld
    {
        private const int Buckets = 16;
        private const int RecordAt = 5;
        private const ushort FirstDynamic = 1024;
        private const ushort Unknown = 0xFFFF;

        // Host: what was sent per net id. Client: unused.
        private readonly Dictionary<ushort, byte[]> mOSent = new Dictionary<ushort, byte[]>();

        // Net ids of objects that are not loaded ones: host numbered them, client made them from entries.
        private readonly Dictionary<UWObject, ushort> mOIdOf = new Dictionary<UWObject, ushort>();
        private readonly Dictionary<ushort, UWObject> mOObjectOf = new Dictionary<ushort, UWObject>();

        private readonly List<byte[]> mODelta = new List<byte[]>();
        private readonly HashSet<ushort> mOSeen = new HashSet<ushort>();
        private readonly List<ushort> mOGone = new List<ushort>();
        private readonly uint[] mOBuckets = new uint[Buckets];
        private ushort miNext = FirstDynamic;
        private int miSentLevel = -1;

        // Host: the numbers the joiner may hold a thing of the world under, level by level: what was in the world sent to
        // it (Baseline), and what each feed has named since. A feed that starts over says of every one of them with nothing
        // here any more that it is gone - a thing taken before the first feed, or while the joiner was on another level,
        // was otherwise never reported, and stayed on the joiner's side.
        private readonly Dictionary<int, HashSet<ushort>> mOHeldThere = new Dictionary<int, HashSet<ushort>>();

        // Client: the host's latest entry per number on this level, to name what a failed check differs in.
        private readonly Dictionary<ushort, byte[]> mOHostSays = new Dictionary<ushort, byte[]>();
        private string msLastDifference;

        // Client: forwarding what its own game does to the world.
        private UWWorldEdit mOEdit;
        private UWLevelLoader mOLoader;
        private CoopNet mONet;
        private bool mbApplying;
        private readonly List<UWObject> mOLocalPlaced = new List<UWObject>();

        // Client: what its game did on a level before the host was there too (the moment after a change of level, waking
        // at the blackrock gem); sent when the host's feed for that level comes.
        private struct Held
        {
            public int Level;
            public UWObject Object;
            public bool Placed;
            public ushort Id;
        }

        private const int MostHeld = 64;
        private readonly List<Held> mOHeld = new List<Held>();
        private int miForwardLevel = -1;

        // Client: in the host's world; its own changes are watched (held or sent).
        public bool Listening { get; set; }

        // Client: the host's feed is for the level this player is on (the level given), so changes go to the host at once.
        public bool Forwarding { get; private set; }

        public void SetForwarding(bool pbForwarding, int piLevel)
        {
            Forwarding = pbForwarding;
            miForwardLevel = pbForwarding ? piLevel : -1;
        }

        private bool fHostHere => Forwarding && mOLoader != null && mOLoader.CurrentLevelIndex == miForwardLevel;

        // Client: changes held for the level this player is on.
        public int HeldHere => mOLoader == null ? 0 : mOHeld.FindAll(h => h.Level == mOLoader.CurrentLevelIndex).Count;

        public int TakenSent { get; private set; }

        public int PlacedSent { get; private set; }

        public int TakenReceived { get; private set; }

        public int PlacedReceived { get; private set; }

        public int SentTotal { get; private set; }

        public int AppliedTotal { get; private set; }

        public int Checked { get; private set; }

        public int ChecksWithDifferences { get; private set; }

        public void ResendAll()
        {
            mOSent.Clear();
        }

        // This machine changed level: the objects made here (net ids) belong to the old one.
        public void LevelChanged()
        {
            mOSent.Clear();
            mOIdOf.Clear();
            mOObjectOf.Clear();
            mOLocalPlaced.Clear();
            mOHostSays.Clear();
            msLastDifference = null;
            miNext = FirstDynamic;
        }

        // ------------------------------------------------------------------ host

        // The world has just been sent whole: every level's things, by their numbers, are what the joiner now holds.
        public void Baseline(List<UWLevel> pOLevels)
        {
            mOHeldThere.Clear();

            for (int liLevel = 0; pOLevels != null && liLevel < pOLevels.Count; liLevel++)
            {
                UWLevel lOLevel = pOLevels[liLevel];

                if (lOLevel == null || lOLevel.Masterlist == null)
                    continue;

                Dictionary<UWObject, int> lOMaster = fMasterIndex(lOLevel);
                HashSet<ushort> lOThere = new HashSet<ushort>();

                for (int liY = 0; liY < UWWorldScale.TilesPerAxis; liY++)
                {
                    for (int liX = 0; liX < UWWorldScale.TilesPerAxis; liX++)
                    {
                        UWTile lOTile = lOLevel.GetTile(liX, liY);

                        if (lOTile == null || lOTile.ObjectsInTile == null)
                            continue;

                        foreach (UWObject lOObject in lOTile.ObjectsInTile)
                        {
                            if (lOObject != null && lOObject.ID != 0 && !(lOObject is UWNpc)
                                && lOMaster.TryGetValue(lOObject, out int liIndex) && liIndex < FirstDynamic)
                                lOThere.Add((ushort)liIndex);
                        }
                    }
                }

                mOHeldThere[liLevel] = lOThere;
            }
        }

        public int HostTick(CoopNet pONet, UWLevelLoader pOLoader, uint puTick, bool pbWithCheck)
        {
            UWLevel lOLevel = pOLoader.CurrentLevel;

            if (lOLevel == null || lOLevel.Masterlist == null)
                return 0;

            if (pOLoader.CurrentLevelIndex != miSentLevel)
            {
                ResendAll();
                mOIdOf.Clear();
                mOObjectOf.Clear();
                miNext = FirstDynamic;
                miSentLevel = pOLoader.CurrentLevelIndex;
            }

            Dictionary<UWObject, int> lOMaster = fMasterIndex(lOLevel);

            // Nothing sent yet: this feed names everything there is, and everything there no longer is.
            bool lbWhole = mOSent.Count == 0;

            if (!mOHeldThere.TryGetValue(pOLoader.CurrentLevelIndex, out HashSet<ushort> lOThere))
                mOHeldThere[pOLoader.CurrentLevelIndex] = lOThere = new HashSet<ushort>();

            mODelta.Clear();
            mOSeen.Clear();
            Array.Clear(mOBuckets, 0, Buckets);

            for (int liY = 0; liY < UWWorldScale.TilesPerAxis; liY++)
            {
                for (int liX = 0; liX < UWWorldScale.TilesPerAxis; liX++)
                {
                    UWTile lOTile = lOLevel.GetTile(liX, liY);

                    if (lOTile == null || lOTile.ObjectsInTile == null)
                        continue;

                    foreach (UWObject lOObject in lOTile.ObjectsInTile)
                    {
                        if (lOObject == null || lOObject.ID == 0 || lOObject is UWNpc)
                            continue;

                        ushort lyId = fHostId(lOObject, lOMaster);
                        byte[] lyNow = fEntry(lyId, liX, liY, lOObject);

                        mOSeen.Add(lyId);

                        if (pbWithCheck)
                            mOBuckets[lyId % Buckets] ^= fHash(lyNow);

                        if (!mOSent.TryGetValue(lyId, out byte[] lyBefore) || !fSame(lyBefore, lyNow))
                        {
                            mOSent[lyId] = lyNow;
                            mODelta.Add(lyNow);
                        }
                    }
                }
            }

            // Sent before, not in any tile list now: picked up, destroyed, carried off.
            mOGone.Clear();

            foreach (ushort lyId in mOSent.Keys)
            {
                if (!mOSeen.Contains(lyId))
                    mOGone.Add(lyId);
            }

            if (lbWhole)
            {
                foreach (ushort lyId in lOThere)
                {
                    if (!mOSeen.Contains(lyId))
                        mOGone.Add(lyId);
                }
            }

            // Numbers made up for this visit (FirstDynamic and up) mean nothing on the next.
            foreach (ushort lyId in mOSeen)
            {
                if (lyId < FirstDynamic)
                    lOThere.Add(lyId);
            }

            foreach (ushort lyId in mOGone)
            {
                mOSent.Remove(lyId);
                mODelta.Add(new[] { (byte)(lyId & 0xFF), (byte)(lyId >> 8), (byte)0 });

                if (mOObjectOf.TryGetValue(lyId, out UWObject lOGoneObject))
                {
                    mOObjectOf.Remove(lyId);
                    mOIdOf.Remove(lOGoneObject);
                }
            }

            foreach (byte[] lyFrame in CoopProtocol.EncodeWorld((byte)pOLoader.CurrentLevelIndex, puTick, mODelta))
                pONet.Send(lyFrame);

            if (pbWithCheck)
                pONet.Send(CoopProtocol.EncodeWorldCheck((byte)pOLoader.CurrentLevelIndex, puTick, new List<uint>(mOBuckets)));

            SentTotal += mODelta.Count;

            return mODelta.Count;
        }

        private ushort fHostId(UWObject pOObject, Dictionary<UWObject, int> pOMaster)
        {
            if (pOMaster.TryGetValue(pOObject, out int liIndex))
                return (ushort)liIndex;

            if (mOIdOf.TryGetValue(pOObject, out ushort lyId))
                return lyId;

            lyId = miNext++;

            if (miNext < FirstDynamic)
                miNext = FirstDynamic;

            mOIdOf[pOObject] = lyId;
            mOObjectOf[lyId] = pOObject;

            return lyId;
        }

        internal static Dictionary<UWObject, int> fMasterIndex(UWLevel pOLevel)
        {
            List<UWObject> lOMaster = pOLevel.Masterlist;
            Dictionary<UWObject, int> lOIndex = new Dictionary<UWObject, int>(lOMaster.Count);

            for (int liAt = UWLevArkLayout.MobileCount; liAt < lOMaster.Count; liAt++)
            {
                if (lOMaster[liAt] != null)
                    lOIndex[lOMaster[liAt]] = liAt;
            }

            return lOIndex;
        }

        private static byte[] fEntry(ushort pyId, int piTileX, int piTileY, UWObject pOObject)
        {
            byte[] lyEntry = new byte[RecordAt + UWObjectRecordCodec.RecordSize];

            lyEntry[0] = (byte)(pyId & 0xFF);
            lyEntry[1] = (byte)(pyId >> 8);
            lyEntry[2] = 1;
            lyEntry[3] = (byte)piTileX;
            lyEntry[4] = (byte)piTileY;
            UWObjectRecordCodec.Write(lyEntry, RecordAt, pOObject, pOObject.ID, 0, pOObject.Quantity);

            return lyEntry;
        }

        // ------------------------------------------------------------------ client

        // Returns how many entries changed something.
        public int Apply(UWLevelLoader pOLoader, List<byte[]> pOEntries)
        {
            UWLevel lOLevel = pOLoader.CurrentLevel;
            UWWorldEdit lOEdit = pOLoader.WorldEdit;
            int liChanged = 0;

            if (lOLevel == null || lOLevel.Masterlist == null || lOEdit == null)
                return 0;

            // This player's copies of what it just put down go first: the host numbers its objects knowing nothing of them, so one of
            // its new ones may come under a copy's number - it would be written into the copy and taken out with it.
            Tick();

            // The edits below raise the same events as the client's own actions; they are not forwarded.
            mbApplying = true;

            try
            {
                Dictionary<int, UWObject> lOCarried = fCarriedNumbers(lOLevel, lOEdit);
                Dictionary<int, UWObject> lOWaiting = fWaitingNumbers(lOLevel, pOLoader.CurrentLevelIndex);

                foreach (byte[] lyEntry in pOEntries)
                {
                    int liId = lyEntry[0] | (lyEntry[1] << 8);

                    if (lyEntry[2] != 0)
                        mOHostSays[(ushort)liId] = lyEntry;
                    else
                        mOHostSays.Remove((ushort)liId);

                    if (lyEntry[2] != 0 && lOCarried.TryGetValue(liId, out UWObject lOHeld))
                    {
                        fRenumber(lOLevel, lOHeld, liId);
                        lOCarried.Remove(liId);
                    }

                    // Put down before the host was on this level and still to be sent: it moves out of the way too.
                    if (lOWaiting.TryGetValue(liId, out UWObject lOWaits))
                    {
                        fRenumber(lOLevel, lOWaits, liId);
                        lOWaiting.Remove(liId);
                    }

                    if (fApplyOne(pOLoader, lOLevel, lOEdit, lyEntry))
                        liChanged++;
                }
            }
            finally
            {
                mbApplying = false;
            }

            AppliedTotal += liChanged;

            return liChanged;
        }

        // What this player carries lives in the level's own object slots, as in the original. The host numbers its objects
        // knowing nothing of that, so a new object of the host's may come under the number of a carried thing.
        private static Dictionary<int, UWObject> fCarriedNumbers(UWLevel pOLevel, UWWorldEdit pOEdit)
        {
            Dictionary<int, UWObject> lONumbers = new Dictionary<int, UWObject>();

            if (pOEdit.CarriedRoots == null)
                return lONumbers;

            // Things just taken up get their carried number now.
            pOEdit.SettleLeftSlots();

            foreach (UWObject lOObject in UWObjectLimitRules.WithContents(pOEdit.CarriedRoots()))
            {
                int liNumber = lOObject.SlotIndex > 0 ? lOObject.SlotIndex : pOLevel.Masterlist.IndexOf(lOObject);

                if (liNumber >= UWLevArkLayout.MobileCount)
                    lONumbers[liNumber] = lOObject;
            }

            return lONumbers;
        }

        // The things this player put down before the host was on this level, lying in the world until they are sent.
        private Dictionary<int, UWObject> fWaitingNumbers(UWLevel pOLevel, int piLevel)
        {
            Dictionary<int, UWObject> lONumbers = new Dictionary<int, UWObject>();

            foreach (Held lOHeld in mOHeld)
            {
                if (!lOHeld.Placed || lOHeld.Level != piLevel || !fInTile(pOLevel, lOHeld.Object))
                    continue;

                int liNumber = pOLevel.Masterlist.IndexOf(lOHeld.Object);

                if (liNumber >= UWLevArkLayout.MobileCount)
                    lONumbers[liNumber] = lOHeld.Object;
            }

            return lONumbers;
        }

        // The carried or waiting thing moves to a free number; the old one is the host's object's now.
        private static void fRenumber(UWLevel pOLevel, UWObject pOMine, int piNumber)
        {
            pOLevel.ClaimStaticSlot(piNumber);

            if (piNumber < pOLevel.Masterlist.Count && ReferenceEquals(pOLevel.Masterlist[piNumber], pOMine))
                pOLevel.Masterlist[piNumber] = null;

            int liNew = pOLevel.TakeStaticSlot();

            // A carried thing remembers its number itself; one lying in the world is found by it in the level's list.
            if (liNew > 0 && fInTile(pOLevel, pOMine))
            {
                while (pOLevel.Masterlist.Count <= liNew)
                    pOLevel.Masterlist.Add(null);

                pOLevel.Masterlist[liNew] = pOMine;
                pOMine.SlotIndex = 0;
            }
            else
            {
                pOMine.SlotIndex = liNew;
            }

            Debug.Log("[Coop] the host's new object takes number " + piNumber + " of a thing of this player's (kind 0x" + pOMine.ID.ToString("X2")
                + "), which moves to " + liNew);
        }

        // ------------------------------------------------------------------ client: forward its own world edits

        // Keeps the handlers on the current level's edit object (a level build makes a new one).
        public void Attach(UWLevelLoader pOLoader, CoopNet pONet)
        {
            mOLoader = pOLoader;
            mONet = pONet;

            AttachTo(pOLoader.WorldEdit);
        }

        // Also straight from the loader when it makes a new edit object (UWCoopHooks.WorldEditMade): what the game places
        // in the same frame as a change of level is seen too.
        public void AttachTo(UWWorldEdit pOEdit)
        {
            if (!Listening || ReferenceEquals(pOEdit, mOEdit))
                return;

            fUnhook();
            mOEdit = pOEdit;

            if (mOEdit != null)
            {
                mOEdit.ObjectPlaced += fOnLocalPlaced;
                mOEdit.ObjectRemoved += fOnLocalRemoved;
            }
        }

        public void Detach()
        {
            fUnhook();
            mOLocalPlaced.Clear();
            mOHeld.Clear();
        }

        private void fUnhook()
        {
            if (mOEdit != null)
            {
                mOEdit.ObjectPlaced -= fOnLocalPlaced;
                mOEdit.ObjectRemoved -= fOnLocalRemoved;
            }

            mOEdit = null;
        }

        // Another game: nothing held belongs to it.
        public void ClearHeld()
        {
            mOHeld.Clear();
        }

        // The client's game took an object out of the world (a pickup, a swapped door): the host takes it out too.
        private void fOnLocalRemoved(UWObject pOObject)
        {
            if (!Listening || mbApplying || mONet == null || mOLoader == null || mOLoader.CurrentLevel == null || pOObject == null || pOObject is UWNpc)
                return;

            // A copy still waiting to be taken out again (the host has been told it was put down; water or lava may swallow it
            // here at once): its number is this machine's alone, and naming it would take some other object from the host.
            if (mOLocalPlaced.Remove(pOObject))
                return;

            ushort lyId;

            if (mOIdOf.TryGetValue(pOObject, out ushort lyMade))
            {
                lyId = lyMade;
            }
            else if (fMasterIndex(mOLoader.CurrentLevel).TryGetValue(pOObject, out int liIndex))
            {
                lyId = (ushort)liIndex;
            }
            else
            {
                return;
            }

            if (!fHostHere)
            {
                // Put down and taken again before the host came: nothing to tell.
                int liPut = mOHeld.FindIndex(h => h.Placed && ReferenceEquals(h.Object, pOObject));

                if (liPut >= 0)
                    mOHeld.RemoveAt(liPut);
                else
                    fHold(new Held { Level = mOLoader.CurrentLevelIndex, Object = pOObject, Placed = false, Id = lyId });

                return;
            }

            fSendTaken(lyId, pOObject);
        }

        private void fSendTaken(ushort pyId, UWObject pOObject)
        {
            TakenSent++;
            mONet.Send(CoopProtocol.EncodeTaken((byte)mOLoader.CurrentLevelIndex, pyId));
            Debug.Log("[Coop] this player took object " + pyId + " (kind 0x" + pOObject.ID.ToString("X2") + ") out of the world - told the host");
        }

        private void fHold(Held pOHeld)
        {
            if (mOHeld.Count >= MostHeld)
                return;

            mOHeld.Add(pOHeld);
            Debug.Log("[Coop] this player " + (pOHeld.Placed ? "put" : "took") + " object 0x" + pOHeld.Object.ID.ToString("X2") + " on level " + (pOHeld.Level + 1)
                + " before the host was there: held until it is");
        }

        // Client: the host's feed is for this level now; what was held for it goes to the host.
        public void SendHeld()
        {
            if (mOHeld.Count == 0 || !fHostHere || mOLoader.CurrentLevel == null)
                return;

            int liSent = 0;

            foreach (Held lOHeld in mOHeld)
            {
                if (lOHeld.Level != mOLoader.CurrentLevelIndex)
                    continue;

                if (!lOHeld.Placed)
                {
                    fSendTaken(lOHeld.Id, lOHeld.Object);
                    liSent++;
                }
                else if (fInTile(mOLoader.CurrentLevel, lOHeld.Object))
                {
                    fSendPlaced(lOHeld.Object, lOHeld.Object.TileX, lOHeld.Object.TileY);
                    liSent++;
                }
            }

            Debug.Log("[Coop] " + liSent + " of " + mOHeld.Count + " held changes sent now that the host is on level " + (mOLoader.CurrentLevelIndex + 1));
            mOHeld.Clear();
        }

        // The client's game put an object into the world (a drop, a throw landing, a swapped door): the host puts it in, and
        // this copy goes away so the world holds only the host's (it comes back with the next world feed).
        private void fOnLocalPlaced(UWObject pOObject, int piTileX, int piTileY)
        {
            if (!Listening || mbApplying || mONet == null || mOLoader == null || pOObject == null || pOObject is UWNpc)
                return;

            if (!fHostHere)
            {
                fHold(new Held { Level = mOLoader.CurrentLevelIndex, Object = pOObject, Placed = true });

                return;
            }

            fSendPlaced(pOObject, piTileX, piTileY);
        }

        private void fSendPlaced(UWObject pOObject, int piTileX, int piTileY)
        {
            byte[] lyRecord = new byte[UWObjectRecordCodec.RecordSize];

            UWObjectRecordCodec.Write(lyRecord, 0, pOObject, pOObject.ID, 0, pOObject.Quantity);
            PlacedSent++;
            mONet.Send(CoopProtocol.EncodePlaced(new CoopProtocol.PlacedObject
            {
                Level = (byte)mOLoader.CurrentLevelIndex,
                Record = lyRecord,
                TileX = (byte)piTileX,
                TileY = (byte)piTileY,
                XPos = pOObject.XPos,
                YPos = pOObject.YPos,
                ZPos = (ushort)Mathf.Clamp(pOObject.ZPos, 0, ushort.MaxValue)
            }));
            mOLocalPlaced.Add(pOObject);
            Debug.Log("[Coop] this player put object 0x" + pOObject.ID.ToString("X2") + " into tile (" + piTileX + "," + piTileY + ") - told the host");
        }

        // Next frame: take the client's own copy of what it placed out again.
        public void Tick()
        {
            if (mOLocalPlaced.Count == 0 || mOEdit == null)
                return;

            mbApplying = true;

            try
            {
                foreach (UWObject lOObject in mOLocalPlaced)
                {
                    if (lOObject != null && mOLoader != null && mOLoader.CurrentLevel != null && fInTile(mOLoader.CurrentLevel, lOObject))
                        mOEdit.Remove(lOObject);
                }
            }
            finally
            {
                mbApplying = false;
            }

            mOLocalPlaced.Clear();
        }

        // ------------------------------------------------------------------ host: do what the client's game did

        public void OnTaken(UWLevelLoader pOLoader, ushort pyId)
        {
            UWLevel lOLevel = pOLoader.CurrentLevel;

            if (lOLevel == null || lOLevel.Masterlist == null)
                return;

            UWObject lOObject = null;

            if (mOObjectOf.TryGetValue(pyId, out UWObject lOMade))
                lOObject = lOMade;
            else if (pyId >= UWLevArkLayout.MobileCount && pyId < lOLevel.Masterlist.Count)
                lOObject = lOLevel.Masterlist[pyId];

            if (lOObject == null || !fInTile(lOLevel, lOObject))
            {
                Debug.Log("[Coop] the client took object " + pyId + ", but it is not in the world here (already gone)");

                return;
            }

            TakenReceived++;
            pOLoader.WorldEdit.Remove(lOObject);
            Debug.Log("[Coop] the client took object " + pyId + " (kind 0x" + lOObject.ID.ToString("X2") + ") - removed from the world");
        }

        public void OnPlaced(UWLevelLoader pOLoader, CoopProtocol.PlacedObject pOPlaced)
        {
            UWLevel lOLevel = pOLoader.CurrentLevel;

            if (lOLevel == null)
                return;

            ushort lyKind = (ushort)UWObjectRecordCodec.ReadId(pOPlaced.Record, 0);
            UWObject lOObject = new UWObject(lyKind);

            UWObjectRecordCodec.Read(pOPlaced.Record, 0, lOObject);

            if (pOLoader.UWDataImporter != null)
                UWObjectAppearance.Apply(lOObject, pOLoader.UWDataImporter.Textures, lOLevel.TextureInfos);

            PlacedReceived++;

            UWWorldEdit.PlaceResult leResult = pOLoader.WorldEdit.Place(lOObject, pOPlaced.TileX, pOPlaced.TileY, pOPlaced.XPos, pOPlaced.YPos, pOPlaced.ZPos,
                true, UWWorldEdit.Arrival.PutDown);

            Debug.Log("[Coop] the client put object 0x" + lyKind.ToString("X2") + " into tile (" + pOPlaced.TileX + "," + pOPlaced.TileY + ") -> " + leResult);
        }

        private UWObject fResolve(UWLevel pOLevel, ushort pyId)
        {
            if (mOObjectOf.TryGetValue(pyId, out UWObject lOMade))
                return lOMade;

            return pyId >= UWLevArkLayout.MobileCount && pyId < pOLevel.Masterlist.Count ? pOLevel.Masterlist[pyId] : null;
        }

        private bool fApplyOne(UWLevelLoader pOLoader, UWLevel pOLevel, UWWorldEdit pOEdit, byte[] pyEntry)
        {
            ushort lyId = (ushort)(pyEntry[0] | (pyEntry[1] << 8));
            UWObject lOObject = fResolve(pOLevel, lyId);

            // What the level's list holds under this number may be something the host knows by a number of its own (this game gave
            // it that one): it is not this entry's object.
            if (lOObject != null && mOIdOf.TryGetValue(lOObject, out ushort lyKnown) && lyKnown != lyId)
                lOObject = null;

            bool lbIn = lOObject != null && lOObject.ID != 0 && fInTile(pOLevel, lOObject);

            if (pyEntry[2] == 0)
            {
                if (lOObject == null)
                    return false;

                if (lbIn)
                    pOEdit.Remove(lOObject);

                if (mOObjectOf.Remove(lyId))
                    mOIdOf.Remove(lOObject);

                return lbIn;
            }

            int liTileX = pyEntry[3];
            int liTileY = pyEntry[4];
            ushort lyKind = (ushort)UWObjectRecordCodec.ReadId(pyEntry, RecordAt);
            bool lbChanged = false;

            // A different kind of object under this id (a slot taken again): the old picture goes, a fresh object comes.
            if (lOObject == null || lOObject.ID != lyKind)
            {
                if (lbIn)
                    pOEdit.Remove(lOObject);

                lOObject = new UWObject(lyKind);
                fRegister(pOLevel, lyId, lOObject);
                lbIn = false;
                lbChanged = true;
            }

            ushort lyLink = lOObject.Link;

            UWObjectRecordCodec.Read(pyEntry, RecordAt, lOObject);
            lOObject.Link = lyLink;

            if (pOLoader.UWDataImporter != null)
                UWObjectAppearance.Apply(lOObject, pOLoader.UWDataImporter.Textures, pOLevel.TextureInfos);

            if (lbIn && (lOObject.TileX != liTileX || lOObject.TileY != liTileY))
            {
                pOEdit.Move(lOObject, liTileX, liTileY);
                lbChanged = true;
            }

            if (!lbIn)
            {
                pOEdit.AddAtHead(lOObject, liTileX, liTileY);
                fKeepNumber(pOLevel, lOObject, lyId);
                lbChanged = true;
            }

            return lbChanged;
        }

        // Adding it, the game's own numbering may have moved the host's object on: a number can be held for a moment by something of
        // this machine's alone (the puff of an arrow's impact). It stays under the host's number, or the two worlds drift apart.
        private static void fKeepNumber(UWLevel pOLevel, UWObject pOObject, int piNumber)
        {
            List<UWObject> lOMaster = pOLevel.Masterlist;

            if (piNumber < UWLevArkLayout.MobileCount || piNumber >= FirstDynamic || (piNumber < lOMaster.Count && ReferenceEquals(lOMaster[piNumber], pOObject)))
                return;

            int liMoved = lOMaster.IndexOf(pOObject);

            if (liMoved >= UWLevArkLayout.MobileCount)
            {
                lOMaster[liMoved] = null;
                pOLevel.ReturnStaticSlot(liMoved);
            }

            while (lOMaster.Count <= piNumber)
                lOMaster.Add(null);

            lOMaster[piNumber] = pOObject;
            pOLevel.ClaimStaticSlot(piNumber);
        }

        // Client: the number the host knows this thing by; false for one the host does not know (a copy on its way out).
        public bool TryIdOf(UWLevel pOLevel, UWObject pOObject, out ushort pyId)
        {
            pyId = 0;

            if (pOLevel == null || pOLevel.Masterlist == null || pOObject == null || mOLocalPlaced.Contains(pOObject) || !fInTile(pOLevel, pOObject))
                return false;

            if (mOIdOf.TryGetValue(pOObject, out pyId))
                return true;

            int liIndex = pOLevel.Masterlist.IndexOf(pOObject);

            if (liIndex < UWLevArkLayout.MobileCount)
                return false;

            pyId = (ushort)liIndex;

            return true;
        }

        // Host: a blow of the client's on a thing of the world (a door, a barrel); it lands here and the change goes back with
        // the world.
        public void OnDamaged(UWLevelLoader pOLoader, ushort pyId, int piAmount, int piType)
        {
            UWLevel lOLevel = pOLoader.CurrentLevel;

            if (lOLevel == null || lOLevel.Masterlist == null)
                return;

            UWObject lOObject = fResolve(lOLevel, pyId);

            if (lOObject == null || !fInTile(lOLevel, lOObject) || !pOLoader.TryGetEntity(lOObject, out UWEntityInfo lOEntity) || lOEntity == null)
                return;

            UWDamageable lOBody = lOEntity.GetComponentInParent<UWDamageable>();

            if (lOBody == null)
                return;

            Debug.Log("[Coop] a blow of the other player's on object " + pyId + " (kind 0x" + lOObject.ID.ToString("X2") + "): " + piAmount + " damage, type " + piType);
            lOBody.ApplyDamage(piAmount, piType, UWCritterBrain.PlayerIndex);
        }

        private void fRegister(UWLevel pOLevel, ushort pyId, UWObject pOObject)
        {
            if (pyId >= UWLevArkLayout.MobileCount && pyId < pOLevel.Masterlist.Count)
            {
                pOLevel.Masterlist[pyId] = pOObject;

                return;
            }

            mOObjectOf[pyId] = pOObject;
            mOIdOf[pOObject] = pyId;
        }

        // Every object in the tile lists as the sync sees it, one line each: number, square, record (for the tests, to name the
        // object behind a difference).
        public List<string> Dump(UWLevelLoader pOLoader)
        {
            List<string> lsLines = new List<string>();
            UWLevel lOLevel = pOLoader.CurrentLevel;

            if (lOLevel == null || lOLevel.Masterlist == null)
                return lsLines;

            Dictionary<UWObject, int> lOMaster = fMasterIndex(lOLevel);

            for (int liY = 0; liY < UWWorldScale.TilesPerAxis; liY++)
            {
                for (int liX = 0; liX < UWWorldScale.TilesPerAxis; liX++)
                {
                    UWTile lOTile = lOLevel.GetTile(liX, liY);

                    if (lOTile == null || lOTile.ObjectsInTile == null)
                        continue;

                    foreach (UWObject lOObject in lOTile.ObjectsInTile)
                    {
                        if (lOObject == null || lOObject.ID == 0 || lOObject is UWNpc)
                            continue;

                        ushort lyId = Unknown;

                        if (lOMaster.TryGetValue(lOObject, out int liIndex))
                            lyId = (ushort)liIndex;
                        else if (mOIdOf.TryGetValue(lOObject, out ushort lyMade))
                            lyId = lyMade;

                        byte[] lyEntry = fEntry(lyId, liX, liY, lOObject);

                        lsLines.Add(lyId + " " + liX + "," + liY + " 0x" + lOObject.ID.ToString("X3") + " " + BitConverter.ToString(lyEntry, RecordAt));
                    }
                }
            }

            return lsLines;
        }

        // Compares the client's live tile lists with the host's bucket hashes; returns a one-line report.
        public string Check(UWLevelLoader pOLoader, List<uint> pOExpected, out bool pbDiffers)
        {
            UWLevel lOLevel = pOLoader.CurrentLevel;
            StringBuilder lOWhere = new StringBuilder();
            int liDiffer = 0;
            int liUnknown = 0;

            if (lOLevel != null && lOLevel.Masterlist != null)
            {
                Dictionary<UWObject, int> lOMaster = fMasterIndex(lOLevel);
                uint[] luBuckets = new uint[Buckets];

                for (int liY = 0; liY < UWWorldScale.TilesPerAxis; liY++)
                {
                    for (int liX = 0; liX < UWWorldScale.TilesPerAxis; liX++)
                    {
                        UWTile lOTile = lOLevel.GetTile(liX, liY);

                        if (lOTile == null || lOTile.ObjectsInTile == null)
                            continue;

                        foreach (UWObject lOObject in lOTile.ObjectsInTile)
                        {
                            if (lOObject == null || lOObject.ID == 0 || lOObject is UWNpc)
                                continue;

                            ushort lyId = Unknown;

                            if (lOMaster.TryGetValue(lOObject, out int liIndex))
                                lyId = (ushort)liIndex;
                            else if (mOIdOf.TryGetValue(lOObject, out ushort lyMade))
                                lyId = lyMade;
                            else
                                liUnknown++;

                            luBuckets[lyId % Buckets] ^= fHash(fEntry(lyId, liX, liY, lOObject));
                        }
                    }
                }

                for (int liAt = 0; liAt < pOExpected.Count && liAt < Buckets; liAt++)
                {
                    if (luBuckets[liAt] != pOExpected[liAt])
                    {
                        liDiffer++;
                        lOWhere.Append(liAt).Append(' ');
                    }
                }
            }

            Checked++;
            pbDiffers = liDiffer > 0;

            if (pbDiffers)
            {
                ChecksWithDifferences++;

                // Named once, and again when it is something else.
                string lsWhich = fDifference(pOLoader, pOExpected);

                if (lsWhich != msLastDifference)
                {
                    msLastDifference = lsWhich;
                    Debug.Log("[Coop] world check differs in: " + lsWhich);
                }
            }

            return Buckets + " buckets, " + liDiffer + " differ" + (liDiffer > 0 ? " [" + lOWhere.ToString().Trim() + "]" : string.Empty)
                + ", " + liUnknown + " objects here the host does not know";
        }

        // The things behind the buckets that differ: here and not the host's, the host's and not here, or not alike.
        private string fDifference(UWLevelLoader pOLoader, List<uint> pOExpected)
        {
            const int Most = 8;

            List<string> lsFound = new List<string>();
            HashSet<ushort> lOHere = new HashSet<ushort>();
            int liMore = 0;

            foreach (string lsLine in Dump(pOLoader))
            {
                // "number tileX,tileY 0xKIND record" (Dump).
                string[] lsParts = lsLine.Split(' ');
                ushort lyId = ushort.Parse(lsParts[0]);

                lOHere.Add(lyId);

                if (mOHostSays.TryGetValue(lyId, out byte[] lySays))
                {
                    string lsSays = lySays[3] + "," + lySays[4];

                    if (lsSays == lsParts[1] && BitConverter.ToString(lySays, RecordAt) == lsParts[3])
                        continue;

                    if (lsFound.Count < Most)
                        lsFound.Add("#" + lyId + " here " + lsParts[1] + " " + lsParts[3] + ", the host's " + lsSays + " " + BitConverter.ToString(lySays, RecordAt));
                    else
                        liMore++;
                }
                else if (lsFound.Count < Most)
                {
                    lsFound.Add("#" + lyId + " only here: " + lsParts[2] + " at " + lsParts[1]);
                }
                else
                {
                    liMore++;
                }
            }

            foreach (KeyValuePair<ushort, byte[]> lOSays in mOHostSays)
            {
                if (lOHere.Contains(lOSays.Key))
                    continue;

                if (lsFound.Count < Most)
                    lsFound.Add("#" + lOSays.Key + " only the host's, at " + lOSays.Value[3] + "," + lOSays.Value[4]);
                else
                    liMore++;
            }

            return string.Join("; ", lsFound) + (liMore > 0 ? "; and " + liMore + " more" : string.Empty);
        }

        private static bool fInTile(UWLevel pOLevel, UWObject pOObject)
        {
            if (pOObject.TileX < 0 || pOObject.TileX >= UWWorldScale.TilesPerAxis || pOObject.TileY < 0 || pOObject.TileY >= UWWorldScale.TilesPerAxis)
                return false;

            UWTile lOTile = pOLevel.GetTile(pOObject.TileX, pOObject.TileY);

            return lOTile != null && lOTile.ObjectsInTile != null && lOTile.ObjectsInTile.Contains(pOObject);
        }

        private static uint fHash(byte[] pyBytes)
        {
            uint luHash = 2166136261;

            foreach (byte lyByte in pyBytes)
                luHash = (luHash ^ lyByte) * 16777619;

            return luHash;
        }

        private static bool fSame(byte[] pyA, byte[] pyB)
        {
            if (pyA.Length != pyB.Length)
                return false;

            for (int liAt = 0; liAt < pyA.Length; liAt++)
            {
                if (pyA[liAt] != pyB[liAt])
                    return false;
            }

            return true;
        }
    }
}
