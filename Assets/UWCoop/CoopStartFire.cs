using System;
using UnityEngine;
using UWDataImport.UWData;

namespace UWCoop
{
    // A CAMPFIRE AT THE START of the first game (-start-fire; the launcher's "Campfire at the start"; per user 2026-12-10:
    // a new character stands in almost pitch darkness). The game's own campfire (object 298, a light source in the
    // Remastered and Palette colours looks) goes on an open square a few steps from where a new character appears, in
    // view: the way ahead falls to flat floor three squares on. It is part of the level from then on and is saved with it. Single player and the co-op host; the client has the
    // host's world.
    public class CoopStartFire : MonoBehaviour
    {
        private const int CampfireId = 298;

        // A campfire this near the start square counts: none is added.
        private const int NearTiles = 5;

        // The squares tried, from the start square: ahead of the new character first (it looks north; the left half of the
        // passage, so the right half stays free), else beside it.
        private static readonly Vector2Int[] Places =
        {
            new Vector2Int(-1, 3), new Vector2Int(0, 3), new Vector2Int(-1, 2), new Vector2Int(0, 2), new Vector2Int(-1, 0),
            new Vector2Int(1, 0), new Vector2Int(0, -1),
        };

        private object mOLevelSeen;
        private float mfSeenAt;
        private bool mbDone;
        private int miTries;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            string[] lsArguments = Environment.GetCommandLineArgs();

            if (Array.IndexOf(lsArguments, "-start-fire") < 0 || Array.IndexOf(lsArguments, "-coop-join") >= 0)
                return;

            GameObject lOHost = new GameObject("CoopStartFire");

            DontDestroyOnLoad(lOHost);
            lOHost.AddComponent<CoopStartFire>();
        }

        private void Update()
        {
            if (!CoopGame.IsPlaying(out UWLevelLoader lOLoader) || CoopGame.IsUw2 || lOLoader.CurrentLevelIndex != 0)
                return;

            // Once for each time the first level is built (a new game, a loaded one, a return from below).
            if (!ReferenceEquals(mOLevelSeen, lOLoader.CurrentLevel))
            {
                mOLevelSeen = lOLoader.CurrentLevel;
                mfSeenAt = Time.unscaledTime;
                mbDone = false;
                miTries = 0;
            }

            // Its things stand a moment after it does.
            if (mbDone || Time.unscaledTime - mfSeenAt < 1f)
                return;

            // (A level still being put together refuses the thing: again a second later, a few times.)
            mbDone = fLight(lOLoader) || ++miTries >= 5;
            mfSeenAt = Time.unscaledTime;
        }

        // False where the level would not take the campfire.
        private bool fLight(UWLevelLoader pOLoader)
        {
            Vector2Int lOStart = new Vector2Int(CoopGame.StartTileX, CoopGame.StartTileY);

            foreach (UWEntityInfo lOEntity in pOLoader.GetWorldEntities())
            {
                if (lOEntity == null || lOEntity.ObjectData == null || lOEntity.ObjectData.ID != CampfireId)
                    continue;

                Vector2Int lOAt = UWOwnTile.TileOf(lOEntity.transform.position);

                if (Mathf.Abs(lOAt.x - lOStart.x) <= NearTiles && Mathf.Abs(lOAt.y - lOStart.y) <= NearTiles)
                {
                    Debug.Log("[StartFire] a campfire burns near the start already, on square (" + lOAt.x + "," + lOAt.y + ")");

                    return true;
                }
            }

            var lOStartTile = pOLoader.CurrentLevel.GetTile(lOStart.x, lOStart.y);

            foreach (Vector2Int lOStep in Places)
            {
                Vector2Int lOPlace = lOStart + lOStep;
                var lOTile = pOLoader.CurrentLevel.GetTile(lOPlace.x, lOPlace.y);

                // Open floor, not above the start square's (a ledge would hide the fire).
                if (lOTile == null || lOStartTile == null || lOTile.TileType.ToString() != "open" || lOTile.FloorHeight > lOStartTile.FloorHeight)
                    continue;

                bool lbPut = pOLoader.SpawnObjectById(CampfireId, lOPlace.x, lOPlace.y, UWWorldEdit.Arrival.PutDown);

                if (lbPut)
                    UWRemasterLights.ObjectsAdded++;

                Debug.Log("[StartFire] a campfire on square (" + lOPlace.x + "," + lOPlace.y + "): " + lbPut);

                return lbPut;
            }

            Debug.LogWarning("[StartFire] no open square near the start - no campfire");

            return true;
        }
    }
}
