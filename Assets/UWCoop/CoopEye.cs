using UnityEngine;
using UnderworldRevisited;
using UnderworldRevisited.Build;
using UWDataImport;
using UWDataImport.UWData;

namespace UWCoop
{
    // THE VIEW AT THE FIGURE'S EYES (per user 2026-12-08: "make all human eye heights match the sprite (approx, no need to
    // pixel-match) - same for the dwarf"; and with a goblin's figure made short "it didn't match the goblin's eyeline OR
    // adjust the height"). The game's view stands where its eye (0xA4 above the feet, UWWorldScale.EyeHeight) and the
    // view's offset put it, 43.75 units up, whoever plays - the first game's man's picture has its eyes at 49.4. Every
    // player's view now stands at about their own figure's eyes: EyeShare of the standing picture's height above its
    // anchor (the first game's man has his eyes 39.5 of 45 rows up; the mountainman 33 of 40, his helmet's horns above:
    // MountainmanEyeRows), in the units
    // the world draws that picture at, times the chosen size. Measured on the picture the other player sees (the look's
    // figure, CoopLookScreen.BuildFigureAtlas), so the two agree. The camera takes it as UWCoopHooks.EyeRaise
    // (UWPlayerTerrain), never raised through the ceiling.
    public static class CoopEye
    {
        public const float EyeShare = (42f - 2.5f) / 45f;

        // The mountainman's standing picture facing the viewer is 40 rows above its anchor with the horns of his helmet,
        // his eyes 33 of them (measured on the paperdoll's copy of that picture, 2026-12-08): the share would put them
        // 2 rows into the helmet.
        public const float MountainmanEyeRows = 33f;

        // No view lower than this above the feet (a rat's eyes would put it on the floor), none raised by more.
        public const float LowestEye = 8f;
        public const float HighestRaise = 24f;

        // The first idle picture facing the viewer (the appearance screen's preview starts with it).
        private const int FacingView = 4;

        public static float GameView => UWWorldScale.EyeHeight + UWWorldScale.ViewOffsetUp;

        // The raise for a look (UWCoopHooks.EyeRaise), 0 where its figure's pictures cannot be had; psText says how.
        public static float Raise(DataImport pOData, CoopLook pOLook, bool pbFemale, out string psText)
        {
            psText = "the game's own (no figure to measure)";

            if (pOData == null || pOLook == null)
                return 0f;

            bool lbSecond = CoopGame.IsUw2;
            UWCritterAtlas lOAtlas = CoopLookScreen.BuildFigureAtlas(pOData, lbSecond, pOLook, pbFemale, false, out bool lbForeign, out int liObjectId);

            if (lOAtlas == null)
                return 0f;

            try
            {
                bool lbSecondSlots = lbSecond != lbForeign;
                int liRows = fStandingRows(lOAtlas, lbSecondSlots);

                if (liRows <= 0)
                    return 0f;

                // The units a row is drawn at (UWCritterAnimator.fBuildMesh): the second game's creatures 3/4, the first
                // game's the settings' height scale; the other game's sized to this game's man (CoopOtherGame.Scale).
                float lfRowUnits = lbSecondSlots ? UWCritterArtUw2.CreaturePixelScale
                    : UWSettings.Instance != null ? UWSettings.Instance.CritterSpriteHeightScale : UWSpriteScale.PixelHeight;

                if (lbForeign)
                    lfRowUnits *= CoopOtherGame.Scale;

                float lfSize = CoopLook.SizeFactor(pOLook.Size);
                bool lbMountainman = !lbSecondSlots && System.Array.IndexOf(CoopMountainFolk.ObjectIds, liObjectId & 0xFF) >= 0;
                float lfEyeRows = lbMountainman ? Mathf.Min(MountainmanEyeRows, liRows) : EyeShare * liRows;
                float lfEye = Mathf.Max(LowestEye, lfEyeRows * lfRowUnits * lfSize);
                float lfRaise = Mathf.Min(HighestRaise, lfEye - GameView);

                psText = "figure 0x" + (liObjectId & 0xFF).ToString("X2") + (lbForeign ? " (" + CoopOtherGame.Name + ")" : string.Empty) + ", " + liRows + " rows at "
                    + lfRowUnits.ToString("F2") + " x" + lfSize.ToString("F2") + ": eyes " + lfEye.ToString("F1") + " units up, the game's view "
                    + GameView.ToString("F2") + ", " + (lfRaise >= 0f ? "raised " : "lowered ") + Mathf.Abs(lfRaise).ToString("F1");

                return lfRaise;
            }
            finally
            {
                CoopLookScreen.DropFigureAtlas(lOAtlas);
            }
        }

        // The standing picture's rows above its anchor: its first idle frame facing the viewer, the walk's where it has
        // no idle, else the tallest frame.
        private static int fStandingRows(UWCritterAtlas pOAtlas, bool pbSecondSlots)
        {
            int[] liSlots = pbSecondSlots
                ? new[] { UWCritterAtlasBuilder.Uw2Slot(0, FacingView), UWCritterAtlasBuilder.Uw2Slot(1, FacingView) }
                : new[] { UWCritterAnimations.SlotIdleFirstDirection + FacingView, UWCritterAnimations.SlotWalkFirstDirection + FacingView };

            foreach (int liSlot in liSlots)
            {
                int[] liFrames = pOAtlas.GetFramesForSlot(liSlot);

                if (liFrames != null && liFrames.Length > 0 && liFrames[0] >= 0 && liFrames[0] < pOAtlas.Hotspots.Length && pOAtlas.Sizes[liFrames[0]].y > 0)
                    return pOAtlas.Hotspots[liFrames[0]].y;
            }

            int liTallest = 0;

            for (int liFrame = 0; liFrame < pOAtlas.Hotspots.Length; liFrame++)
            {
                if (pOAtlas.Sizes[liFrame].y > 0)
                    liTallest = Mathf.Max(liTallest, pOAtlas.Hotspots[liFrame].y);
            }

            return liTallest;
        }
    }
}
