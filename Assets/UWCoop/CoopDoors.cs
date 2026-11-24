using System.Collections.Generic;
using UnityEngine;
using UWDataImport.UWData;

namespace UWCoop
{
    // Door sync. A door's open state lives in its moving leaf, not in its record, so the host sends it by master
    // index when it changes and the client moves its own leaf to match (UWDoor.CoopFollow, no triggers).
    public sealed class CoopDoors
    {
        private readonly Dictionary<ushort, byte> mOSent = new Dictionary<ushort, byte>();
        private readonly List<KeyValuePair<ushort, byte>> mODelta = new List<KeyValuePair<ushort, byte>>();
        private int miSentLevel = -1;
        private float mfNextFull;

        public int SentTotal { get; private set; }

        public int AppliedTotal { get; private set; }

        public void ResendAll()
        {
            mOSent.Clear();
        }

        public void HostTick(CoopNet pONet, UWLevelLoader pOLoader)
        {
            UWLevel lOLevel = pOLoader.CurrentLevel;

            if (lOLevel == null || lOLevel.Masterlist == null)
                return;

            // A full list now and then puts right a door the client moved by itself.
            if (pOLoader.CurrentLevelIndex != miSentLevel || Time.unscaledTime >= mfNextFull)
            {
                ResendAll();
                miSentLevel = pOLoader.CurrentLevelIndex;
                mfNextFull = Time.unscaledTime + 3f;
            }

            Dictionary<UWObject, int> lOMaster = CoopWorld.fMasterIndex(lOLevel);

            mODelta.Clear();

            foreach (UWDoor lODoor in UWDoor.All)
            {
                if (lODoor == null || lODoor.Data == null || !lOMaster.TryGetValue(lODoor.Data, out int liIndex))
                    continue;

                byte lyState = (byte)(lODoor.IsHeadingClosed ? 1 : 0);
                ushort lyId = (ushort)liIndex;

                if (!mOSent.TryGetValue(lyId, out byte lyBefore) || lyBefore != lyState)
                {
                    mOSent[lyId] = lyState;
                    mODelta.Add(new KeyValuePair<ushort, byte>(lyId, lyState));
                }
            }

            if (mODelta.Count == 0)
                return;

            pONet.Send(CoopProtocol.EncodeDoors((byte)pOLoader.CurrentLevelIndex, mODelta));
            SentTotal += mODelta.Count;
        }

        // Returns how many doors had to move.
        public int Apply(UWLevelLoader pOLoader, List<KeyValuePair<ushort, byte>> pODoors)
        {
            UWLevel lOLevel = pOLoader.CurrentLevel;

            if (lOLevel == null || lOLevel.Masterlist == null)
                return 0;

            Dictionary<UWObject, int> lOMaster = CoopWorld.fMasterIndex(lOLevel);
            Dictionary<int, UWDoor> lODoors = new Dictionary<int, UWDoor>();

            foreach (UWDoor lODoor in UWDoor.All)
            {
                if (lODoor != null && lODoor.Data != null && lOMaster.TryGetValue(lODoor.Data, out int liIndex))
                    lODoors[liIndex] = lODoor;
            }

            int liMoved = 0;

            foreach (KeyValuePair<ushort, byte> lOState in pODoors)
            {
                if (!lODoors.TryGetValue(lOState.Key, out UWDoor lODoor))
                    continue;

                bool lbClosed = lOState.Value != 0;

                if (lODoor.IsHeadingClosed == lbClosed)
                    continue;

                lODoor.CoopFollow(lbClosed);
                liMoved++;
                Debug.Log("[Coop] door " + lOState.Key + " " + (lbClosed ? "shuts" : "opens") + " with the host");
            }

            AppliedTotal += liMoved;

            return liMoved;
        }
    }
}
