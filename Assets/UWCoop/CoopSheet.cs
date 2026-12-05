using System;
using System.IO;
using System.Text;
using UnderworldRevisited.Build;
using UnityEngine;
using UWDataImport;
using UWDataImport.UWData;

namespace UWCoop
{
    // A contact sheet of the game's creature pictures: per creature id one row cell of the standing picture seen from the
    // front (slot 0x24) and the four walking pictures from the front (slot 0x84), so a stand-in for the other player can be
    // chosen by eye. Also writes a text list with the names. Test helper (-coop-sheet).
    public static class CoopSheet
    {
        private const int CellWidth = 72;
        private const int CellHeight = 84;
        private const int PicturesPerCell = 5;
        private const int Rows = 16;
        private const int Columns = 4;

        // Whether the pictures of the game in force are there to draw from.
        public static bool IsReady(DataImport pOData)
        {
            if (pOData == null)
                return false;

            if (CoopGame.Chosen == "uw2")
                return pOData.GameData != null && pOData.GameData.CritterArtUw2 != null && pOData.GameData.CritterArtUw2.IsLoaded;

            return pOData.CritterAnimations != null && pOData.CritterAnimations.IsLoaded;
        }

        public static void Write(DataImport pOData, string psPath)
        {
            bool lbSecond = CoopGame.Chosen == "uw2";
            int liCellWidth = CellWidth * PicturesPerCell;
            Texture2D lOSheet = new Texture2D(liCellWidth * Columns, CellHeight * Rows, TextureFormat.RGBA32, false);
            Color32 lOBack = new Color32(36, 36, 52, 255);
            Color32 lOLine = new Color32(70, 70, 96, 255);
            Color32[] lOFill = new Color32[lOSheet.width * lOSheet.height];

            for (int liAt = 0; liAt < lOFill.Length; liAt++)
                lOFill[liAt] = lOBack;

            lOSheet.SetPixels32(lOFill);

            StringBuilder lOList = new StringBuilder();

            lOList.AppendLine("column,row  id  name  animation  palette  idle(0x24)  walk(0x84)");

            for (int liIndex = 0; liIndex < 64; liIndex++)
            {
                int liId = 0x40 + liIndex;
                int liColumn = liIndex / Rows;
                int liRow = liIndex % Rows;
                string lsName = UWText.ObjectName(pOData, liId);
                int liAnimation;
                int liPalette;

                if (lbSecond)
                {
                    int liMap = pOData.GameData.CritterArtUw2.MapOf(liIndex);

                    liAnimation = liMap == UWCritterArtUw2.NoMap ? -1 : liMap;
                    liPalette = pOData.GameData.CritterArtUw2.PaletteOf(liIndex);
                }
                else
                {
                    liAnimation = pOData.CritterAnimations.GetAnimationForObject(liId);
                    liPalette = pOData.CritterAnimations.GetAuxPaletteForObject(liId);
                }

                int liIdle = 0;
                int liWalk = 0;

                if (liAnimation >= 0)
                {
                    UWCritterAtlas lOAtlas = lbSecond ? UWCritterAtlasBuilder.BuildUw2(pOData, liAnimation, liPalette, FilterMode.Point, 0)
                        : UWCritterAtlasBuilder.Build(pOData, liAnimation, liPalette, FilterMode.Point, 0);

                    if (lOAtlas != null && lOAtlas.Texture != null)
                    {
                        Texture2D lOReadable = fReadable(lOAtlas.Texture);

                        // From the front: view 4 in both games. The second game's sequences are 0 standing and 1 walking.
                        int[] lOIdle = lOAtlas.GetFramesForSlot(lbSecond ? UWCritterAtlasBuilder.Uw2Slot(0, UWCritterAnimations.FrontView)
                            : UWCritterAnimations.SlotIdleFirstDirection + UWCritterAnimations.FrontView);
                        int[] lOWalk = lOAtlas.GetFramesForSlot(lbSecond ? UWCritterAtlasBuilder.Uw2Slot(1, UWCritterAnimations.FrontView)
                            : UWCritterAnimations.SlotWalkFirstDirection + UWCritterAnimations.FrontView);

                        liIdle = lOIdle != null ? lOIdle.Length : 0;
                        liWalk = lOWalk != null ? lOWalk.Length : 0;

                        int liX = liColumn * liCellWidth;
                        int liTop = (Rows - 1 - liRow) * CellHeight;

                        if (liIdle > 0)
                            fDraw(lOSheet, lOReadable, lOAtlas, lOIdle[0], liX, liTop);

                        for (int liFrame = 0; liFrame < liWalk && liFrame < PicturesPerCell - 1; liFrame++)
                            fDraw(lOSheet, lOReadable, lOAtlas, lOWalk[liFrame], liX + ((liFrame + 1) * CellWidth), liTop);

                        UnityEngine.Object.Destroy(lOReadable);
                    }
                }

                // Separator under each cell.
                int liLineY = (Rows - 1 - liRow) * CellHeight;

                for (int liPx = 0; liPx < liCellWidth; liPx++)
                    lOSheet.SetPixel((liColumn * liCellWidth) + liPx, liLineY, lOLine);

                lOList.AppendLine(liColumn + "," + liRow + "  0x" + liId.ToString("X2") + "  " + lsName + "  anim " + liAnimation + "  palette " + liPalette
                    + "  idle " + liIdle + "  walk " + liWalk);
            }

            lOSheet.Apply();

            string lsDirectory = Path.GetDirectoryName(psPath);

            if (!string.IsNullOrEmpty(lsDirectory))
                Directory.CreateDirectory(lsDirectory);

            File.WriteAllBytes(psPath, lOSheet.EncodeToPNG());
            File.WriteAllText(psPath + ".txt", lOList.ToString());
            UnityEngine.Object.Destroy(lOSheet);
            Debug.Log("[Coop] contact sheet written: " + psPath);
        }

        // A readable copy of a texture the GPU holds.
        private static Texture2D fReadable(Texture2D pOSource)
        {
            RenderTexture lOTarget = RenderTexture.GetTemporary(pOSource.width, pOSource.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture lOPrevious = RenderTexture.active;

            Graphics.Blit(pOSource, lOTarget);
            RenderTexture.active = lOTarget;

            Texture2D lOCopy = new Texture2D(pOSource.width, pOSource.height, TextureFormat.RGBA32, false);

            lOCopy.ReadPixels(new Rect(0, 0, pOSource.width, pOSource.height), 0, 0);
            lOCopy.Apply();
            RenderTexture.active = lOPrevious;
            RenderTexture.ReleaseTemporary(lOTarget);

            return lOCopy;
        }

        // One picture of the atlas onto the sheet, feet at the cell's bottom, clipped to the cell.
        private static void fDraw(Texture2D pOSheet, Texture2D pOAtlasPixels, UWCritterAtlas pOAtlas, int piFrame, int piX, int piTop)
        {
            if (piFrame < 0 || piFrame >= pOAtlas.UvRects.Length)
                return;

            Rect lOUv = pOAtlas.UvRects[piFrame];
            Vector2Int lOSize = pOAtlas.Sizes[piFrame];
            int liSrcX = Mathf.RoundToInt(lOUv.x * pOAtlasPixels.width);
            int liSrcY = Mathf.RoundToInt(lOUv.y * pOAtlasPixels.height);
            int liWidth = Mathf.Min(lOSize.x, CellWidth - 2);
            int liHeight = Mathf.Min(lOSize.y, CellHeight - 3);

            if (liWidth <= 0 || liHeight <= 0)
                return;

            Color[] lOPixels = pOAtlasPixels.GetPixels(liSrcX, liSrcY, liWidth, liHeight);
            int liDestX = piX + 1 + ((CellWidth - 2 - liWidth) / 2);
            int liDestY = piTop + 2;

            for (int liRow = 0; liRow < liHeight; liRow++)
            {
                for (int liColumn = 0; liColumn < liWidth; liColumn++)
                {
                    Color lOPixel = lOPixels[(liRow * liWidth) + liColumn];

                    if (lOPixel.a > 0.5f)
                        pOSheet.SetPixel(liDestX + liColumn, liDestY + liRow, lOPixel);
                }
            }
        }
    }
}
