using System.Collections.Generic;
using UnityEngine;
using UWDataImport.UWData;

// TRUE DARK'S TORCHES ON THE WALLS where people live (per user 2026-12-10: "The whole starting city in UW2 is UNLIT with
// torches ... add wall sconces to the walls of human inhabited areas by code"). Neither game has any. The picture is the
// game's own lit torch; it is only seen - nothing to take or look at, nothing in the saved world. Every player's game
// hangs them from the level itself, on the same walls for both.
//
// WHERE: people count as living where a person has their home square or where there is furniture. From those squares the
// open squares up to Reach steps away are "inhabited"; their straight walls take torches, at least Spacing squares apart,
// none by a door, switch, writing, picture, fireplace or another light.
public class UWWallTorches : MonoBehaviour
{
    public struct Torch
    {
        /// <summary>Where its light is: at the flame, a little out from the wall.</summary>
        public Vector3 Light;

        public Renderer[] Renderers;
    }

    // CHANDELIERS (per user 2026-12-10: the great hall "is super dark when it should be the best-lit room. Maybe put a
    // larger floating warm light in the upper center like there's a chandelier"). Neither game has a picture of one: only
    // the light hangs there. Game, level (0 = the first), square.
    private static readonly (bool Uw2, int Level, int X, int Y)[] msChandeliers =
    {
        (true, 0, 31, 49), // Lord British's great hall, between the pillars
    };

    private const float ChandelierHeight = 112f; // over the floor

    private const int LitTorchPicture = 149; // OBJECTS.GR, the same in both games
    private const int Reach = 5;
    private const float Spacing = 4f;
    private const float LightSpacing = 2.5f;
    private const int Most = 96;
    private const float Height = 34f;      // the picture's foot over the floor
    private const float PictureOut = 9f;   // the picture from the wall
    private const float LightOut = 14f;
    private const float FlameUp = 16f;
    private const int RoomNeeded = 56;

    // Who counts as people, by creature number.
    private static readonly HashSet<int> msFirstPeople = new HashSet<int>
        { 70, 71, 76, 77, 78, 80, 84, 85, 86, 88, 89, 90, 93, 94, 95, 98, 103, 104, 106, 107, 108, 109, 115 };

    private static readonly HashSet<int> msSecondPeople = new HashSet<int>
        { 73, 74, 87, 91, 108, 110, 112, 113, 114, 115, 116, 117, 118, 119, 120, 121, 122, 123, 126 };

    // Bedroll, bench, shrine, table, chair, nightstand in both; the first game's cauldron; the second game's banner,
    // painting, bed and shelf.
    private static readonly HashSet<int> msFirstFurniture = new HashSet<int> { 289, 303, 336, 343, 344, 348, 350 };

    private static readonly HashSet<int> msSecondFurniture = new HashSet<int> { 289, 303, 336, 343, 344, 348, 350, 355, 359, 361 };

    // Things a torch does not share a square with: what hangs or stands against a wall (doors 320-335, the second game's
    // banner, levers, switches, pictures, writing, panels, beds, shelves).
    private static readonly HashSet<int> msFirstBusy = new HashSet<int> { 343, 346, 353, 354, 358, 365, 366, 367 };

    private static readonly HashSet<int> msSecondBusy = new HashSet<int> { 303, 343, 346, 353, 354, 355, 358, 359, 361, 365, 366, 367 };

    private static readonly int[] msSteps = { 1, 0, -1, 0, 0, 1, 0, -1 };

    private static readonly List<Torch> msTorches = new List<Torch>();
    private static GameObject msGroup;
    private static GameObject msThings; // the level's things the group hangs among
    private static UWLevel msLevel;

    private float mfNext;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void fBoot()
    {
        GameObject lOHost = new GameObject("WallTorches");

        DontDestroyOnLoad(lOHost);
        lOHost.AddComponent<UWWallTorches>();
    }

    // The looks ask for the torches when they build their lights; this hangs them where no look has asked (the original
    // look without light sources) and takes them down when the switch goes off.
    private void Update()
    {
        if (Time.unscaledTime < mfNext)
            return;

        mfNext = Time.unscaledTime + 0.5f;
        For(UWScene.LevelLoader);
    }

    /// <summary>Where this level's chandeliers give their light; none while True Dark is off.</summary>
    public static List<Vector3> Chandeliers(UWLevelLoader pOLoader)
    {
        List<Vector3> lOResult = new List<Vector3>();

        if (!UWTrueDark.On || pOLoader == null || pOLoader.CurrentLevel == null || UWGameSession.Current == null)
            return lOResult;

        bool lbUw2 = UWGameSession.Current.Game.Game == UWGame.Uw2;

        foreach (var lOHanging in msChandeliers)
        {
            if (lOHanging.Uw2 != lbUw2 || lOHanging.Level != pOLoader.CurrentLevelIndex)
                continue;

            UWTile lOTile = pOLoader.CurrentLevel.GetTile(lOHanging.X, lOHanging.Y);

            if (lOTile != null)
                lOResult.Add(new Vector3(UWUnits.TileCentreToWorldAxis(lOHanging.X), lOTile.FloorHeight + ChandelierHeight,
                    UWUnits.TileCentreToWorldAxis(lOHanging.Y)));
        }

        return lOResult;
    }

    /// <summary>The torches of the level as it stands, hung if they are not yet; none while True Dark is off.</summary>
    public static IReadOnlyList<Torch> For(UWLevelLoader pOLoader)
    {
        if (!UWTrueDark.On || pOLoader == null || pOLoader.CurrentLevel == null || pOLoader.UWDataImporter == null
            || UWGameSession.Current == null)
        {
            fTakeDown();

            return msTorches;
        }

        // (The group goes with the level's things when the level is built anew - at the end of that frame, so ask both.)
        if (msGroup != null && ReferenceEquals(msLevel, pOLoader.CurrentLevel) && ReferenceEquals(msThings, pOLoader.ObjectRoot))
            return msTorches;

        fTakeDown();
        fHang(pOLoader);

        return msTorches;
    }

    private static void fTakeDown()
    {
        if (msGroup != null)
        {
            msGroup.SetActive(false);
            Destroy(msGroup);
        }

        msGroup = null;
        msLevel = null;
        msTorches.Clear();
    }

    private static void fHang(UWLevelLoader pOLoader)
    {
        UWEntityInfo[] lOEntities = pOLoader.GetWorldEntities();
        UWTexture lOPicture = pOLoader.UWDataImporter.Textures.GetTextureByType(UWTexture.TextureTypes.OBJECTS, LitTorchPicture);

        // The level's things come a moment after the level: asked again then.
        if (lOEntities == null || lOEntities.Length == 0 || lOPicture == null)
            return;

        UWLevel lOLevel = pOLoader.CurrentLevel;
        bool lbUw2 = UWGameSession.Current.Game.Game == UWGame.Uw2;
        HashSet<int> lOPeople = lbUw2 ? msSecondPeople : msFirstPeople;
        HashSet<int> lOFurniture = lbUw2 ? msSecondFurniture : msFirstFurniture;
        HashSet<int> lOBusyThings = lbUw2 ? msSecondBusy : msFirstBusy;
        int liSize = UWWorldScale.TilesPerAxis;

        int[] liAway = new int[liSize * liSize];
        bool[] lbBusy = new bool[liSize * liSize];
        Queue<int> lOOpen = new Queue<int>();
        List<Vector2> lOLights = new List<Vector2>();

        for (int liAt = 0; liAt < liAway.Length; liAt++)
            liAway[liAt] = int.MaxValue;

        foreach (UWEntityInfo lOEntity in lOEntities)
        {
            if (lOEntity == null || lOEntity.ObjectData == null)
                continue;

            int liId = lOEntity.ObjectData.ID;
            Vector3 lOAt = lOEntity.transform.position;
            int liX = UWUnits.WorldAxisToTile(lOAt.x);
            int liY = UWUnits.WorldAxisToTile(lOAt.z);

            if (liX < 0 || liY < 0 || liX >= liSize || liY >= liSize)
                continue;

            if (lOBusyThings.Contains(liId) || (liId >= 320 && liId <= 335) || (liId >= 368 && liId <= 383))
                lbBusy[(liY * liSize) + liX] = true;

            if (UWLightSourceTable.TryGet(liId, out _))
                lOLights.Add(new Vector2(liX + 0.5f, liY + 0.5f));

            if (lOPeople.Contains(liId))
            {
                // Their home square, where they have one that is a square.
                int liHomeX = lOEntity.ObjectData.Quality & 0x3F;
                int liHomeY = lOEntity.ObjectData.Owner & 0x3F;

                if (fIsOpen(lOLevel.GetTile(liHomeX, liHomeY)))
                {
                    liX = liHomeX;
                    liY = liHomeY;
                }
            }
            else if (!lOFurniture.Contains(liId))
                continue;

            int liSeed = (liY * liSize) + liX;

            if (liAway[liSeed] != 0 && fIsOpen(lOLevel.GetTile(liX, liY)))
            {
                liAway[liSeed] = 0;
                lOOpen.Enqueue(liSeed);
            }
        }

        // The squares up to Reach steps from there.
        while (lOOpen.Count > 0)
        {
            int liFrom = lOOpen.Dequeue();

            if (liAway[liFrom] >= Reach)
                continue;

            for (int liStep = 0; liStep < msSteps.Length; liStep += 2)
            {
                int liX = (liFrom % liSize) + msSteps[liStep];
                int liY = (liFrom / liSize) + msSteps[liStep + 1];

                if (!fIsOpen(lOLevel.GetTile(liX, liY)) || liAway[(liY * liSize) + liX] <= liAway[liFrom] + 1)
                    continue;

                liAway[(liY * liSize) + liX] = liAway[liFrom] + 1;
                lOOpen.Enqueue((liY * liSize) + liX);
            }
        }

        List<Vector3> lOFires = UWCoop.CoopFireplaces.Find(pOLoader);

        foreach (Vector3 lOFire in lOFires)
            lOLights.Add(new Vector2(lOFire.x, lOFire.z) / UWWorldScale.TileSize);

        // The walls that could take one: straight walls first, in an order that looks irregular and is always the same.
        List<(long Order, int X, int Y, int Step)> lOWalls = new List<(long, int, int, int)>();

        for (int liY = 0; liY < liSize; liY++)
        {
            for (int liX = 0; liX < liSize; liX++)
            {
                UWTile lOTile = lOLevel.GetTile(liX, liY);

                if (liAway[(liY * liSize) + liX] > Reach || lbBusy[(liY * liSize) + liX] || lOTile.TileType != UWTile.TileTypeEnum.open
                    || 256 - lOTile.FloorHeight < RoomNeeded || (pOLoader.TileQueries != null && pOLoader.TileQueries.IsLavaTile(lOTile)))
                    continue;

                for (int liStep = 0; liStep < msSteps.Length; liStep += 2)
                {
                    int liDx = msSteps[liStep], liDy = msSteps[liStep + 1];

                    if (!fIsSolid(lOLevel.GetTile(liX + liDx, liY + liDy)))
                        continue;

                    bool lbStraight = fIsSolid(lOLevel.GetTile(liX + liDx + liDy, liY + liDy + liDx))
                        && fIsSolid(lOLevel.GetTile(liX + liDx - liDy, liY + liDy - liDx));
                    uint luHash = unchecked(((uint)liX * 73856093u) ^ ((uint)liY * 19349663u) ^ ((uint)liStep * 83492791u)
                        ^ ((uint)pOLoader.CurrentLevelIndex * 2654435761u));

                    lOWalls.Add(((lbStraight ? 0L : 1L << 40) + luHash, liX, liY, liStep));
                }
            }
        }

        lOWalls.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : (a.Y * 256 + a.X).CompareTo(b.Y * 256 + b.X));

        List<Vector2> lOHung = new List<Vector2>();
        List<string> lOSquares = new List<string>(); // for the log: square and wall

        foreach ((long _, int liX, int liY, int liStep) in lOWalls)
        {
            if (lOHung.Count >= Most)
                break;

            Vector2 lOWall = new Vector2(liX + 0.5f + (msSteps[liStep] * 0.5f), liY + 0.5f + (msSteps[liStep + 1] * 0.5f));

            if (lOHung.Exists(o => (o - lOWall).sqrMagnitude < Spacing * Spacing)
                || lOLights.Exists(o => (o - lOWall).sqrMagnitude < LightSpacing * LightSpacing))
                continue;

            float lfFloor = lOLevel.GetTile(liX, liY).FloorHeight;
            Vector3 lOCentre = new Vector3(UWUnits.TileCentreToWorldAxis(liX), lfFloor + Height, UWUnits.TileCentreToWorldAxis(liY));
            Vector3 lOToWall = new Vector3(msSteps[liStep], 0f, msSteps[liStep + 1]);
            float lfHalf = UWWorldScale.TileSize * 0.5f;

            if (msGroup == null)
            {
                msGroup = pOLoader.CreatePictureGroup("Wall torches");

                if (msGroup == null)
                    return;
            }

            GameObject lOTorch = pOLoader.SpawnPicture(lOPicture, lOCentre + (lOToWall * (lfHalf - PictureOut)), msGroup.transform);

            if (lOTorch == null)
                continue;

            msTorches.Add(new Torch
            {
                Light = lOCentre + (lOToWall * (lfHalf - LightOut)) + (Vector3.up * FlameUp),
                Renderers = lOTorch.GetComponentsInChildren<Renderer>(true),
            });
            lOHung.Add(lOWall);
            lOSquares.Add(liX + "," + liY + "," + (msSteps[liStep] == 1 ? "E" : msSteps[liStep] == -1 ? "W" : msSteps[liStep + 1] == 1 ? "N" : "S"));
        }

        // (A level without any still counts as done.)
        if (msGroup == null)
            msGroup = pOLoader.CreatePictureGroup("Wall torches");

        msLevel = pOLoader.CurrentLevel;
        msThings = pOLoader.ObjectRoot;
        Debug.Log("[TrueDark] " + msTorches.Count + " wall torches on level " + (pOLoader.CurrentLevelIndex + 1) + ": "
            + string.Join(" ", lOSquares));
    }

    private static bool fIsOpen(UWTile pOTile)
    {
        return pOTile != null && pOTile.TileType != UWTile.TileTypeEnum.solid;
    }

    private static bool fIsSolid(UWTile pOTile)
    {
        return pOTile == null || pOTile.TileType == UWTile.TileTypeEnum.solid;
    }
}
