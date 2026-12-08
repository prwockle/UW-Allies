using System.Collections.Generic;
using UnityEngine;
using UWDataImport.UWData;

namespace UWCoop
{
    // Solid players, as DFU Allies' "players are solid": the other player is a body in the game's own collision scans for
    // the steps of this machine's player and of the creatures this machine runs (UWCoopHooks.AddOtherPlayer, only on the
    // cores with a pass test - never the blows', the doors', the flights' or the fit tests'), with the adventurer's size
    // from the game's object table, so neither walks through them; the game's own sliding along a body does the rest.
    // Two who stand inside each other (a /goto, a teleport onto the same spot, the other's pose arriving late) pass until
    // they are apart, as the game's aid lets a creature pass that it let in once (UWCreaturePass). A player who is down
    // lies on the floor and is stepped over. -coop-nosolid: nobody is solid.
    public sealed class CoopSolid
    {
        private CoopSession mOSession;
        private int miFrame = -1;
        private bool mbSolid;
        private bool mbPassing;
        private int miTileX;
        private int miTileY;
        private UWMotionBody mOBody;

        // For the log and the tests: how often a scan met the other player, and the closest the players came (eighths).
        public int Met { get; private set; }

        public int Closest { get; private set; } = int.MaxValue;

        public bool Passing => mbPassing;

        public void Attach(CoopSession pOSession)
        {
            mOSession = pOSession;
            UWCoopHooks.AddOtherPlayer = fAdd;
        }

        public static void Detach()
        {
            UWCoopHooks.AddOtherPlayer = null;
        }

        public void Reset()
        {
            miFrame = -1;
            mbSolid = false;
            mbPassing = false;
        }

        private void fAdd(int piTileX, int piTileY, List<UWMotionBody> pOInto)
        {
            if (Time.frameCount != miFrame)
            {
                miFrame = Time.frameCount;
                fUpdate();
            }

            if (!mbSolid || mbPassing || piTileX != miTileX || piTileY != miTileY)
                return;

            Met++;
            pOInto.Add(mOBody);
        }

        // Once a frame: where the other player stands, whether they are solid now, and whether the two stand inside each
        // other (then they pass until they are apart).
        private void fUpdate()
        {
            CoopSession lOSession = mOSession;

            mbSolid = false;

            if (lOSession == null || lOSession.Options.NoSolid || !lOSession.HelloOk || !lOSession.PartnerInWorld || !lOSession.InGame
                || lOSession.Loader == null || lOSession.Loader.UWDataImporter == null)
                return;

            CoopProtocol.Pose lORemote = lOSession.Remote;

            if (lORemote.Level != lOSession.Loader.CurrentLevelIndex || lORemote.Downed)
            {
                mbPassing = false;

                return;
            }

            int liX8 = UWViewpoint.WorldToOriginalX(lORemote.X) >> 5;
            int liY8 = UWViewpoint.WorldToOriginalY(lORemote.Z) >> 5;

            miTileX = liX8 >> 3;
            miTileY = liY8 >> 3;
            mOBody = new UWMotionBody
            {
                Index = UWMobileWorld.OtherPlayerIndex,
                ItemId = UWObjectMechanics.AdventurerObjectId,
                XPos = liX8 & 7,
                YPos = liY8 & 7,
                ZPos = lORemote.FeetZ & 0x7F,
                IsMobile = true,
                IsCreature = true,
                Direction = lORemote.FacingEighth & 7
            };
            mbSolid = true;

            UWMotionHost lOHost = UWMotionHost.Ensure(lOSession.Loader);

            if (lOHost == null || !lOHost.TryGetPlayerEighths(out int liMeX8, out int liMeY8, out int _))
                return;

            // Inside each other: where the core's scan meets the body at once - the player's box and a creature's (as the other
            // player is to it) both one eighth smaller than the radius (ScanForCollisions, fCreateRecord). Walking stops one
            // eighth before, so only a teleport or the other's late pose gets there.
            int liRadius = lOHost.Entry(UWObjectMechanics.AdventurerObjectId).Radius & 7;
            int liApart = Mathf.Max(Mathf.Abs(liMeX8 - liX8), Mathf.Abs(liMeY8 - liY8));

            Closest = Mathf.Min(Closest, liApart);

            bool lbInside = liApart <= 2 * Mathf.Max(liRadius - 1, 0);

            if (lbInside && !mbPassing)
                Debug.Log("[Coop] solid: the players stand inside each other (" + liApart + " eighths apart): they pass until they are apart");
            else if (!lbInside && mbPassing)
                Debug.Log("[Coop] solid: the players are apart again (" + liApart + " eighths)");

            mbPassing = lbInside;
        }
    }
}
