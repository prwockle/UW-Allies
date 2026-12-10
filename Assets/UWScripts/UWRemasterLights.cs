using System.Collections.Generic;
using UnityEngine;
using UWDataImport.UWData;
using UnderworldRevisited.Build;

/// <summary>
/// Real light sources for the "Remastered" render mode: torches, candles, campfires,
/// glowing mushrooms, orbs and the lava itself light up their surroundings here.
///
/// WHY THIS IS A DEVIATION, and a deliberate one: in the nine levels of uw1 there is
/// NOT A SINGLE light source that lights anything up - all light comes from the player's
/// torch, and that sits at his eye (see UWObjectSpawner.fAddLightIfSource, which
/// does the same for dropped burning items, and the note in the palette path:
/// "no effect at all of wall torches on the walls"). But that is exactly where any
/// modern lighting fails: without light from the side no relief casts a shadow, and a
/// specular highlight is physically almost invisible with a lamp right at the eye (per user,
/// 2026-09-12: "now you can hardly see a difference"). That is why ONLY this mode gets
/// additional lights; with the effects off or in the palette path nothing changes.
///
/// WHICH OBJECTS is not stated in the object data - their brightness field is zero for all
/// placed objects. The list, with each object's range, brightness, flicker, shadows, glow and
/// fire, is UWLightSourceTable's since cleanup step 6.4 (2026-10-24), shared with the palette
/// light sources.
///
/// THE LIGHT COLOUR IS NOT GUESSED but taken from the object's own image:
/// the mean of its brightest pixels. A campfire thus glows orange, a
/// glowing mushroom greenish, an orb bluish - without a colour table anywhere.
///
/// A child of the Remastered path since cleanup step 6.5 (IUWRemasterFeature, 2026-10-24): ticked
/// while it is in force, cleared when it goes; until then a component of its own that asked the
/// render mode every frame.
/// </summary>
public sealed class UWRemasterLights : IUWRemasterFeature
{
    /// <summary>Renderers whose sprite is currently glowing - reset to zero on cleanup.
    /// </summary>
    private readonly List<Renderer> mOGlowingRenderers = new List<Renderer>();

    private MaterialPropertyBlock mOBlock;

    /// <summary>Lava lights its surroundings. One light per this many tiles - one per
    /// lava tile would be hundreds on a lava level. Its reach, brightness, flicker and colour are
    /// UWLightSourceTable.Lava*.</summary>
    private const int LavaLightSpacing = 3;

    private const int MaxLavaLights = 48;

    /// <summary>From this share of lava colours on, a floor texture counts as lava.</summary>
    private const float LavaFloorShare = 0.5f;

    private readonly UWRenderPathHost mOHost;

    private UWLevelLoader mOLevelLoader;

    private readonly List<GameObject> mOLights = new List<GameObject>();

    /// <summary>Lights that are allowed to cast shadows - which ones currently do is decided by
    /// fUpdateShadowLights based on distance.</summary>
    private readonly List<Light> mOShadowLights = new List<Light>();

    /// <summary>How often the shadow casters are redistributed, in seconds.</summary>
    private const float ShadowLightInterval = 0.25f;

    private float mfNextShadowUpdate;

    private int miBuiltLevel = -1;

    /// <summary>State of the particle settings at build time - if they change, it is
    /// rebuilt.</summary>
    private int miBuiltParticleState;

    /// <summary>The light colour preset the lights were built with (UWLightColour.Toned).</summary>
    private int miBuiltTone;

    /// <summary>Warm light mod: the warmth the lights were built with (UWWarmLight.Version).</summary>
    private int miBuiltWarmth;

    // Co-op: a light source put into the level after its lights were built (the start campfire) counts this up, and the
    // lights are built anew.
    public static int ObjectsAdded;
    private int miBuiltObjectsAdded;
    private int miBuiltTrueDark; // Co-op: UWTrueDark.Version

    // Co-op: the things whose lights were built. A level built anew under the same number (the host's when the other
    // player joins) lost the lights on its things: candles, torches, campfires stood dark.
    private GameObject mOBuiltThings;

    // Co-op: the walls and closed doors that stop the lights (UWLightWalls), looked at again this often.
    private const float WallInterval = 0.25f;
    private float mfNextWalls;

    private bool mbBuilt;

    public UWRemasterLights(UWRenderPathHost pOHost)
    {
        mOHost = pOHost;
    }

    public void Tick(UnderworldRevisited.UWSettings pOSettings)
    {
        mOLevelLoader = mOHost.LevelLoader;

        UnderworldRevisited.UWSettings lOSettings = pOSettings;

        if (mOLevelLoader == null || lOSettings == null)
            return;

        bool lbWanted = lOSettings.RemasterTorchLights;

        if (!lbWanted)
        {
            if (mbBuilt)
                fClear();

            return;
        }

        if (!mbBuilt || miBuiltLevel != mOLevelLoader.CurrentLevelIndex
            || miBuiltParticleState != fGetParticleState(lOSettings) || miBuiltTone != UWUserSettings.LightTone
            || miBuiltWarmth != UWWarmLight.Version
            || miBuiltObjectsAdded != ObjectsAdded // Co-op:
            || miBuiltTrueDark != UWTrueDark.Version // Co-op: the switch
            || !ReferenceEquals(mOBuiltThings, mOLevelLoader.ObjectRoot)) // Co-op:
        {
            fClear();
            fBuild(lOSettings);
            mfNextShadowUpdate = 0f;
        }

        fUpdateShadowLights(lOSettings);

        // Co-op: no light through walls.
        if (Time.unscaledTime >= mfNextWalls)
        {
            mfNextWalls = Time.unscaledTime + WallInterval;
            UWLightWalls.Refresh(mOLevelLoader);
        }
    }

    /// <summary>
    /// Only the nearest shadow casters cast shadows (RemasterMaxShadowLights, per user
    /// 2026-09-13). Before, every torch with recipe shadows cast soft point light shadows -
    /// six shadow maps per light; the log reported 60 times that URP had to lower the
    /// resolution, and Remastered ran increasingly choppy. A light whose reach ends further than
    /// ShadowViewTiles from the eye does not count: nothing it lights can be seen. Until 2026-10-30 this
    /// asked whether the EYE stood in the light's reach, and a campfire's shadows went out as soon as
    /// the viewer stepped out of it, with the lit wall in full view (per user, with screenshots).
    /// </summary>
    private const float ShadowViewTiles = 8f;

    private void fUpdateShadowLights(UnderworldRevisited.UWSettings pOSettings)
    {
        if (mOShadowLights.Count == 0 || Time.unscaledTime < mfNextShadowUpdate)
            return;

        mfNextShadowUpdate = Time.unscaledTime + ShadowLightInterval;

        Camera lOCamera = Camera.main;
        int liMax = pOSettings.RemasterTorchShadows ? Mathf.Max(0, pOSettings.RemasterMaxShadowLights) : 0;

        mOShadowLights.RemoveAll(lOLight => lOLight == null);

        if (lOCamera == null || liMax == 0)
        {
            foreach (Light lOLight in mOShadowLights)
                lOLight.shadows = LightShadows.None;

            return;
        }

        Vector3 lOEye = lOCamera.transform.position;

        mOShadowLights.Sort((a, b) => // Co-op: the chandelier first
            (a == mOChandelier ? -1f : (a.transform.position - lOEye).sqrMagnitude).CompareTo(
                b == mOChandelier ? -1f : (b.transform.position - lOEye).sqrMagnitude));

        int liGiven = 0;

        foreach (Light lOLight in mOShadowLights)
        {
            float lfReach = lOLight.range + (ShadowViewTiles * UWWorldScale.TileSize);
            bool lbInRange = lOLight.isActiveAndEnabled
                && (lOLight.transform.position - lOEye).sqrMagnitude <= lfReach * lfReach;

            bool lbShadow = lbInRange && liGiven < liMax;

            if (lbShadow)
                liGiven++;

            LightShadows leWanted = lbShadow ? LightShadows.Soft : LightShadows.None;

            if (lOLight.shadows != leWanted)
                lOLight.shadows = leWanted;
        }
    }

    private void fBuild(UnderworldRevisited.UWSettings pOSettings)
    {
        if (mOLevelLoader.CurrentLevel == null || mOLevelLoader.UWDataImporter == null)
            return;

        int liObjects = fAddObjectLights(pOSettings);
        int liLava = pOSettings.RemasterLavaLights ? fAddLavaLights(pOSettings) : 0;
        int liFireplaces = UWTrueDark.On ? fAddFireplaceLights(pOSettings) : 0; // Co-op: True Dark
        fAddWallTorchLights(pOSettings); // Co-op: True Dark
        fAddChandelierLights(pOSettings); // Co-op: True Dark

        // Dust in front of the player's eye, visible only in the light.
        Camera lOCamera = Camera.main;

        if (lOCamera != null)
        {
            GameObject lODust = UWRemasterParticles.AddDust(lOCamera.transform, pOSettings.RemasterDust);

            if (lODust != null)
                mOLights.Add(lODust);
        }

        miBuiltLevel = mOLevelLoader.CurrentLevelIndex;
        miBuiltParticleState = fGetParticleState(pOSettings);
        miBuiltTone = UWUserSettings.LightTone;
        miBuiltWarmth = UWWarmLight.Version;
        miBuiltObjectsAdded = ObjectsAdded; // Co-op:
        miBuiltTrueDark = UWTrueDark.Version; // Co-op:
        mOBuiltThings = mOLevelLoader.ObjectRoot; // Co-op:
        mbBuilt = true;

        fRefreshPlayerLight();

        if (liObjects > 0 || liLava > 0 || liFireplaces > 0)
            Debug.Log(string.Format("Remastered: {0} object lights, {1} lava lights and {3} fireplace lights on level {2}.",
                liObjects, liLava, miBuiltLevel + 1, liFireplaces));
    }

    // Co-op: THE SECOND GAME'S FIREPLACES (per user 2026-12-10: "The fireplaces in the city in UW2 don't emit light - can
    // these be added faint campfire-esque lights?"). A fireplace is a wall picture (T64.TR 102), part of the walls and no
    // thing of its own; a few hang as a wall panel (0x16E/0x16F) with that picture. A faint campfire before each.
    // Co-op: the second game's painted fireplaces (CoopFireplaces says where) get a faint fire of their own.
    private const int CampfireObjectId = 298;
    private const float FireplaceTiles = 3f;

    /// <summary>Of the campfire's brightness.</summary>
    private const float FireplaceShare = 0.35f;

    private int fAddFireplaceLights(UnderworldRevisited.UWSettings pOSettings)
    {
        UWLightSourceTable.Row lOFire;

        if (!UWLightSourceTable.TryGet(CampfireObjectId, out lOFire))
            return 0;

        System.Collections.Generic.List<Vector3> lOFound = UWCoop.CoopFireplaces.Find(mOLevelLoader);

        foreach (Vector3 lOAt in lOFound)
            fAddFireplaceLight(lOAt, lOFire, pOSettings);

        return lOFound.Count;
    }

    private void fAddFireplaceLight(Vector3 pOAt, UWLightSourceTable.Row pOFire, UnderworldRevisited.UWSettings pOSettings)
    {
        fCreateLight(mOHost.transform, pOAt, FireplaceTiles, pOFire.Brightness * FireplaceShare * pOSettings.RemasterLightBrightness,
            fGetLightColour(CampfireObjectId), pOFire.Flicker * pOSettings.RemasterFireFlicker, pOFire.Shadows,
            pOSettings.RemasterFireJitter * 0.5f, null, 0f);
    }

    // Co-op: True Dark's chandeliers (UWWallTorches): wider than a torch, warm, a candle's slight flicker. It casts
    // shadows, or it would light the rooms behind the walls.
    private const float ChandelierTiles = 7f;
    private const float ChandelierBrightness = 0.25f;
    private const float ChandelierFlicker = 0.15f;
    private static readonly Color ChandelierColour = new Color(1f, 0.72f, 0.42f);
    private Light mOChandelier; // the first to be given shadows

    private void fAddChandelierLights(UnderworldRevisited.UWSettings pOSettings)
    {
        mOChandelier = null;

        foreach (Vector3 lOAt in UWWallTorches.Chandeliers(mOLevelLoader))
        {
            GameObject lOObject = fCreateLight(mOHost.transform, lOAt, ChandelierTiles,
                ChandelierBrightness * pOSettings.RemasterLightBrightness, ChandelierColour,
                ChandelierFlicker * pOSettings.RemasterFireFlicker, true, 0f, null, 0f);

            mOChandelier = lOObject.GetComponent<Light>();
        }
    }

    // Co-op: True Dark's wall torches (UWWallTorches) burn like a torch, without shadows (there are many).
    private void fAddWallTorchLights(UnderworldRevisited.UWSettings pOSettings)
    {
        UWLightSourceTable.Row lOTorch;

        if (!UWLightSourceTable.TryGet(UWObjectIds.Torch, out lOTorch))
            return;

        float lfGlow = lOTorch.Glow * pOSettings.RemasterSpriteGlow;

        foreach (UWWallTorches.Torch lOWall in UWWallTorches.For(mOLevelLoader))
        {
            mOGlowingRenderers.AddRange(lOWall.Renderers);
            UWLightFlicker.SetGlowThreshold(lOWall.Renderers, lOTorch.GlowThreshold, ref mOBlock);

            fCreateLight(mOHost.transform, lOWall.Light, lOTorch.Tiles, lOTorch.Brightness * pOSettings.RemasterLightBrightness,
                fGetLightColour(UWObjectIds.Torch), lOTorch.Flicker * pOSettings.RemasterFireFlicker * 0.5f, false, 0f,
                lOWall.Renderers, lfGlow);
        }
    }

    private int fAddObjectLights(UnderworldRevisited.UWSettings pOSettings)
    {
        UWEntityInfo[] lOEntities = mOLevelLoader.GetWorldEntities();

        if (lOEntities == null)
            return 0;

        int liCount = 0;

        for (int liAt = 0; liAt < lOEntities.Length; liAt++)
        {
            UWEntityInfo lOEntity = lOEntities[liAt];

            if (lOEntity == null || lOEntity.ObjectData == null)
                continue;

            UWLightSourceTable.Row lORecipe;

            if (!UWLightSourceTable.TryGet(lOEntity.ObjectData.ID, out lORecipe))
                continue;

            // The LIGHT of open fire flickers strongly and jitters, the GLOW of the sprite
            // only weakly - a pulsing flame image looked odd, the dancing light
            // did not (per user, 2026-09-12).
            float lfFlicker = lORecipe.OpenFire
                ? lORecipe.Flicker * pOSettings.RemasterFireFlicker
                : lORecipe.Flicker;

            float lfJitter = lORecipe.OpenFire ? pOSettings.RemasterFireJitter : 0f;
            float lfGlow = lORecipe.Glow * pOSettings.RemasterSpriteGlow;

            Renderer[] lORenderers = lOEntity.GetComponentsInChildren<Renderer>(true);

            mOGlowingRenderers.AddRange(lORenderers);
            UWLightFlicker.SetGlowThreshold(lORenderers, lORecipe.GlowThreshold, ref mOBlock);

            // Steady light sources glow evenly - setting it once is enough. Flickering ones
            // are set by UWLightFlicker every frame in step with their light.
            if (lfFlicker <= 0f)
                UWLightFlicker.SetGlow(lORenderers, lfGlow, ref mOBlock);

            Color lOColour = fGetLightColour(lOEntity.ObjectData.ID);

            GameObject lOLight = fCreateLight(lOEntity.transform, Vector3.up * 8f, lORecipe.Tiles,
                lORecipe.Brightness * pOSettings.RemasterLightBrightness,
                lOColour, lfFlicker,
                lORecipe.Shadows, lfJitter, lORenderers, lfGlow);

            // Sparks and smoke hang on the light and disappear with it.
            if (lORecipe.Fire > 0f)
                UWRemasterParticles.AddFire(lOLight.transform, lOColour, lORecipe.Fire,
                    pOSettings.RemasterFireSparks, pOSettings.RemasterFireSmoke);

            liCount++;
        }

        return liCount;
    }

    /// <summary>
    /// A light above every so-many-th lava tile. The lava has glowed by itself since stage 3,
    /// but a glowing pixel lights up nothing around it in a forward renderer
    /// - that takes real lamps.
    /// </summary>
    private int fAddLavaLights(UnderworldRevisited.UWSettings pOSettings)
    {
        UWLevel lOLevel = mOLevelLoader.CurrentLevel;
        List<UWTexture> lOFloors = mOLevelLoader.UWDataImporter.Textures
            .GetTexturesByType(UWTexture.TextureTypes.FLOOR);

        Dictionary<int, bool> lOIsLava = new Dictionary<int, bool>();
        int liCount = 0;
        int liSize = UWWorldScale.TilesPerAxis;
        UWTerrainUw2 lOTerrainUw2 = UWGameSession.Current.Game.Game == UWGame.Uw2 && mOLevelLoader.UWDataImporter.Terrain != null
            ? mOLevelLoader.UWDataImporter.Terrain.Uw2 : null;

        // THE SECOND GAME'S LAVA WALLS (per user 2026-11-26: "Lava textures in Remastered should be bright without a light too,
        // and if possible give light like the floor lava"): an open tile draws its walls in its own wall texture
        // (UWLevelMeshBuilder), so one whose wall texture TERRAIN.DAT calls lava and that has a solid side shows lava walls.
        // A lamp in every other such tile, before the floors' share of the lights.
        for (int liY = 0; lOTerrainUw2 != null && liY < liSize; liY += 2)
        {
            for (int liX = 0; liX < liSize; liX += 2)
            {
                if (liCount >= MaxLavaLights)
                    return liCount;

                UWTile lOTile = lOLevel.GetTile(liX, liY);

                if (lOTile == null || lOTile.TileType == UWTile.TileTypeEnum.solid
                    || lOTerrainUw2.Class(lOTile.TextureWall) != UWTerrainUw2.ClassLava || !fHasSolidSide(lOLevel, liX, liY))
                    continue;

                fCreateLight(mOHost.transform, new Vector3(UWUnits.TileCentreToWorldAxis(liX), lOTile.FloorHeight + 16f,
                    UWUnits.TileCentreToWorldAxis(liY)), UWLightSourceTable.LavaTiles,
                    UWLightSourceTable.LavaBrightness * pOSettings.RemasterLightBrightness,
                    new Color(UWLightSourceTable.LavaRed, UWLightSourceTable.LavaGreen, UWLightSourceTable.LavaBlue),
                    UWLightSourceTable.LavaFlicker, false, 0f, null, 0f);

                liCount++;
            }
        }

        for (int liY = 0; liY < liSize; liY += LavaLightSpacing)
        {
            for (int liX = 0; liX < liSize; liX += LavaLightSpacing)
            {
                if (liCount >= MaxLavaLights)
                    return liCount;

                UWTile lOTile = lOLevel.GetTile(liX, liY);

                if (lOTile == null || lOTile.TileType == UWTile.TileTypeEnum.solid)
                    continue;

                bool lbLava;

                // THE SECOND GAME'S LAVA is a terrain class, not a palette range (UWPaletteRotation.IsLavaIndex; per user
                // 2026-11-26): its tiles are the rules' lava tiles (TERRAIN.DAT).
                if (lOTerrainUw2 != null)
                    lbLava = mOLevelLoader.IsLavaTile(lOTile);
                else if (!lOIsLava.TryGetValue(lOTile.TextureFloor, out lbLava))
                {
                    lbLava = lOTile.TextureFloor < lOFloors.Count
                        && fGetLavaShare(lOFloors[lOTile.TextureFloor], mOLevelLoader.UWDataImporter.GameData.Profile.Game) >= LavaFloorShare;

                    lOIsLava[lOTile.TextureFloor] = lbLava;
                }

                if (!lbLava)
                    continue;

                Vector3 lOAt = new Vector3(UWUnits.TileCentreToWorldAxis(liX),
                    lOTile.FloorHeight + 16f, UWUnits.TileCentreToWorldAxis(liY));

                fCreateLight(mOHost.transform, lOAt, UWLightSourceTable.LavaTiles,
                    UWLightSourceTable.LavaBrightness * pOSettings.RemasterLightBrightness,
                    new Color(UWLightSourceTable.LavaRed, UWLightSourceTable.LavaGreen, UWLightSourceTable.LavaBlue),
                    UWLightSourceTable.LavaFlicker, false, 0f, null, 0f);

                liCount++;
            }
        }

        return liCount;
    }

    private GameObject fCreateLight(Transform pOParent, Vector3 pOLocalPosition, float pfTiles,
        float pfBrightness, Color pOColour, float pfFlicker, bool pbShadows,
        float pfJitter, Renderer[] pORenderers, float pfGlow)
    {
        GameObject lOObject = new GameObject("Remastered Light");

        lOObject.transform.SetParent(pOParent, false);
        lOObject.transform.localPosition = pOLocalPosition;

        Light lOLight = lOObject.AddComponent<Light>();

        lOLight.type = LightType.Point;
        lOLight.color = pOColour;
        lOLight.range = pfTiles * UWWorldScale.TileSize;

        // Same calculation as for the player light (UWLighting): URP uses one over
        // distance squared, a tile is 64 units wide.
        lOLight.intensity = pfBrightness * UWWorldScale.TileSize
            * UWWorldScale.TileSize * pfTiles * pfTiles;

        // Shadows are distributed by fUpdateShadowLights - only register here.
        lOLight.shadows = LightShadows.None;
        lOLight.shadowStrength = 0.8f;

        if (pbShadows)
            mOShadowLights.Add(lOLight);

        if (pfFlicker > 0f)
            lOObject.AddComponent<UWLightFlicker>().Initialise(lOLight.intensity, pfFlicker,
                pfJitter, pORenderers, pfGlow,
                UnderworldRevisited.UWSettings.Instance != null ? UnderworldRevisited.UWSettings.Instance.RemasterSpriteFlicker : 0.06f);

        mOLights.Add(lOObject);

        return lOObject;
    }

    private static int fGetParticleState(UnderworldRevisited.UWSettings pOSettings)
    {
        return pOSettings.RemasterFireSparks.GetHashCode()
            ^ (pOSettings.RemasterFireSmoke.GetHashCode() * 3)
            ^ (pOSettings.RemasterDust.GetHashCode() * 7);
    }

    private void fClear()
    {
        for (int liAt = 0; liAt < mOLights.Count; liAt++)
        {
            if (mOLights[liAt] != null)
                Object.Destroy(mOLights[liAt]);
        }

        mOLights.Clear();
        mOShadowLights.Clear();
        UWLightWalls.Clear(); // Co-op:
        mfNextWalls = 0f;

        // The sprites glow only in this mode.
        UWLightFlicker.SetGlow(mOGlowingRenderers.ToArray(), 0f, ref mOBlock);
        mOGlowingRenderers.Clear();

        mbBuilt = false;
        miBuiltLevel = -1;

        fRefreshPlayerLight();
    }

    /// <summary>The player light casts shadows only in this mode - it has to notice the
    /// switch (UWLighting otherwise only sets it on a new light source).</summary>
    private void fRefreshPlayerLight()
    {
        UWLighting lOLighting = mOHost.Lighting;

        if (lOLighting != null)
            lOLighting.RefreshPlayerLight();
    }

    /// <summary>The light colour from the object's image - see UWLightColour, which the
    /// player's carried light also uses.</summary>
    private Color fGetLightColour(int piId)
    {
        return UWLightColour.FromObject(mOLevelLoader.UWDataImporter, piId, UWLightColour.Fallback);
    }

    /// <summary>Whether a tile has a solid neighbour on one of its four sides (or is a diagonal tile): it shows walls.</summary>
    private static bool fHasSolidSide(UWLevel pOLevel, int piX, int piY)
    {
        UWTile lOTile = pOLevel.GetTile(piX, piY);

        if (lOTile != null && lOTile.TileType >= UWTile.TileTypeEnum.diagonal_se && lOTile.TileType <= UWTile.TileTypeEnum.diagonal_nw)
            return true;

        int[] liSteps = { 1, 0, -1, 0, 0, 1, 0, -1 };

        for (int liAt = 0; liAt < liSteps.Length; liAt += 2)
        {
            UWTile lONext = pOLevel.GetTile(piX + liSteps[liAt], piY + liSteps[liAt + 1]);

            if (lONext == null || lONext.TileType == UWTile.TileTypeEnum.solid)
                return true;
        }

        return false;
    }

    private static float fGetLavaShare(UWTexture pOTexture, UWGame peGame)
    {
        byte[] lyIndices = pOTexture == null ? null : pOTexture.GetMainPaletteIndices();

        if (lyIndices == null || lyIndices.Length == 0)
            return 0f;

        int liLava = 0;

        for (int liAt = 0; liAt < lyIndices.Length; liAt++)
        {
            if (UWPaletteRotation.IsLavaIndex(peGame, lyIndices[liAt]))
                liLava++;
        }

        return (float)liLava / lyIndices.Length;
    }

    /// <summary>Remastered goes: the lights, the dust and the sprites' glow go.</summary>
    public void Clear()
    {
        if (mbBuilt)
            fClear();
    }

    /// <summary>The scene goes (as the component's OnDestroy did).</summary>
    public void Dispose()
    {
        fClear();
    }
}
