using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UWDataImport.UWData;

namespace UWCoop
{
    // Creature sync. The host runs every brain and sends each creature's record when it changes; a client
    // runs none (UWCritterDriver gate) and writes what it receives into its own records and pictures.
    //
    // Entry = index, tile x, tile y, 27-byte mobile record with the chain link zeroed (the client keeps its
    // own tile lists). Checks are per-creature FNV hashes of the same bytes, taken from the client's live
    // records, so a mismatch means something besides the host changed a creature.
    public sealed class CoopCreatures
    {
        private const int RecordAt = 3;

        private readonly byte[][] mOSent = new byte[256][];
        private readonly List<byte[]> mODelta = new List<byte[]>();
        private readonly List<KeyValuePair<byte, uint>> mOChecks = new List<KeyValuePair<byte, uint>>();
        private readonly bool[] mOPresent = new bool[256];
        private int miSentLevel = -1;

        // Client: creatures this window has that the host's check list lacks, seen at the last check.
        private readonly HashSet<int> mOExtraBefore = new HashSet<int>();

        public int SentTotal { get; private set; }

        public int RemovedTotal { get; private set; }

        public int AppliedTotal { get; private set; }

        public int Checked { get; private set; }

        public int ChecksWithDifferences { get; private set; }

        public static byte[] Snapshot(UWCritter pOCritter)
        {
            UWNpc lONpc = pOCritter.Record.Npc;
            byte[] lyEntry = new byte[CoopProtocol.CreatureEntrySize];

            lyEntry[0] = (byte)pOCritter.Index;
            lyEntry[1] = (byte)lONpc.TileX;
            lyEntry[2] = (byte)lONpc.TileY;
            UWObjectRecordCodec.Write(lyEntry, RecordAt, lONpc, lONpc.ID, 0, lONpc.Quantity);
            UWNpcRecordCodec.Write(lyEntry, RecordAt + UWObjectRecordCodec.RecordSize, lONpc);

            return lyEntry;
        }

        public static uint Hash(byte[] pyEntry)
        {
            uint luHash = 2166136261;

            foreach (byte lyByte in pyEntry)
                luHash = (luHash ^ lyByte) * 16777619;

            return luHash;
        }

        // Next tick sends everything again (new peer, peer changed level).
        public void ResendAll()
        {
            Array.Clear(mOSent, 0, mOSent.Length);
        }

        // This machine changed level.
        public void LevelChanged()
        {
            ResendAll();
            mOExtraBefore.Clear();
        }

        // Host side. Returns the number of records sent.
        public int HostTick(CoopNet pONet, int piLevel, uint puTick, bool pbWithCheck)
        {
            if (piLevel != miSentLevel)
            {
                ResendAll();
                miSentLevel = piLevel;
            }

            mODelta.Clear();
            mOChecks.Clear();
            Array.Clear(mOPresent, 0, mOPresent.Length);

            foreach (UWCritter lOCritter in UWCritter.Active)
            {
                int liIndex = lOCritter.Index;

                if (liIndex <= 1 || liIndex > 255 || lOCritter.Record == null)
                    continue;

                mOPresent[liIndex] = true;

                byte[] lyNow = Snapshot(lOCritter);

                if (pbWithCheck)
                    mOChecks.Add(new KeyValuePair<byte, uint>((byte)liIndex, Hash(lyNow)));

                if (mOSent[liIndex] == null || !fSame(mOSent[liIndex], lyNow))
                {
                    mOSent[liIndex] = lyNow;
                    mODelta.Add(lyNow);
                }
            }

            // Sent before, not there any more: the creature died or left. Tell the client once.
            for (int liIndex = 2; liIndex < mOSent.Length; liIndex++)
            {
                if (mOSent[liIndex] == null || mOPresent[liIndex])
                    continue;

                byte[] lyGone = new byte[CoopProtocol.CreatureEntrySize];

                lyGone[0] = (byte)liIndex;
                lyGone[1] = CoopProtocol.RemovedTile;
                lyGone[2] = CoopProtocol.RemovedTile;
                mODelta.Add(lyGone);
                mOSent[liIndex] = null;
                RemovedTotal++;
            }

            foreach (byte[] lyFrame in CoopProtocol.EncodeCreatures((byte)piLevel, puTick, mODelta))
                pONet.Send(lyFrame);

            if (pbWithCheck)
                pONet.Send(CoopProtocol.EncodeCheck((byte)piLevel, puTick, mOChecks));

            SentTotal += mODelta.Count;

            return mODelta.Count;
        }

        // Client side. Returns how many creatures were found and updated.
        public int Apply(UWLevelLoader pOLoader, List<byte[]> pOEntries)
        {
            int liApplied = 0;

            foreach (byte[] lyEntry in pOEntries)
            {
                UWCritter lOCritter = UWCritter.AtIndex(lyEntry[0]);

                // One the host made while playing (the night's respawn, a summons, a trap's): made here too.
                if (lOCritter == null && lyEntry[1] != CoopProtocol.RemovedTile && fMakePuppet(pOLoader, lyEntry))
                    lOCritter = UWCritter.AtIndex(lyEntry[0]);

                if (lOCritter == null || lOCritter.Record == null)
                    continue;

                UWNpc lONpc = lOCritter.Record.Npc;

                // Gone on the host: its remains and loot arrive as world objects, so just drop the puppet.
                if (lyEntry[1] == CoopProtocol.RemovedTile)
                {
                    pOLoader.WorldEdit.Forget(lONpc);
                    UnityEngine.Object.Destroy(lOCritter.gameObject);
                    RemovedTotal++;
                    Debug.Log("[Coop] creature " + lyEntry[0] + " is gone on the host, puppet removed");

                    continue;
                }

                int liTileX = lyEntry[1];
                int liTileY = lyEntry[2];
                bool lbFar = Mathf.Abs(lONpc.TileX - liTileX) > 1 || Mathf.Abs(lONpc.TileY - liTileY) > 1;
                ushort lyLink = lONpc.Link;

                UWObjectRecordCodec.Read(lyEntry, RecordAt, lONpc);
                lONpc.Link = lyLink;
                UWNpcRecordCodec.Read(lyEntry, RecordAt + UWObjectRecordCodec.RecordSize, lONpc);

                if (lONpc.TileX != liTileX || lONpc.TileY != liTileY)
                    pOLoader.WorldEdit.Move(lONpc, liTileX, liTileY);

                if (lbFar)
                    lOCritter.SetBodyNow();
                else
                    lOCritter.PlaceBody(lOCritter.Record.Interval);

                lOCritter.ShowMotion(new UWCritterBrain.Motion(lOCritter.Record, false, false));
                liApplied++;
            }

            AppliedTotal += liApplied;

            return liApplied;
        }

        public int PuppetsMade { get; private set; }

        public int LastMissing { get; private set; }

        // A creature the host made while playing: the same object at the same number here, put down as the game puts a new
        // one (so its picture is built), with the host's record. Only into a slot that is free here - a creature of the
        // level's own that has no picture yet keeps its slot. False when it could not be made.
        private bool fMakePuppet(UWLevelLoader pOLoader, byte[] pyEntry)
        {
            UWLevel lOLevel = pOLoader.CurrentLevel;
            int liIndex = pyEntry[0];

            if (lOLevel == null || liIndex <= 1 || pOLoader.UWDataImporter == null)
                return false;

            UWNpc lONpc = UWObjectFactory.Create(UWObjectRecordCodec.ReadId(pyEntry, RecordAt), pOLoader.UWDataImporter) as UWNpc;

            if (lONpc == null)
                return false;

            UWObjectRecordCodec.Read(pyEntry, RecordAt, lONpc);
            lONpc.Link = 0;
            UWNpcRecordCodec.Read(pyEntry, RecordAt + UWObjectRecordCodec.RecordSize, lONpc);
            lONpc.WasSpawned = true;

            if (!lOLevel.ClaimMobileSlot(lONpc, liIndex))
                return false;

            if (!pOLoader.PlaceRestingObject(lONpc, pyEntry[1], pyEntry[2], UWWorldEdit.Arrival.PutDown))
            {
                lOLevel.ReleaseMobileSlotAt(liIndex);
                Debug.LogWarning("[Coop] creature " + liIndex + " the host made could not be put down here");

                return false;
            }

            PuppetsMade++;
            Debug.Log("[Coop] creature " + liIndex + " (object 0x" + lONpc.ID.ToString("X") + ") the host made is made here too, on " + pyEntry[1] + "/" + pyEntry[2]
                + (UWCritter.AtIndex(liIndex) != null ? string.Empty : " - NO picture"));

            return true;
        }

        // Compares the client's live records with the host's hashes; returns a one-line report.
        public string Check(UWLevelLoader pOLoader, List<KeyValuePair<byte, uint>> pOExpected, out bool pbDiffers)
        {
            int liDiffer = 0;
            int liMissing = 0;
            StringBuilder lOWhere = new StringBuilder();
            HashSet<int> lOExtraNow = new HashSet<int>();
            HashSet<int> lOHostHas = new HashSet<int>();

            foreach (KeyValuePair<byte, uint> lOExpected in pOExpected)
                lOHostHas.Add(lOExpected.Key);

            // Creatures here that the host does not have (left from an earlier visit of this level, or made here): after two
            // checks in a row they are dropped, so the world is the host's.
            List<UWCritter> lOExtra = null;

            foreach (UWCritter lOCritter in UWCritter.Active)
            {
                if (lOCritter == null || lOCritter.Index <= 1 || lOCritter.Index > 255 || lOHostHas.Contains(lOCritter.Index))
                    continue;

                lOExtraNow.Add(lOCritter.Index);

                if (mOExtraBefore.Contains(lOCritter.Index))
                {
                    if (lOExtra == null)
                        lOExtra = new List<UWCritter>();

                    lOExtra.Add(lOCritter);
                }
            }

            if (lOExtra != null)
            {
                foreach (UWCritter lOCritter in lOExtra)
                {
                    Debug.Log("[Coop] creature " + lOCritter.Index + " is not in the host's world, puppet removed");
                    pOLoader.WorldEdit.Forget(lOCritter.Record.Npc);
                    UnityEngine.Object.Destroy(lOCritter.gameObject);
                    RemovedTotal++;
                    lOExtraNow.Remove(lOCritter.Index);
                }
            }

            mOExtraBefore.Clear();
            mOExtraBefore.UnionWith(lOExtraNow);

            foreach (KeyValuePair<byte, uint> lOExpected in pOExpected)
            {
                UWCritter lOCritter = UWCritter.AtIndex(lOExpected.Key);

                if (lOCritter == null || lOCritter.Record == null)
                {
                    liMissing++;

                    continue;
                }

                if (Hash(Snapshot(lOCritter)) != lOExpected.Value)
                {
                    liDiffer++;

                    if (liDiffer <= 6)
                        lOWhere.Append(lOExpected.Key).Append(' ');
                }
            }

            Checked++;
            pbDiffers = liDiffer > 0 || liMissing > 0;
            LastMissing = liMissing;

            if (pbDiffers)
                ChecksWithDifferences++;

            return pOExpected.Count + " creatures, " + liDiffer + " differ" + (liDiffer > 0 ? " [" + lOWhere.ToString().Trim() + "]" : string.Empty)
                + ", " + liMissing + " missing";
        }

        private static bool fSame(byte[] pyA, byte[] pyB)
        {
            for (int liAt = 0; liAt < pyA.Length; liAt++)
            {
                if (pyA[liAt] != pyB[liAt])
                    return false;
            }

            return true;
        }
    }
}
