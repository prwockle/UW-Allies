using System.Collections.Generic;
using UnityEngine;
using UWDataImport.UWData;
using UnderworldRevisited.Build;

namespace UWCoop
{
    // The fireplaces of the second game's cities. They are no light sources of the game's: nearly all are a wall picture
    // (number 102 of the wall textures, a hearth with its fire painted in), a few are wall panel objects showing the same
    // picture. Both of the port's looks ask here where they are, to give each a faint fire light (UWRemasterLights and
    // UWPaletteEffects). Only what is seen changes; this holds in single player too.
    public static class CoopFireplaces
    {
        private const int Picture = 102;
        private const float Height = 22f;
        private const float FromWall = 20f;

        private static readonly int[] msSteps = { 1, 0, -1, 0, 0, 1, 0, -1 };

        // Where each fireplace's light belongs, in the open tile in front of the hearth.
        public static List<Vector3> Find(UWLevelLoader pOLoader)
        {
            List<Vector3> lOFound = new List<Vector3>();

            if (pOLoader == null || pOLoader.CurrentLevel == null || pOLoader.UWDataImporter == null
                || UWGameSession.Current.Game.Game != UWGame.Uw2)
                return lOFound;

            UWLevel lOLevel = pOLoader.CurrentLevel;
            float lfOut = (UWWorldScale.TileSize * 0.5f) - FromWall;

            for (int liY = 0; liY < UWWorldScale.TilesPerAxis; liY++)
            {
                for (int liX = 0; liX < UWWorldScale.TilesPerAxis; liX++)
                {
                    UWTile lOTile = lOLevel.GetTile(liX, liY);

                    if (lOTile == null || lOTile.TileType == UWTile.TileTypeEnum.solid || lOTile.TextureWall != Picture)
                        continue;

                    for (int liAt = 0; liAt < msSteps.Length; liAt += 2)
                    {
                        UWTile lONext = lOLevel.GetTile(liX + msSteps[liAt], liY + msSteps[liAt + 1]);

                        if (lONext != null && lONext.TileType != UWTile.TileTypeEnum.solid)
                            continue;

                        lOFound.Add(new Vector3(UWUnits.TileCentreToWorldAxis(liX) + (msSteps[liAt] * lfOut), lOTile.FloorHeight + Height,
                            UWUnits.TileCentreToWorldAxis(liY) + (msSteps[liAt + 1] * lfOut)));
                    }
                }
            }

            UWEntityInfo[] lOEntities = pOLoader.GetWorldEntities();
            UWTexture lOPicture = pOLoader.UWDataImporter.Textures.GetTextureByType(UWTexture.TextureTypes.WALL, Picture);

            for (int liAt = 0; lOEntities != null && lOPicture != null && liAt < lOEntities.Length; liAt++)
            {
                UWEntityInfo lOEntity = lOEntities[liAt];

                if (lOEntity == null || lOEntity.ObjectData == null || (lOEntity.ObjectData.ID != 0x16E && lOEntity.ObjectData.ID != 0x16F)
                    || lOEntity.ObjectData.Texture != lOPicture)
                    continue;

                Vector3 lOAt = lOEntity.transform.position;
                int liX = UWUnits.WorldAxisToTile(lOAt.x);
                int liY = UWUnits.WorldAxisToTile(lOAt.z);
                UWTile lOTile = lOLevel.GetTile(liX, liY);

                if (lOTile == null)
                    continue;

                // The panel stands at its wall; its light a little way toward the tile's middle.
                Vector3 lOInward = new Vector3(UWUnits.TileCentreToWorldAxis(liX) - lOAt.x, 0f, UWUnits.TileCentreToWorldAxis(liY) - lOAt.z);

                if (lOInward.magnitude > 1f)
                    lOAt += lOInward.normalized * (FromWall * 0.75f);

                lOAt.y = lOTile.FloorHeight + Height;
                lOFound.Add(lOAt);
            }

            return lOFound;
        }
    }
}
