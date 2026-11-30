using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UWDataImport.UWData;

namespace UWCoop
{
    // One set of map notes for both players. The notes belong to the world (they are saved with the levels, not with the
    // map object), so each machine sends what it wrote or erased and the other does the same.
    //
    // A note is told apart by its place and text; a note being typed travels as it grows. Notes without text (the one
    // just begun) are not sent. Which tiles a player has explored is not shared: seeing a tile first gives that player
    // exploration experience. (A joining player starts with the host's map as it was.)
    public sealed class CoopNotes
    {
        private const float Seconds = 0.3f;

        private readonly List<CoopProtocol.Note>[] mOKnown = new List<CoopProtocol.Note>[UWSessionWorld.MapNoteLevelCount];
        private readonly List<CoopProtocol.Note> mOChanges = new List<CoopProtocol.Note>();
        private bool mbBaseline;
        private float mfNext;
        private bool mbBlanked;

        public int Sent { get; private set; }

        public int Applied { get; private set; }

        public void Forget()
        {
            mbBaseline = false;
        }

        // What both have now: later differences are news.
        public void Baseline(UWLevelLoader pOLoader)
        {
            if (pOLoader == null || pOLoader.UWDataImporter == null)
                return;

            for (int liPage = 0; liPage < mOKnown.Length; liPage++)
            {
                if (mOKnown[liPage] == null)
                    mOKnown[liPage] = new List<CoopProtocol.Note>();

                fRead(pOLoader, liPage, mOKnown[liPage]);
            }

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

            if (Time.unscaledTime < mfNext)
                return;

            mfNext = Time.unscaledTime + Seconds;

            if (mbBlanked && !fMapOpen())
                fSweep(pOLoader);

            if (!pOSession.HelloOk || !pOSession.PartnerInWorld)
                return;

            List<CoopProtocol.Note> lONow = new List<CoopProtocol.Note>();

            for (int liPage = 0; liPage < mOKnown.Length; liPage++)
            {
                fRead(pOLoader, liPage, lONow);

                List<CoopProtocol.Note> lOKnown = mOKnown[liPage];

                mOChanges.Clear();

                // Gone since last time, then new since last time.
                List<CoopProtocol.Note> lOLeft = new List<CoopProtocol.Note>(lONow);

                foreach (CoopProtocol.Note lOOld in lOKnown)
                {
                    int liAt = fFind(lOLeft, lOOld);

                    if (liAt >= 0)
                        lOLeft.RemoveAt(liAt);
                    else
                        mOChanges.Add(new CoopProtocol.Note { Gone = true, X = lOOld.X, Y = lOOld.Y, Text = lOOld.Text });
                }

                mOChanges.AddRange(lOLeft);

                if (mOChanges.Count == 0)
                    continue;

                foreach (byte[] lyFrame in CoopProtocol.EncodeNotes((byte)liPage, mOChanges))
                    pOSession.Net.Send(lyFrame);

                Sent += mOChanges.Count;
                Debug.Log("[Coop] map notes of page " + (liPage + 1) + ": " + mOChanges.Count + " changes sent");
                lOKnown.Clear();
                lOKnown.AddRange(lONow);
            }
        }

        // The other player's changes to one page.
        public void Apply(CoopSession pOSession, UWLevelLoader pOLoader, int piPage, List<CoopProtocol.Note> pOChanges)
        {
            if (!mbBaseline || piPage < 0 || piPage >= mOKnown.Length || (!pOSession.IsHost && !pOSession.Join.InWorld))
                return;

            List<UWLevel.MapNote> lONotes = pOLoader.UWDataImporter.GetMapNotes(piPage);

            if (lONotes == null)
                return;

            // While the map is open a note may be being written, found by its place in the list: nothing moves then.
            bool lbOpen = fMapOpen();
            bool[] lbUsed = new bool[pOChanges.Count];

            for (int liChange = 0; liChange < pOChanges.Count; liChange++)
            {
                CoopProtocol.Note lOChange = pOChanges[liChange];

                if (!lOChange.Gone)
                    continue;

                int liAt = fFindIn(lONotes, lOChange);
                int liKnown = fFind(mOKnown[piPage], lOChange);

                if (liKnown >= 0)
                    mOKnown[piPage].RemoveAt(liKnown);

                if (liAt < 0)
                    continue;

                // A note that changed its text at the same place takes the new text where it stands.
                int liNew = -1;

                for (int liOther = 0; liOther < pOChanges.Count && liNew < 0; liOther++)
                {
                    if (!lbUsed[liOther] && !pOChanges[liOther].Gone && pOChanges[liOther].X == lOChange.X && pOChanges[liOther].Y == lOChange.Y)
                        liNew = liOther;
                }

                if (liNew >= 0)
                {
                    lbUsed[liNew] = true;
                    lONotes[liAt] = new UWLevel.MapNote { Text = pOChanges[liNew].Text, X = pOChanges[liNew].X, Y = pOChanges[liNew].Y };
                    mOKnown[piPage].Add(pOChanges[liNew]);
                }
                else if (lbOpen)
                {
                    lONotes[liAt] = new UWLevel.MapNote { Text = string.Empty, X = lOChange.X, Y = lOChange.Y };
                    mbBlanked = true;
                }
                else
                {
                    lONotes.RemoveAt(liAt);
                }

                Applied++;
            }

            for (int liChange = 0; liChange < pOChanges.Count; liChange++)
            {
                CoopProtocol.Note lOChange = pOChanges[liChange];

                if (lOChange.Gone || lbUsed[liChange] || string.IsNullOrEmpty(lOChange.Text))
                    continue;

                if (fFindIn(lONotes, lOChange) < 0 && UWMapNoteRules.CanAddNote(lONotes.Count))
                {
                    lONotes.Add(new UWLevel.MapNote { Text = lOChange.Text, X = lOChange.X, Y = lOChange.Y });
                    Applied++;
                }

                if (fFind(mOKnown[piPage], lOChange) < 0)
                    mOKnown[piPage].Add(lOChange);
            }

            Debug.Log("[Coop] map notes of page " + (piPage + 1) + ": " + pOChanges.Count + " changes from " + pOSession.PeerName + ", " + lONotes.Count + " notes there now");

            if (lbOpen)
                fRefreshMap();
        }

        private static void fRead(UWLevelLoader pOLoader, int piPage, List<CoopProtocol.Note> pOInto)
        {
            pOInto.Clear();

            List<UWLevel.MapNote> lONotes = pOLoader.UWDataImporter.GetMapNotes(piPage);

            if (lONotes == null)
                return;

            foreach (UWLevel.MapNote lONote in lONotes)
            {
                if (!string.IsNullOrEmpty(lONote.Text))
                    pOInto.Add(new CoopProtocol.Note { X = lONote.X, Y = lONote.Y, Text = lONote.Text });
            }
        }

        private static int fFind(List<CoopProtocol.Note> pOList, CoopProtocol.Note pONote)
        {
            for (int liAt = 0; liAt < pOList.Count; liAt++)
            {
                if (pOList[liAt].X == pONote.X && pOList[liAt].Y == pONote.Y && pOList[liAt].Text == pONote.Text)
                    return liAt;
            }

            return -1;
        }

        private static int fFindIn(List<UWLevel.MapNote> pOList, CoopProtocol.Note pONote)
        {
            for (int liAt = 0; liAt < pOList.Count; liAt++)
            {
                if (pOList[liAt].X == pONote.X && pOList[liAt].Y == pONote.Y && pOList[liAt].Text == pONote.Text)
                    return liAt;
            }

            return -1;
        }

        // Notes blanked while the map was open are taken out once it is shut.
        private void fSweep(UWLevelLoader pOLoader)
        {
            for (int liPage = 0; liPage < mOKnown.Length; liPage++)
            {
                List<UWLevel.MapNote> lONotes = pOLoader.UWDataImporter.GetMapNotes(liPage);

                if (lONotes != null)
                    lONotes.RemoveAll(pONote => string.IsNullOrEmpty(pONote.Text));
            }

            mbBlanked = false;
        }

        private static bool fMapOpen()
        {
            UWGameUI lOUi = UWScene.GameUi;

            return lOUi != null && lOUi.Map != null && lOUi.Map.IsMapVisible;
        }

        // The open map draws its notes again (a private step of the game's map screen).
        private static void fRefreshMap()
        {
            UWGameUI lOUi = UWScene.GameUi;

            if (lOUi == null || lOUi.Map == null)
                return;

            MethodInfo lORefresh = typeof(UWHudMap).GetMethod("fRefreshMapNotes", BindingFlags.Instance | BindingFlags.NonPublic);

            if (lORefresh != null)
                lORefresh.Invoke(lOUi.Map, null);
        }
    }
}
