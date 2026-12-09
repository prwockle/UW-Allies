using System;
using System.Collections.Generic;
using System.IO;
using UnderworldRevisited;
using UnderworldRevisited.Build;
using UnityEngine;
using UWDataImport;
using UWDataImport.Presentation;
using UWDataImport.UWData;

namespace UWCoop
{
    // THE MOUNTAIN FOLK (per user 2026-12-08: "Add Mountain-folk aka Dwarves as an option, and look at what might have set
    // them apart stat-wise from humans (but otherwise make them the same but with dwarf starting appearance)"; then "Since UW2
    // has no mountain-folk at all, would it be possible to port them from UW1? Also, make sure their eyeline matches their
    // sprite eyeline").
    //
    // A race question after the sex in both games' character creation (UWCharacterGeneration.CoopRace...). A mountain man or
    // woman differs from a human in three things only:
    // - Attributes: what set the first game's mountainmen apart from its human fighters in its creature table (OBJECTS.DAT,
    //   mountainman 0x54 against fighter 0x5D and adventurer 0x7F): dexterity 13 against 27, intelligence 15 against 20, a
    //   blow of 11-12 against 10. Clumsier, less learned, harder hitting: strength +3, dexterity -2, intelligence -1 on the
    //   class's base values (the sum stays the same).
    // - Looks: the usual figure is the first game's mountainman (0x54, the red-bearded one) and the usual face his
    //   (GENHEAD.GR 0x16, one per creature kind). The second game has neither, so both come from the first game's files
    //   (its CRIT folder and GENHEAD.GR, beside the second game's in the same GOG installation): the figure's colours onto
    //   the nearest of the second game's palette, the face doubled (34x34 -> the second game's 64x70).
    // - The eye: every player sees from about their figure's eyes (CoopEye), so the mountain folk from lower down.
    public static class CoopMountainFolk
    {
        public const string Question = "Choose thy race:";

        // The answers: the book's answer buttons hold about ten letters of the creation's font in both games, so
        // "Mountain-folk" came out "Mountain-f" (shots of 2026-12-08); the user's other name for them fits.
        public static readonly string[] Names = { "Human", "Dwarf" };

        // Strength, dexterity, intelligence.
        public static readonly int[] Change = { 3, -2, -1 };

        // The red-bearded mountainman (0x54, his own colours; 0x56 is the same in another palette) and the face that
        // goes with him: GENHEAD.GR 0x16, red beard under a gold horned helmet (0x12 to 0x14 are the white-bearded one).
        public const int ObjectId = 0x54;
        public const byte FaceIndex = 0x16;

        // The mountain folk's faces in the portrait grid (CoopPortraits.SetMountain): his, then the white-bearded one.
        public static readonly byte[] FaceIndexes = { FaceIndex, 0x14 };

        // THE EYE (CoopEye): the standing pictures (frame 0 of CR33PAGE.N00 and CR32PAGE.N00) are 32x40 and 35x48, each
        // anchored 3 rows above its bottom; the eyes lie in row 35 and row 42 counted up from the bottom row - 32.5 and
        // 39.5 rows above the anchor, 37 and 45 rows: both at 0.878 of the picture's height above it (CoopEye.EyeShare). The
        // picture CoopEye measures, the first idle one facing the viewer, is 27x41 anchored a row above its bottom, 40 rows
        // up to the tips of his helmet's horns: his eyes 33 rows up there (CoopEye.MountainmanEyeRows), not 0.878 of it.

        // THE FIGURE'S SIZE IN THE SECOND GAME: the first game's man stands 48 rows tall at 5/4 units a row (60 units), the
        // second's (0x70) 69 rows at 3/4 (51.75). The mountainman, drawn at the first game's scale, shrinks by as much, so
        // he stands to the second game's man as he does to the first's (40 rows against 48).
        public static readonly float SecondGameScale = (69f * UWCritterArtUw2.CreaturePixelScale) / (48f * UWSpriteScale.PixelHeight);

        // The second game's faces (GHED.GR, HEADS.GR) are 64x70.
        public const int SecondFaceWidth = 64;
        public const int SecondFaceHeight = 70;

        public static bool IsMountainFolk(CoopLook pOLook)
        {
            return pOLook != null && pOLook.Race == CoopLook.RaceMountainFolk;
        }

        public static string RaceName(byte pyRace)
        {
            return pyRace < Names.Length ? Names[pyRace] : Names[0];
        }

        // The creation asks for the race in both games once the co-op layer is there.
        public static void Install()
        {
            UWCharacterGeneration.CoopRaceQuestion = Question;
            UWCharacterGeneration.CoopRaceNames = Names;
            UWCharacterGeneration.CoopRaceAttributes = new[] { null, Change };
        }

        // ------------------------------------------------------------------ the first game's files, in the second game

        private static bool mbFirstTried;
        private static string msFirstData;
        private static UWCritterAnimations mOFirstArt;
        private static UWPalettes mOFirstPalettes;
        private static readonly Dictionary<UWPalette, byte[]> mOPortMaps = new Dictionary<UWPalette, byte[]>();

        // The first game's DATA folder: the settings resolve it for the first game (its own setting, its GOG image
        // extracted into GameData/UW1), asked for a moment as the first game. Null when it cannot be found.
        public static string FirstGameDataPath()
        {
            if (mbFirstTried)
                return msFirstData;

            mbFirstTried = true;

            IUWGameProfile lOWas = UWSettings.Game;

            try
            {
                UWSettings.Game = UWGameProfiles.Uw1;
                msFirstData = UWSettings.Instance != null ? UWSettings.Instance.DataPath : null;
            }
            catch (Exception lOProblem)
            {
                Debug.LogWarning("[Coop] mountain folk: the first game's files could not be found: " + lOProblem.Message);
                msFirstData = null;
            }
            finally
            {
                UWSettings.Game = lOWas;
            }

            // Else the first game's extraction where the settings put it (its image may not be found from the second game's
            // installation).
            if (!UWSettings.IsValidDataPath(msFirstData))
            {
                string lsCached = Path.Combine(UWUserFolder.Combine("GameData"), "UW1", "DATA");

                msFirstData = UWSettings.IsValidDataPath(lsCached) ? lsCached : null;
            }

            Debug.Log("[Coop] mountain folk: the first game's files " + (msFirstData != null ? "at " + msFirstData : "NOT found"));

            return msFirstData;
        }

        public static UWCritterAnimations FirstGameArt()
        {
            if (mOFirstArt == null && FirstGameDataPath() != null)
            {
                UWCritterAnimations lOArt = new UWCritterAnimations(msFirstData);

                if (lOArt.IsLoaded && lOArt.GetAnimationForObject(ObjectId) >= 0)
                    mOFirstArt = lOArt;
            }

            return mOFirstArt;
        }

        private static UWPalettes fFirstPalettes()
        {
            if (mOFirstPalettes == null && FirstGameDataPath() != null)
                mOFirstPalettes = new UWPalettes(msFirstData);

            return mOFirstPalettes;
        }

        // The first game's colour slots onto the nearest colours of this palette (CoopLook's "redmean"); slot 0, the
        // pictures' clear, stays.
        public static byte[] PortMap(UWPalette pOTarget)
        {
            if (pOTarget == null)
                return null;

            if (mOPortMaps.TryGetValue(pOTarget, out byte[] lyKnown))
                return lyKnown;

            UWPalettes lOFirst = fFirstPalettes();
            UWPalette lOSource = lOFirst != null ? lOFirst.GetPalette(0) : null;

            if (lOSource == null)
                return null;

            byte[] lyMap = new byte[256];

            for (int liSlot = 1; liSlot < 256; liSlot++)
                lyMap[liSlot] = CoopLook.NearestSlot(pOTarget, new Color32(lOSource.Red[liSlot], lOSource.Green[liSlot], lOSource.Blue[liSlot], 255));

            mOPortMaps[pOTarget] = lyMap;

            return lyMap;
        }

        // The port, then the player's colours (or the ghost's) on this palette.
        public static byte[] Then(byte[] pyPort, byte[] pyAfter)
        {
            if (pyPort == null || pyAfter == null)
                return pyPort;

            byte[] lyMap = new byte[256];

            for (int liSlot = 0; liSlot < 256; liSlot++)
                lyMap[liSlot] = pyAfter[pyPort[liSlot]];

            return lyMap;
        }

        // The mountainman's atlas for the appearance screen's left page, in the running game's palette with the tints.
        public static UWCritterAtlas BuildAtlas(DataImport pOData, bool pbSecondGame, Color32[] pOTints)
        {
            if (pOData == null)
                return null;

            UWPalette lOPalette = pOData.Palettes.GetPalette(0);
            byte[] lyTints = CoopLook.Recolour(lOPalette, pOTints);

            if (!pbSecondGame)
            {
                int liAnimation = pOData.CritterAnimations != null ? pOData.CritterAnimations.GetAnimationForObject(ObjectId) : -1;

                return liAnimation < 0 ? null
                    : UWCritterAtlasBuilder.Build(pOData, liAnimation, pOData.CritterAnimations.GetAuxPaletteForObject(ObjectId), FilterMode.Point, 0, lyTints);
            }

            UWCritterAnimations lOArt = FirstGameArt();
            byte[] lyPort = PortMap(lOPalette);

            if (lOArt == null || lyPort == null)
                return null;

            int liFirst = lOArt.GetAnimationForObject(ObjectId);

            return UWCritterAtlasBuilder.Build(pOData, lOArt, lOPalette, liFirst, lOArt.GetAuxPaletteForObject(ObjectId), FilterMode.Point, 0,
                Then(lyPort, lyTints));
        }

        // ------------------------------------------------------------------ the face

        private sealed class FirstFace
        {
            public byte[] Rgba;
            public int Width;
            public int Height;
        }

        private static readonly Dictionary<int, FirstFace> msOFirstFaces = new Dictionary<int, FirstFace>();
        private static List<UWTexture> msOFirstGenheads;
        private static bool msbFirstGenheadsTried;

        // A mountainman's face (piIndex: GENHEAD.GR, FaceIndex his): the first game's own picture there; in the second
        // game the first game's, doubled to the second game's face size (half: about the first game's size, as the party
        // panel shows faces). Null when the first game's files cannot be read.
        public static Texture2D Face(DataImport pOData, bool pbSecondGame, bool pbHalf, int piIndex = FaceIndex)
        {
            if (!pbSecondGame)
                return CoopPortraits.Picture(pOData, false, CoopPortraits.SetGeneric, (byte)piIndex, pbHalf);

            FirstFace lOFace = fReadFirstFace(piIndex);

            if (lOFace == null)
                return null;

            int liScale = pbHalf ? 1 : 2;
            int liWidth = pbHalf ? SecondFaceWidth / 2 : SecondFaceWidth;
            int liHeight = pbHalf ? SecondFaceHeight / 2 : SecondFaceHeight;
            int liFromWidth = lOFace.Width * liScale;
            int liFromHeight = lOFace.Height * liScale;
            int liLeft = (liFromWidth - liWidth) / 2;
            int liBottom = (liFromHeight - liHeight) / 2;
            byte[] lyRgba = new byte[liWidth * liHeight * UWUploadPixels.BytesPerPixel];

            // Scaled whole, then cut or stretched at the edges to the second game's frame (the edge rows repeat).
            for (int liY = 0; liY < liHeight; liY++)
            {
                int liSourceY = Mathf.Clamp((liY + liBottom) / liScale, 0, lOFace.Height - 1);

                for (int liX = 0; liX < liWidth; liX++)
                {
                    int liSourceX = Mathf.Clamp((liX + liLeft) / liScale, 0, lOFace.Width - 1);

                    Array.Copy(lOFace.Rgba, ((liSourceY * lOFace.Width) + liSourceX) * UWUploadPixels.BytesPerPixel,
                        lyRgba, ((liY * liWidth) + liX) * UWUploadPixels.BytesPerPixel, UWUploadPixels.BytesPerPixel);
                }
            }

            return UWTextureFactory.Upload(lyRgba, liWidth, liHeight, FilterMode.Point, TextureWrapMode.Clamp,
                "Coop mountain folk face " + piIndex + (pbHalf ? " half" : string.Empty));
        }

        // The face can be read from the first game's files (for the second game's portrait grid).
        public static bool HasFirstGameFace(int piIndex)
        {
            return fReadFirstFace(piIndex) != null;
        }

        private static FirstFace fReadFirstFace(int piIndex)
        {
            if (msOFirstFaces.TryGetValue(piIndex, out FirstFace lOKnown))
                return lOKnown;

            if (!msbFirstGenheadsTried)
            {
                msbFirstGenheadsTried = true;

                string lsData = FirstGameDataPath();
                UWPalettes lOPalettes = fFirstPalettes();
                string lsFile = lsData != null ? Path.Combine(lsData, "GENHEAD.GR") : null;

                if (lsFile != null && lOPalettes != null && File.Exists(lsFile))
                {
                    try
                    {
                        msOFirstGenheads = UWTextures.ReadImageFile(File.ReadAllBytes(lsFile), "GENHEAD.GR", lOPalettes, 0, UWTexture.TextureTypes.GENHEAD);
                    }
                    catch (Exception lOProblem)
                    {
                        Debug.LogWarning("[Coop] mountain folk: the first game's faces could not be read: " + lOProblem.Message);
                    }
                }
            }

            UWTexture lOPicture = msOFirstGenheads != null && piIndex >= 0 && piIndex < msOFirstGenheads.Count ? msOFirstGenheads[piIndex] : null;
            FirstFace lOFace = null;

            if (lOPicture != null && lOPicture.Width > 0 && lOPicture.Height > 0 && lOPicture.PaletteIndices != null)
            {
                lOFace = new FirstFace
                {
                    Rgba = UWUploadPixels.FromTextureWhole(lOPicture, UWColourVision.Filter, false),
                    Width = lOPicture.Width,
                    Height = lOPicture.Height
                };
            }

            msOFirstFaces[piIndex] = lOFace;

            return lOFace;
        }
    }
}
