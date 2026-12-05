using System.Collections.Generic;
using UnityEngine;
using UWDataImport.UWData;

namespace UWCoop
{
    // Door sync. A door's open state lives in its moving leaf, so it is sent by master index and the other side moves its
    // own leaf to match (UWDoor.CoopFollow, no triggers: whoever used the door has run them). The host sends what its
    // doors do; the client sends what its own game does to a door and, until the host agrees, does not follow the host's
    // older word on it.
    public sealed class CoopDoors
    {
        private const float HoldSeconds = 2f;

        private readonly Dictionary<ushort, byte> mOSent = new Dictionary<ushort, byte>();
        private readonly List<KeyValuePair<ushort, byte>> mODelta = new List<KeyValuePair<ushort, byte>>();
        private int miSentLevel = -1;
        private float mfNextFull;

        // Client: how each door stood when last looked at, and the doors it has told the host about.
        private readonly Dictionary<ushort, byte> mOSeen = new Dictionary<ushort, byte>();
        private readonly Dictionary<ushort, float> mOHeld = new Dictionary<ushort, float>();
        private int miSeenLevel = -1;

        public int SentTotal { get; private set; }

        public int AppliedTotal { get; private set; }

        public int UsedTotal { get; private set; }

        public void ResendAll()
        {
            mOSent.Clear();
        }

        // Another level or another game: what was seen belongs to the old one.
        public void Forget()
        {
            mOSeen.Clear();
            mOHeld.Clear();
            miSeenLevel = -1;
        }

        // Client: the host's world sync just remade this door; how it stands now is not this player's doing.
        public void SetByHost(ushort pyId)
        {
            mOSeen.Remove(pyId);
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

        // Client, every frame while it mirrors the host: doors its own game moved go to the host.
        public void ClientTick(CoopNet pONet, UWLevelLoader pOLoader)
        {
            UWLevel lOLevel = pOLoader.CurrentLevel;

            if (lOLevel == null || lOLevel.Masterlist == null)
                return;

            if (pOLoader.CurrentLevelIndex != miSeenLevel)
            {
                Forget();
                miSeenLevel = pOLoader.CurrentLevelIndex;
            }

            Dictionary<UWObject, int> lOMaster = CoopWorld.fMasterIndex(lOLevel);

            foreach (UWDoor lODoor in UWDoor.All)
            {
                if (lODoor == null || lODoor.Data == null || !lOMaster.TryGetValue(lODoor.Data, out int liIndex))
                    continue;

                byte lyState = (byte)(lODoor.IsHeadingClosed ? 1 : 0);
                ushort lyId = (ushort)liIndex;

                if (mOSeen.TryGetValue(lyId, out byte lyBefore) && lyBefore != lyState)
                {
                    mOHeld[lyId] = Time.unscaledTime + HoldSeconds;
                    UsedTotal++;
                    pONet.Send(CoopProtocol.EncodeDoorUse((byte)pOLoader.CurrentLevelIndex, lyId, lyState != 0));
                    Debug.Log("[Coop] door " + lyId + " " + (lyState != 0 ? "shut" : "opened") + " here - told the host");
                }

                mOSeen[lyId] = lyState;
            }
        }

        // Host: the client's game moved a door.
        public void OnUse(UWLevelLoader pOLoader, ushort pyId, bool pbClosed, string psWho)
        {
            if (!fDoors(pOLoader).TryGetValue(pyId, out UWDoor lODoor) || lODoor.IsHeadingClosed == pbClosed)
                return;

            lODoor.CoopFollow(pbClosed);
            UsedTotal++;
            Debug.Log("[Coop] door " + pyId + " " + (pbClosed ? "shuts" : "opens") + " as " + psWho + " did");
        }

        // Client: the host's word. Returns how many doors had to move.
        public int Apply(UWLevelLoader pOLoader, List<KeyValuePair<ushort, byte>> pODoors)
        {
            UWLevel lOLevel = pOLoader.CurrentLevel;

            if (lOLevel == null || lOLevel.Masterlist == null)
                return 0;

            Dictionary<int, UWDoor> lODoors = fDoors(pOLoader);
            int liMoved = 0;

            foreach (KeyValuePair<ushort, byte> lOState in pODoors)
            {
                if (!lODoors.TryGetValue(lOState.Key, out UWDoor lODoor))
                    continue;

                bool lbClosed = lOState.Value != 0;

                if (mOHeld.TryGetValue(lOState.Key, out float lfUntil))
                {
                    // The host agrees now, or has had its time.
                    if (lODoor.IsHeadingClosed != lbClosed && Time.unscaledTime < lfUntil)
                        continue;

                    mOHeld.Remove(lOState.Key);
                }

                if (lODoor.IsHeadingClosed == lbClosed)
                    continue;

                lODoor.CoopFollow(lbClosed);
                mOSeen[lOState.Key] = (byte)(lODoor.IsHeadingClosed ? 1 : 0);
                liMoved++;
                Debug.Log("[Coop] door " + lOState.Key + " " + (lbClosed ? "shuts" : "opens") + " with the host");
            }

            AppliedTotal += liMoved;

            return liMoved;
        }

        private static Dictionary<int, UWDoor> fDoors(UWLevelLoader pOLoader)
        {
            Dictionary<UWObject, int> lOMaster = CoopWorld.fMasterIndex(pOLoader.CurrentLevel);
            Dictionary<int, UWDoor> lODoors = new Dictionary<int, UWDoor>();

            foreach (UWDoor lODoor in UWDoor.All)
            {
                if (lODoor != null && lODoor.Data != null && lOMaster.TryGetValue(lODoor.Data, out int liIndex))
                    lODoors[liIndex] = lODoor;
            }

            return lODoors;
        }
    }
}
