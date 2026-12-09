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
    //   (CoopOtherGame: its CRIT folder and GENHEAD.GR, beside the second game's in the same GOG installation): the
    //   figure's colours onto the nearest of the second game's palette, the face doubled (34x34 -> the second game's
    //   64x70). Their figures and faces are the first game's mountainmen only (CoopLook.Choices, CoopPortraits.All).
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

        // Both mountainmen of the first game (its own colours, and 0x56 in another palette): the mountain folk's figures.
        public static readonly int[] ObjectIds = { ObjectId, 0x56 };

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
    }
}
