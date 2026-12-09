using System.Collections.Generic;
using UnityEngine;
using UWDataImport.UWData;

namespace UWCoop
{
    // THE GOBLINS' HANDS (per user 2026-12-08: "Goblins have normal first person human hand sprites with skin tone tinted
    // green if possible - otherwise no change"). The first-person weapon pictures keep the human hand; where a picture's
    // colour is a skin tone it turns green of the same lightness. The first game's pictures are indices of the weapon palette
    // (Green: a copy with other indices, kept per picture), the second game's colours are made from its weapon colour map
    // entry by entry (GreenColour).
    public static class CoopRaceHands
    {
        private static readonly Dictionary<UWTexture, UWTexture> msGreen = new Dictionary<UWTexture, UWTexture>();

        // A skin tone: warm (orange-pink), not too grey and not too deep a brown (the wood and the leather of the hilts keep
        // theirs).
        public static bool IsSkin(byte pyRed, byte pyGreen, byte pyBlue)
        {
            Color.RGBToHSV(new Color32(pyRed, pyGreen, pyBlue, 255), out float lfHue, out float lfSaturation, out float lfValue);

            return lfHue >= 0.01f && lfHue <= 0.1f && lfSaturation >= 0.2f && lfSaturation <= 0.62f && lfValue >= 0.3f;
        }

        // The skin colour as a green of the same lightness.
        public static Color32 GreenColour(Color32 pOSkin)
        {
            Color.RGBToHSV(pOSkin, out _, out float lfSaturation, out float lfValue);

            Color lOGreen = Color.HSVToRGB(0.27f, Mathf.Clamp01(lfSaturation * 1.15f + 0.1f), lfValue);

            return new Color32((byte)(lOGreen.r * 255f), (byte)(lOGreen.g * 255f), (byte)(lOGreen.b * 255f), pOSkin.a);
        }

        // The first game's picture with its skin tones turned green (the picture itself where it has none or cannot be
        // made).
        public static UWTexture Green(UWTexture pOSource)
        {
            if (pOSource == null || pOSource.PaletteIndices == null || pOSource.Palettes == null)
                return pOSource;

            if (msGreen.TryGetValue(pOSource, out UWTexture lOKept))
                return lOKept;

            UWTexture lOMade = null;

            try
            {
                lOMade = fMake(pOSource);
            }
            catch (System.Exception lOError)
            {
                Debug.LogWarning("[Coop] the goblin's hand could not be made: " + lOError.Message);
            }

            msGreen[pOSource] = lOMade ?? pOSource;

            return msGreen[pOSource];
        }

        private static UWTexture fMake(UWTexture pOSource)
        {
            byte[] lyMain = pOSource.GetMainPaletteIndices();
            UWPalette lOMain = pOSource.Palettes.GetPalette(pOSource.MainPaletteIndex);

            if (lyMain == null || lOMain == null)
                return null;

            // The picture's own colours by its index (the 16 of an auxiliary palette, or the main 256).
            UWColor32[] lOColours = pOSource.PaletteColours();

            // The palette's greens, for a skin's lightness the nearest.
            List<int> liGreens = new List<int>();

            for (int liAt = 1; liAt < 256; liAt++)
            {
                UWColor32 lOColour = lOMain.GetUWColor(liAt);

                if (lOColour.G > 40 && lOColour.G >= lOColour.R * 1.15f && lOColour.G >= lOColour.B * 1.3f)
                    liGreens.Add(liAt);
            }

            if (liGreens.Count == 0)
                return null;

            byte[] lyNew = new byte[pOSource.PaletteIndices.Length];
            int liChanged = 0;
            Dictionary<int, byte> lOChosen = new Dictionary<int, byte>();

            for (int liAt = 0; liAt < lyNew.Length; liAt++)
            {
                int liIndex = pOSource.PaletteIndices[liAt];

                lyNew[liAt] = lyMain[liAt];

                if (liIndex == 0 || liIndex >= lOColours.Length)
                    continue;

                if (!lOChosen.TryGetValue(liIndex, out byte lyGreen))
                {
                    UWColor32 lOSkin = lOColours[liIndex];

                    if (IsSkin(lOSkin.R, lOSkin.G, lOSkin.B))
                    {
                        Color32 lOWant = GreenColour(new Color32(lOSkin.R, lOSkin.G, lOSkin.B, 255));
                        int liBest = liGreens[0];
                        float lfBest = float.MaxValue;

                        foreach (int liGreen in liGreens)
                        {
                            UWColor32 lOTry = lOMain.GetUWColor(liGreen);
                            float lfDistance = ((lOTry.R - lOWant.r) * (lOTry.R - lOWant.r)) + ((lOTry.G - lOWant.g) * (lOTry.G - lOWant.g))
                                + ((lOTry.B - lOWant.b) * (lOTry.B - lOWant.b));

                            if (lfDistance < lfBest)
                            {
                                lfBest = lfDistance;
                                liBest = liGreen;
                            }
                        }

                        lyGreen = (byte)liBest;
                    }
                    else
                        lyGreen = 0;

                    lOChosen[liIndex] = lyGreen;
                }

                if (lyGreen != 0)
                {
                    lyNew[liAt] = lyGreen;
                    liChanged++;
                }
            }

            if (liChanged == 0)
                return null;

            UWTexture lOCopy = pOSource.WithPixels(lyNew);

            // (The indices are the main palette's now.)
            lOCopy.AuxPaletteIndex = 255;

            return lOCopy;
        }
    }
}
