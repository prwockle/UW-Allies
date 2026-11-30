using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UWDataImport.UWData;

namespace UWCoop
{
    // Things in flight (thrown objects, arrows, spell bolts, creature missiles), seen by the other player.
    //
    // Each machine flies its own: it sends where everything in the air is, 20 times a second, and the other draws a
    // picture there with the game's own projectile pictures. The picture flies only: it hits nothing and lies nowhere.
    // Where a thing comes to rest is the world sync's business, which brings the real object.
    public sealed class CoopFlights
    {
        private const float SendSeconds = 0.05f;
        private const float QuietSeconds = 0.5f;

        private sealed class Picture
        {
            public GameObject Body;
            public Vector3 Target;
            public int ObjectId;
            public bool Seen;
        }

        private readonly Dictionary<ushort, Picture> mOPictures = new Dictionary<ushort, Picture>();
        private readonly List<CoopProtocol.Flight> mOOwn = new List<CoopProtocol.Flight>();
        private readonly List<ushort> mOGone = new List<ushort>();
        private readonly Dictionary<UWProjectileFlight, ushort> mOIds = new Dictionary<UWProjectileFlight, ushort>();
        private ushort miLastId;
        private FieldInfo mOFlightList;
        private float mfNextSend;
        private float mfLastHeard;
        private bool mbSentAny;

        public int Sent { get; private set; }

        // Pictures begun for the other player's flights.
        public int Shown { get; private set; }

        // Pictures in the air now.
        public int InTheAir => mOPictures.Count;

        // Sends what flies on this machine.
        public void Send(CoopSession pOSession, UWLevelLoader pOLoader)
        {
            if (Time.unscaledTime < mfNextSend)
                return;

            mfNextSend = Time.unscaledTime + SendSeconds;
            mOOwn.Clear();

            UWMotionHost lOHost = UWMotionHost.Instance;

            if (lOHost != null)
            {
                if (mOFlightList == null)
                    mOFlightList = typeof(UWMotionHost).GetField("mOFlights", BindingFlags.Instance | BindingFlags.NonPublic);

                if (mOFlightList != null && mOFlightList.GetValue(lOHost) is IList lOFlights)
                {
                    foreach (object lOEntry in lOFlights)
                    {
                        UWProjectileFlight lOFlight = lOEntry as UWProjectileFlight;

                        if (lOFlight == null || lOFlight.Record == null)
                            continue;

                        Vector3 lOAt = lOFlight.transform.position;

                        mOOwn.Add(new CoopProtocol.Flight
                        {
                            Id = fId(lOFlight),
                            ObjectId = (ushort)lOFlight.Record.ItemId,
                            X = lOAt.x,
                            Y = lOAt.y,
                            Z = lOAt.z,
                            Heading = (byte)lOFlight.Record.HeadingByte
                        });
                    }
                }
            }

            if (mOOwn.Count == 0)
                mOIds.Clear();

            // One empty list after the last thing has stopped takes the other side's pictures away at once.
            if (mOOwn.Count == 0 && !mbSentAny)
                return;

            mbSentAny = mOOwn.Count > 0;
            Sent += mOOwn.Count;
            pOSession.Net.Send(CoopProtocol.EncodeFlights((byte)pOLoader.CurrentLevelIndex, mOOwn));
        }

        // This machine's number for a thing while anything is in the air.
        private ushort fId(UWProjectileFlight pOFlight)
        {
            if (!mOIds.TryGetValue(pOFlight, out ushort lyId))
            {
                lyId = ++miLastId;
                mOIds[pOFlight] = lyId;
            }

            return lyId;
        }

        // What flies on the other machine.
        public void OnMessage(UWLevelLoader pOLoader, List<CoopProtocol.Flight> pOFlights)
        {
            mfLastHeard = Time.unscaledTime;

            foreach (Picture lOPicture in mOPictures.Values)
                lOPicture.Seen = false;

            foreach (CoopProtocol.Flight lOFlight in pOFlights)
            {
                Vector3 lOAt = new Vector3(lOFlight.X, lOFlight.Y, lOFlight.Z);

                if (mOPictures.TryGetValue(lOFlight.Id, out Picture lOPicture) && (lOPicture.Body == null || lOPicture.ObjectId != lOFlight.ObjectId))
                {
                    fDrop(lOPicture);
                    mOPictures.Remove(lOFlight.Id);
                    lOPicture = null;
                }

                if (lOPicture == null)
                {
                    GameObject lOBody = pOLoader.SpawnProjectile(lOFlight.ObjectId, lOAt, UWViewpoint.HeadingByteToDirection(lOFlight.Heading));

                    if (lOBody == null)
                        continue;

                    lOBody.name = "CoopFlight " + lOBody.name;

                    foreach (Collider lOCollider in lOBody.GetComponentsInChildren<Collider>())
                        lOCollider.enabled = false;

                    lOPicture = new Picture { Body = lOBody, ObjectId = lOFlight.ObjectId };
                    mOPictures[lOFlight.Id] = lOPicture;
                    Shown++;
                    Debug.Log("[Coop] in the air from the other side: object 0x" + lOFlight.ObjectId.ToString("X2") + " at " + lOAt);
                }

                lOPicture.Target = lOAt;
                lOPicture.Seen = true;
            }

            mOGone.Clear();

            foreach (KeyValuePair<ushort, Picture> lOEntry in mOPictures)
            {
                if (!lOEntry.Value.Seen)
                    mOGone.Add(lOEntry.Key);
            }

            foreach (ushort lyId in mOGone)
            {
                Debug.Log("[Coop] stopped: object 0x" + mOPictures[lyId].ObjectId.ToString("X2") + " at " + mOPictures[lyId].Target);
                fDrop(mOPictures[lyId]);
                mOPictures.Remove(lyId);
            }
        }

        // Every frame: pictures move toward the last place heard of; with nothing heard they go.
        public void Tick()
        {
            if (mOPictures.Count == 0)
                return;

            if (Time.unscaledTime - mfLastHeard > QuietSeconds)
            {
                Clear();

                return;
            }

            float lfBlend = 1f - Mathf.Exp(-25f * Time.unscaledDeltaTime);

            foreach (Picture lOPicture in mOPictures.Values)
            {
                if (lOPicture.Body != null)
                    lOPicture.Body.transform.position = Vector3.Lerp(lOPicture.Body.transform.position, lOPicture.Target, lfBlend);
            }
        }

        public void Clear()
        {
            foreach (Picture lOPicture in mOPictures.Values)
                fDrop(lOPicture);

            mOPictures.Clear();
        }

        private static void fDrop(Picture pOPicture)
        {
            if (pOPicture.Body != null)
                Object.Destroy(pOPicture.Body);
        }
    }
}
