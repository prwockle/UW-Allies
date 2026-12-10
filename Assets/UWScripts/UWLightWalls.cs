using UnityEngine;
using UWDataImport.UWData;

// Co-op: WHAT STOPS THE LIGHT, for UWWallShadow.hlsl (per user 2026-12-10: lights shone through walls): the level's squares
// and its closed doors in one 64 x 64 picture. A closed portcullis is bars, light passes it. Asked while the Remastered
// lights are in force (UWRemasterLights), and sent to the graphics card only when something has changed - a door, or a
// wall a trap has moved.
public static class UWLightWalls
{
    private static readonly int msTextureId = Shader.PropertyToID("_UWLightWalls");
    private static readonly int msReadyId = Shader.PropertyToID("_UWLightWallsReady");

    private static Texture2D msTexture;
    private static Color32[] msSent;
    private static Color32[] msNow;

    public static void Refresh(UWLevelLoader pOLoader)
    {
        if (pOLoader == null || pOLoader.CurrentLevel == null)
        {
            Clear();

            return;
        }

        int liSize = UWWorldScale.TilesPerAxis;
        UWLevel lOLevel = pOLoader.CurrentLevel;

        if (msNow == null)
            msNow = new Color32[liSize * liSize];

        for (int liY = 0; liY < liSize; liY++)
        {
            for (int liX = 0; liX < liSize; liX++)
            {
                UWTile lOTile = lOLevel.GetTile(liX, liY);

                msNow[(liY * liSize) + liX] = new Color32(lOTile == null ? (byte)0 : (byte)(int)lOTile.TileType, 0, 0, 255);
            }
        }

        fAddClosedDoors(pOLoader.GetWorldEntities(), liSize);

        if (msTexture == null)
        {
            msTexture = new Texture2D(liSize, liSize, TextureFormat.RGBA32, false, true);
            msTexture.name = "UW Light Walls";
            msTexture.filterMode = FilterMode.Point;
            msTexture.wrapMode = TextureWrapMode.Clamp;
            msSent = null;
        }

        if (!fSameAsSent())
        {
            msTexture.SetPixels32(msNow);
            msTexture.Apply(false, false);
            msSent = (Color32[])msNow.Clone();
        }

        UWShaderGlobals.SetTexture(msTextureId, msTexture);
        UWShaderGlobals.SetFloat(msReadyId, 1f);
    }

    public static void Clear()
    {
        UWShaderGlobals.SetFloat(msReadyId, 0f);
    }

    private static void fAddClosedDoors(UWEntityInfo[] pOEntities, int piSize)
    {
        foreach (UWEntityInfo lOEntity in pOEntities)
        {
            if (lOEntity == null || !lOEntity.IsDoor || lOEntity.ObjectData == null || lOEntity.TileData == null)
                continue;

            int liId = lOEntity.ObjectData.ID;

            if (UWObjectIds.IsOpenDoor(liId) || UWObjectIds.IsPortcullis(liId))
                continue;

            int liX = lOEntity.TileData.X;
            int liY = lOEntity.TileData.Z;
            bool lbAcrossX;
            float lfPlane;

            if (liX < 0 || liY < 0 || liX >= piSize || liY >= piSize || !UWOwnTile.TryGetDoorPlane(liX, liY, out lbAcrossX, out lfPlane))
                continue;

            // Where the plane stands in its square: the square starts half a tile before its centre.
            float lfCorner = ((lbAcrossX ? liX : liY) - 0.5f) * UWWorldScale.TileSize;
            byte lyPlace = (byte)Mathf.RoundToInt(Mathf.Clamp01((lfPlane - lfCorner) / UWWorldScale.TileSize) * 255f);
            int liAt = (liY * piSize) + liX;

            msNow[liAt] = new Color32(msNow[liAt].r, (byte)(lbAcrossX ? 1 : 2), lyPlace, 255);
        }
    }

    private static bool fSameAsSent()
    {
        if (msSent == null)
            return false;

        for (int i = 0; i < msNow.Length; i++)
        {
            if (msNow[i].r != msSent[i].r || msNow[i].g != msSent[i].g || msNow[i].b != msSent[i].b)
                return false;
        }

        return true;
    }
}
