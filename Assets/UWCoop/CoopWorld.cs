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

        public int SentTotal { get; private set; }

        public int AppliedTotal { get; private set; }

        public int Checked { get; private set; }

        public int ChecksWithDifferences { get; private set; }

        public void ResendAll()
        {
            mOSent.Clear();
        }

        // ------------------------------------------------------------------ host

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

            foreach (byte[] lyEntry in pOEntries)
            {
                if (fApplyOne(pOLoader, lOLevel, lOEdit, lyEntry))
                    liChanged++;
            }

            AppliedTotal += liChanged;

            return liChanged;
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
                lbChanged = true;
            }

            return lbChanged;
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
                ChecksWithDifferences++;

            return Buckets + " buckets, " + liDiffer + " differ" + (liDiffer > 0 ? " [" + lOWhere.ToString().Trim() + "]" : string.Empty)
                + ", " + liUnknown + " objects here the host does not know";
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
