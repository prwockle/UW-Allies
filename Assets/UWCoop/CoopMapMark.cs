using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;
using UWDataImport;
using UWDataImport.UWData;

namespace UWCoop
{
    // The other player on the open map, as DFU Allies' Detect Ally: while the map shows the level they stand on, the game's
    // own mark for the player (BUTTONS.GR 0x3F: the first game's small dagger, the second game's arrow) stands on their
    // square, in silver where this player's is gold, with their name over it as the game writes its map notes (capitals, the small font, the notes' ink). It
    // follows them while the map is open. Drawn over the map on the co-op HUD's classic canvas; the map itself is left alone.
    public sealed class CoopMapMark
    {
        private readonly RawImage mOMark;
        private readonly CoopHud.Line mOName;
        private readonly List<string> mOOne = new List<string> { string.Empty };

        private Texture2D mOTexture;
        private DataImport mOData;
        private bool mbUw2;

        // What was last drawn, for the log and the tests: the square, or -1 while none is drawn.
        public int ShownTileX { get; private set; } = -1;

        public int ShownTileY { get; private set; } = -1;

        public CoopMapMark(RectTransform pOFrame)
        {
            mOMark = CoopHud.MakeImage(pOFrame, "MapMark");
            mOName = CoopHud.MakeLine(pOFrame, "MapMarkName");
        }

        // The other player's mark on the map shown, when it shows their level (piLevelIndex, 0-based); hidden otherwise.
        public void Show(UWLevelLoader pOLoader, UWFont pOFont, string psName, float pfX, float pfZ, int piLevelIndex)
        {
            DataImport lOData = pOLoader != null ? pOLoader.UWDataImporter : null;

            if (lOData == null || CoopGame.MapLevelShown != piLevelIndex || !fEnsure(lOData))
            {
                Hide();

                return;
            }

            UWTilePos lOTile = UWTileQueries.WorldToTile(pfX, pfZ);
            int liLeft;
            int liTop;

            if (mbUw2)
            {
                // As UWMapScreenUw2.fArrowPlace and fOverlay: three pixels a square, the picture's top row counted from the
                // screen's bottom.
                liLeft = ((lOTile.X - 1) * 3) + UWClassicLayoutUw2.Map.PlayerOffsetX;
                liTop = UWScreenUi.ScreenHeight - 1 - (((lOTile.Y - 1) * 3) + UWClassicLayoutUw2.Map.PlayerOffsetY);
            }
            else
            {
                // As UWAutomapView.DrawMarkPicture: the dagger's column on the square's middle, its lowest row on the square's.
                liLeft = UWAutomapView.BlockLeft + (lOTile.X * UWAutomapView.TileSize) + (UWAutomapView.TileSize / 2) - UWClassicLayout.Map.PlayerMarkDaggerColumn;
                liTop = UWAutomapView.BlockTop + UWAutomapView.BlockSize - (lOTile.Y * UWAutomapView.TileSize) - mOTexture.height;
            }

            CoopHud.Place(mOMark, liLeft, liTop, mOTexture.width, mOTexture.height);
            mOMark.enabled = true;

            // In capitals, as the game's own notes: the small font has no small letters.
            mOOne[0] = (psName ?? string.Empty).ToUpperInvariant();

            // The name centred over the mark: beside it, it would run into this player's own mark a square or two away.
            int liLineHeight = pOFont.Height > 0 ? pOFont.Height : 5;
            int liNameWidth = CoopHud.MeasureText(pOFont, mOOne[0]);

            CoopHud.SetLine(mOName, pOFont, mOOne, fInk(lOData), liLeft + (mOTexture.width / 2) - (liNameWidth / 2), liTop - liLineHeight - 1, false, false);

            if (lOTile.X != ShownTileX || lOTile.Y != ShownTileY)
            {
                if (ShownTileX < 0)
                    Debug.Log("[Coop] map: " + psName + " is marked on square " + lOTile.X + "/" + lOTile.Y);

                ShownTileX = lOTile.X;
                ShownTileY = lOTile.Y;
            }
        }

        // The ink each game writes its map notes in (the name is written as one), without the HUD's shadow.
        private Color32 fInk(DataImport pOData)
        {
            if (mbUw2)
                return UWMapScreenUw2.InkOf(pOData);

            UWColor32 lOInk = UWClassicLayout.Map.NoteColour;

            return new Color32(lOInk.R, lOInk.G, lOInk.B, lOInk.A);
        }

        public void Hide()
        {
            mOMark.enabled = false;
            CoopHud.SetLine(mOName, null, null, default, 0, 0, false);
            ShownTileX = -1;
            ShownTileY = -1;
        }

        public void Destroy()
        {
            CoopHud.ReleaseLine(mOName);

            if (mOTexture != null)
                Object.Destroy(mOTexture);

            mOTexture = null;
        }

        // The game's mark in the map's palette, its gold turned to silver: each colour's brightness, a little cool.
        private bool fEnsure(DataImport pOData)
        {
            bool lbUw2 = CoopGame.IsUw2;

            if (mOTexture != null && mOData == pOData && mbUw2 == lbUw2)
                return true;

            if (mOTexture != null)
                Object.Destroy(mOTexture);

            mOTexture = null;
            mOData = pOData;
            mbUw2 = lbUw2;

            UWTexture lOMark = pOData.Textures != null ? pOData.Textures.GetTextureByType(UWTexture.TextureTypes.BUTTONS, lbUw2 ? UWClassicLayoutUw2.Map.PlayerPicture : UWClassicLayout.Map.PlayerMarkImage) : null;
            byte[] lyIndices = lOMark != null ? lOMark.GetMainPaletteIndices() : null;
            UWPalette lOPalette = pOData.Palettes != null
                ? pOData.Palettes.GetPalette(lbUw2 ? UWScreensUw2.PaletteOf(UWScreensUw2.ScreenEnum.Automap) : UWClassicLayout.Map.Palette)
                : null;

            if (lyIndices == null || lOPalette == null || lOMark.Width <= 0 || lOMark.Height <= 0 || lyIndices.Length < lOMark.Width * lOMark.Height)
                return false;

            mOTexture = new Texture2D(lOMark.Width, lOMark.Height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = "CoopMapMark"
            };

            Color32[] lOPixels = new Color32[lOMark.Width * lOMark.Height];

            for (int liRow = 0; liRow < lOMark.Height; liRow++)
            {
                for (int liColumn = 0; liColumn < lOMark.Width; liColumn++)
                {
                    byte lyIndex = lyIndices[(liRow * lOMark.Width) + liColumn];
                    int liAt = ((lOMark.Height - 1 - liRow) * lOMark.Width) + liColumn;

                    if (lyIndex == 0)
                    {
                        lOPixels[liAt] = new Color32(0, 0, 0, 0);

                        continue;
                    }

                    byte[] lyRgb = lOPalette.GetRGB(lyIndex);
                    int liGrey = ((lyRgb[0] * 30) + (lyRgb[1] * 59) + (lyRgb[2] * 11)) / 100;

                    // Bright parts (the gold) become silver; the dark shadow stays dark.
                    int liLift = liGrey > 80 ? Mathf.Min(255, liGrey + 40) : liGrey;

                    lOPixels[liAt] = new Color32((byte)Mathf.Max(0, liLift - 12), (byte)Mathf.Max(0, liLift - 4), (byte)liLift, 255);
                }
            }

            mOTexture.SetPixels32(lOPixels);
            mOTexture.Apply(false, false);
            mOMark.texture = mOTexture;

            return true;
        }
    }
}
