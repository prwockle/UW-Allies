using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UWDataImport;
using UWDataImport.UWData;

namespace UWCoop
{
    // How a player wants the other to see them: a creature's pictures, its colours and its size (chosen in
    // CoopLookScreen, kept per character, sent to the other machine).
    //
    // The colours are the figure's own parts - skin, hair, armour and so on - each with a hue, a saturation and a brightness
    // (CoopColours, per user 2026-12-10; before that four fields turned towards flat colours, as DFU Allies has it).
    public sealed class CoopLook
    {
        public const byte SizeShort = 0;
        public const byte SizeAverage = 1;
        public const byte SizeTall = 2;
        public static readonly string[] SizeNames = { "Short", "Average", "Tall" };

        // The figure's size and with it the view's height (CoopEye). A tenth either way until 2026-12-08, when the user
        // found that the size "doesn't change your height at all" (the view did not follow it then, and the figure's
        // tenth was hard to see): now 15 %.
        public static float SizeFactor(byte pySize)
        {
            return pySize == SizeShort ? 0.85f : pySize == SizeTall ? 1.15f : 1f;
        }

        // 0: the usual figure (UsualFigure: the game's man or woman, the mountain folk's mountainman); else a creature's
        // object id, OtherGame set for the other game's creature (CoopOtherGame, 2026-12-08).
        public ushort ObjectId;

        public const ushort OtherGame = 0x100;

        public static bool IsOtherGame(int piObjectId)
        {
            return (piObjectId & OtherGame) != 0;
        }
        public readonly CoopPartColour[] Colours = fDrawn();

        private static CoopPartColour[] fDrawn()
        {
            CoopPartColour[] lOColours = new CoopPartColour[CoopColours.Parts];

            for (int liPart = 0; liPart < lOColours.Length; liPart++)
                lOColours[liPart] = CoopPartColour.AsDrawn;

            return lOColours;
        }
        public byte Size = SizeAverage;

        // The portrait (CoopPortraitGrid, 2026-12-08): which face file (CoopPortraits.Set..., SetNone: the body's own
        // face) and which picture in it.
        public byte PortraitSet;
        public byte PortraitIndex;

        // 0 human; 1 mountain folk; 2 goblin; 3 Trilkhai (the character creation's race, 2026-12-08; CoopRaces).
        public byte Race;

        public const byte RaceHuman = 0;
        public const byte RaceMountainFolk = 1;
        public const byte RaceGoblin = 2;
        public const byte RaceTrilkhai = 3;

        // The paperdoll's body (CoopBodies, 2026-12-08): CoopBodies.Usual, a BODIES.GR picture + 1, or CoopBodies.Figure.
        public byte Body;

        // A record kept before the portrait (the file's older lines) is this long; it reads as the body's face. The sixteen
        // bytes after the figure were the four colour fields until 2026-12-10: written empty, not read.
        private const int BytesBeforePortrait = 2 + 16 + 1;

        // ... and one kept before the body (2026-12-08) three bytes longer: it reads as the usual body.
        private const int BytesBeforeBody = BytesBeforePortrait + 3;

        // ... and one kept before the parts' colours: as drawn.
        private const int BytesBeforeColours = BytesBeforeBody + 1;

        public const int Bytes = BytesBeforeColours + (CoopColours.Parts * 3);

        // The stand-in figures when nothing is chosen: the original has no picture of the player. First game: object
        // 0x7F "adventurer" (the game's own name for the player's object), a bearded man in chain mail, and 0x5D
        // "fighter", long hair and no beard. Second game (no picture for 0x7F there): 0x70, a man in a leather jerkin
        // like the one the character starts with, and 0x78, a woman in green with boots and a sword.
        public static int DefaultObjectId(bool pbSecondGame, bool pbFemale)
        {
            return pbSecondGame ? (pbFemale ? 0x78 : 0x70) : (pbFemale ? 0x5D : 0x7F);
        }

        // The usual figure of a race: the game's man or woman; the mountain folk the first game's mountainman (the other
        // game's in the second game); a goblin the first goblin of the choices (the running game's, else the other's), the
        // Trilkhai the second game's leopard man (the other game's in the first game).
        public static int UsualFigure(DataImport pOData, bool pbSecondGame, bool pbFemale, byte pyRace)
        {
            if (pyRace == RaceMountainFolk)
                return CoopMountainFolk.ObjectId | (pbSecondGame ? OtherGame : 0);

            if (pyRace == RaceGoblin || pyRace == RaceTrilkhai)
            {
                int liKey = (pbSecondGame ? 1 : 0) | (pyRace << 1);

                if (msRaceFigures.TryGetValue(liKey, out int liKept))
                    return liKept;

                List<Choice> lOChoices = Choices(pOData, pbSecondGame, pyRace);

                if (lOChoices.Count > 0)
                {
                    msRaceFigures[liKey] = lOChoices[0].ObjectId;

                    return lOChoices[0].ObjectId;
                }
            }

            return DefaultObjectId(pbSecondGame, pbFemale);
        }

        // The goblin's and the Trilkhai's first figure by game and race (found once; the first lookup that finds one).
        private static readonly Dictionary<int, int> msRaceFigures = new Dictionary<int, int>();

        // The names that make a creature a goblin and a Trilkhai ("Trilkhun" in the second game's object names).
        public static bool IsGoblinName(string psName)
        {
            return psName != null && psName.IndexOf("goblin", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool IsTrilkhaiName(string psName)
        {
            return psName != null && psName.IndexOf("trilkh", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // The figure a look is drawn as: the chosen one where it has pictures, else the race's usual one, else the
        // game's man or woman (the other game's files missing).
        public static int FigureOf(DataImport pOData, bool pbSecondGame, CoopLook pOLook, bool pbFemale)
        {
            // (The Trilkhai have no figure to choose.)
            if (pOLook != null && pOLook.ObjectId != 0 && pOLook.Race != RaceTrilkhai && HasWalkingPictures(pOData, pbSecondGame, pOLook.ObjectId))
                return pOLook.ObjectId;

            int liUsual = UsualFigure(pOData, pbSecondGame, pbFemale, pOLook != null ? pOLook.Race : RaceHuman);

            return HasWalkingPictures(pOData, pbSecondGame, liUsual) ? liUsual : DefaultObjectId(pbSecondGame, pbFemale);
        }

        public CoopLook Copy()
        {
            CoopLook lOCopy = new CoopLook { ObjectId = ObjectId, Size = Size, PortraitSet = PortraitSet, PortraitIndex = PortraitIndex, Race = Race,
                Body = Body };

            for (int liAt = 0; liAt < CoopColours.Parts; liAt++)
                lOCopy.Colours[liAt] = Colours[liAt];

            return lOCopy;
        }

        public bool Same(CoopLook pOOther)
        {
            if (pOOther == null || pOOther.ObjectId != ObjectId || pOOther.Size != Size || pOOther.PortraitSet != PortraitSet
                || pOOther.PortraitIndex != PortraitIndex || pOOther.Race != Race || pOOther.Body != Body)
                return false;

            for (int liAt = 0; liAt < CoopColours.Parts; liAt++)
            {
                if (!Colours[liAt].Same(pOOther.Colours[liAt]))
                    return false;
            }

            return true;
        }

        // Whether any part is not as drawn.
        public bool HasColours => !System.Array.TrueForAll(Colours, c => c.IsDrawn);

        // The colours as one word, empty where all are as drawn (the avatar's pictures are kept by it).
        public string ColourKey()
        {
            if (!HasColours)
                return string.Empty;

            StringBuilder lOText = new StringBuilder(CoopColours.Parts * 6);

            foreach (CoopPartColour lOColour in Colours)
                lOText.Append(lOColour.Hue.ToString("X2")).Append(lOColour.Saturation.ToString("X2")).Append(lOColour.Brightness.ToString("X2"));

            return lOText.ToString();
        }

        // ------------------------------------------------------------------ the wire and the file

        public byte[] Encode()
        {
            byte[] lyData = new byte[Bytes];

            Write(lyData, 0);

            return lyData;
        }

        public void Write(byte[] pyData, int piAt)
        {
            pyData[piAt] = (byte)ObjectId;
            pyData[piAt + 1] = (byte)(ObjectId >> 8);

            System.Array.Clear(pyData, piAt + 2, 16);

            for (int liPart = 0; liPart < CoopColours.Parts; liPart++)
            {
                int liOffset = piAt + BytesBeforeColours + (liPart * 3);

                pyData[liOffset] = Colours[liPart].Hue;
                pyData[liOffset + 1] = Colours[liPart].Saturation;
                pyData[liOffset + 2] = Colours[liPart].Brightness;
            }

            pyData[piAt + BytesBeforePortrait - 1] = Size;
            pyData[piAt + BytesBeforePortrait] = PortraitSet;
            pyData[piAt + BytesBeforePortrait + 1] = PortraitIndex;
            pyData[piAt + BytesBeforePortrait + 2] = Race;
            pyData[piAt + BytesBeforeBody] = Body;
        }

        public static CoopLook Read(byte[] pyData, int piAt)
        {
            if (pyData == null || piAt < 0 || pyData.Length < piAt + BytesBeforePortrait)
                return null;

            ushort luObjectId = (ushort)(pyData[piAt] | (pyData[piAt + 1] << 8));
            CoopLook lOLook = new CoopLook { ObjectId = (luObjectId & ~(OtherGame | 0xFF)) != 0 ? (ushort)0 : luObjectId };

            byte lySize = pyData[piAt + BytesBeforePortrait - 1];

            lOLook.Size = lySize > SizeTall ? SizeAverage : lySize;

            if (pyData.Length >= piAt + BytesBeforeBody)
            {
                lOLook.PortraitSet = pyData[piAt + BytesBeforePortrait] > CoopPortraits.SetLast ? CoopPortraits.SetNone : pyData[piAt + BytesBeforePortrait];
                lOLook.PortraitIndex = pyData[piAt + BytesBeforePortrait + 1];
                lOLook.Race = pyData[piAt + BytesBeforePortrait + 2] > RaceTrilkhai ? RaceHuman : pyData[piAt + BytesBeforePortrait + 2];
            }

            // (The mountain folk have no body of their own to choose: their paperdoll is their figure.)
            if (pyData.Length >= piAt + BytesBeforeColours && lOLook.Race != RaceMountainFolk)
                lOLook.Body = pyData[piAt + BytesBeforeBody] > CoopBodies.Last ? CoopBodies.Usual : pyData[piAt + BytesBeforeBody];

            if (pyData.Length >= piAt + Bytes)
            {
                for (int liPart = 0; liPart < CoopColours.Parts; liPart++)
                {
                    int liOffset = piAt + BytesBeforeColours + (liPart * 3);
                    CoopPartColour lOColour = new CoopPartColour { Hue = pyData[liOffset], Saturation = pyData[liOffset + 1], Brightness = pyData[liOffset + 2] };

                    if (lOColour.Hue <= CoopColours.HueSteps && lOColour.Saturation <= CoopColours.LevelSteps && lOColour.Brightness <= CoopColours.LevelSteps)
                        lOLook.Colours[liPart] = lOColour;
                }
            }

            return lOLook;
        }

        public string Describe()
        {
            StringBuilder lOText = new StringBuilder(ObjectId == 0 ? "the usual figure"
                : "object 0x" + (ObjectId & 0xFF).ToString("X2") + (IsOtherGame(ObjectId) ? " of the other game" : string.Empty));

            for (int liPart = 0; liPart < CoopColours.Parts; liPart++)
            {
                CoopPartColour lOColour = Colours[liPart];

                if (!lOColour.IsDrawn)
                    lOText.Append(", ").Append(CoopColours.PartName(liPart).ToLowerInvariant()).Append(' ')
                        .Append(lOColour.Hue == 0 ? "-" : ((lOColour.Hue - 1) * 360 / CoopColours.HueSteps).ToString())
                        .Append('/').Append(lOColour.Saturation - CoopPartColour.Drawn).Append('/').Append(lOColour.Brightness - CoopPartColour.Drawn);
            }

            lOText.Append(", ").Append(SizeNames[Size].ToLowerInvariant());

            if (PortraitSet != CoopPortraits.SetNone)
                lOText.Append(", portrait ").Append(CoopPortraits.SetName(PortraitSet)).Append(' ').Append(PortraitIndex);

            if (Race == RaceMountainFolk)
                lOText.Append(", mountain folk");
            else if (Race != RaceHuman)
                lOText.Append(", ").Append(CoopRaces.Name(Race).ToLowerInvariant());

            if (Body != CoopBodies.Usual)
                lOText.Append(", body ").Append(CoopBodies.Name(Body));

            return lOText.ToString();
        }

        // Kept per character in the user folder, one line each: the name, a tab, the bytes in hex.
        private const string FileName = "coop-looks.txt";

        public static CoopLook Load(string psCharacter)
        {
            string lsFile = UWUserFolder.Combine(FileName);

            if (string.IsNullOrEmpty(psCharacter) || string.IsNullOrEmpty(lsFile) || !File.Exists(lsFile))
                return new CoopLook();

            foreach (string lsLine in File.ReadAllLines(lsFile))
            {
                int liTab = lsLine.IndexOf('\t');

                if (liTab <= 0 || lsLine.Substring(0, liTab) != psCharacter)
                    continue;

                CoopLook lOLook = Read(fFromHex(lsLine.Substring(liTab + 1)), 0);

                return lOLook ?? new CoopLook();
            }

            return new CoopLook();
        }

        public static void Save(string psCharacter, CoopLook pOLook)
        {
            string lsFile = UWUserFolder.Combine(FileName);

            if (string.IsNullOrEmpty(psCharacter) || string.IsNullOrEmpty(lsFile) || pOLook == null)
                return;

            List<string> lOLines = new List<string>();

            if (File.Exists(lsFile))
            {
                foreach (string lsLine in File.ReadAllLines(lsFile))
                {
                    int liTab = lsLine.IndexOf('\t');

                    if (liTab > 0 && lsLine.Substring(0, liTab) != psCharacter)
                        lOLines.Add(lsLine);
                }
            }

            lOLines.Add(psCharacter.Replace('\t', ' ') + "\t" + fToHex(pOLook.Encode()));
            File.WriteAllLines(lsFile, lOLines.ToArray());
        }

        private static string fToHex(byte[] pyData)
        {
            StringBuilder lOText = new StringBuilder(pyData.Length * 2);

            foreach (byte lyByte in pyData)
                lOText.Append(lyByte.ToString("X2"));

            return lOText.ToString();
        }

        private static byte[] fFromHex(string psText)
        {
            if (string.IsNullOrEmpty(psText) || (psText.Length & 1) != 0)
                return null;

            byte[] lyData = new byte[psText.Length / 2];

            for (int liAt = 0; liAt < lyData.Length; liAt++)
            {
                if (!byte.TryParse(psText.Substring(liAt * 2, 2), System.Globalization.NumberStyles.HexNumber, null, out lyData[liAt]))
                    return null;
            }

            return lyData;
        }

        // ------------------------------------------------------------------ on the palette

        // An invisible player, as the game draws its ghosts: every colour of the figure goes to one of the game's own
        // see-through slots (UWTransparencyTables; the first game's 0xFB darkens what lies behind, 0xFC brightens it, the
        // second game's five from 0xF9 tint it). The light colours take the brightest table, the dark ones (the outline)
        // the darkest, so a pale shimmer with a dark edge shows where they stand. Which table is which is measured on
        // the data (TryGetBlend), not assumed. Null without the tables.
        public static byte[] Ghost(DataImport pOData, UWPalette pOPalette)
        {
            if (pOData == null || pOPalette == null || pOData.TransparencyTables == null || !pOData.TransparencyTables.IsLoaded)
                return null;

            int liBright = -1;
            int liDark = -1;
            int liBrightest = -1;
            int liDarkest = int.MaxValue;

            for (int liSlot = 0xF0; liSlot < 0x100; liSlot++)
            {
                if (!UWTransparencyTables.TryGetFadeTable(liSlot, out UWTransparencyTables.FadeTable leTable)
                    || !pOData.TransparencyTables.TryGetBlend(leTable, pOPalette, out UWColor32 lOBlend, out float _))
                    continue;

                // Neutral tables only: a tint toward red, green or blue would colour the ghost.
                int liSpread = Mathf.Max(lOBlend.R, Mathf.Max(lOBlend.G, lOBlend.B)) - Mathf.Min(lOBlend.R, Mathf.Min(lOBlend.G, lOBlend.B));
                int liLight = (lOBlend.R * 30 + lOBlend.G * 59 + lOBlend.B * 11) / 100;

                if (liSpread > 48)
                    continue;

                if (liLight > liBrightest)
                {
                    liBrightest = liLight;
                    liBright = liSlot;
                }

                if (liLight < liDarkest)
                {
                    liDarkest = liLight;
                    liDark = liSlot;
                }
            }

            if (liBright < 0)
                return null;

            if (liDark < 0)
                liDark = liBright;

            byte[] lyMap = new byte[256];

            for (int liSlot = 0; liSlot < 256; liSlot++)
            {
                lyMap[liSlot] = (byte)liSlot;

                if (!fIsColour(pOPalette, liSlot))
                    continue;

                int liLight = (pOPalette.Red[liSlot] * 30 + pOPalette.Green[liSlot] * 59 + pOPalette.Blue[liSlot] * 11) / 100;

                lyMap[liSlot] = (byte)(liLight < 40 ? liDark : liBright);
            }

            return lyMap;
        }

        // The palette's colour slot nearest a colour: the colours in the original view, and the mountain folk's port.
        public static byte NearestSlot(UWPalette pOPalette, Color pOColour)
        {
            return fNearest(pOPalette, pOColour, 1);
        }

        private static bool fIsColour(UWPalette pOPalette, int piSlot)
        {
            return piSlot > 0 && pOPalette.Alpha[piSlot] != 0 && !UWTransparencyTables.TryGetFadeTable(piSlot, out _);
        }

        private static byte fNearest(UWPalette pOPalette, Color pOColour, int piOwn)
        {
            int liRed = Mathf.RoundToInt(pOColour.r * 255f);
            int liGreen = Mathf.RoundToInt(pOColour.g * 255f);
            int liBlue = Mathf.RoundToInt(pOColour.b * 255f);
            int liBest = piOwn;
            int liBestDistance = int.MaxValue;

            // "Redmean": the eye's weighting of the three, so a hue is kept better than by plain distance.
            for (int liSlot = 1; liSlot < 256; liSlot++)
            {
                if (!fIsColour(pOPalette, liSlot))
                    continue;

                int liMean = (pOPalette.Red[liSlot] + liRed) / 2;
                int liR = pOPalette.Red[liSlot] - liRed;
                int liG = pOPalette.Green[liSlot] - liGreen;
                int liB = pOPalette.Blue[liSlot] - liBlue;
                int liDistance = (((512 + liMean) * liR * liR) >> 8) + (4 * liG * liG) + (((767 - liMean) * liB * liB) >> 8);

                if (liDistance < liBestDistance)
                {
                    liBestDistance = liDistance;
                    liBest = liSlot;
                }
            }

            return (byte)liBest;
        }

        // ------------------------------------------------------------------ what can be chosen

        public sealed class Choice
        {
            public ushort ObjectId;
            public string Name;

            // Of the race of its game's usual man or woman: a person.
            public bool Person;
        }

        // Every creature with pictures to stand and walk in from every side that the race may take, the running game's
        // first, then the other game's (CoopOtherGame). Per user 2026-12-08 ("See attached for examples of sprite options
        // & portrait options to hide from the human race in the 'Looks' menu. For Dwarf, only show the dwarf sprites and
        // portraits we've added"; the examples were the second game's creatures, rats to liches): a human takes the people
        // of both games (the race of each game's usual man and woman), the mountain folk the first game's mountainmen.
        public static List<Choice> Choices(DataImport pOData, bool pbSecondGame, byte pyRace)
        {
            List<Choice> lOList = new List<Choice>();
            Dictionary<string, int> lONameCount = new Dictionary<string, int>();

            if (pOData == null)
                return lOList;

            fAddChoices(lOList, lONameCount, pOData, pbSecondGame, false, pyRace);

            DataImport lOOther = CoopOtherGame.Data;

            if (lOOther != null)
                fAddChoices(lOList, lONameCount, lOOther, !pbSecondGame, true, pyRace);

            return lOList;
        }

        // What the race would not take (the creatures hidden from it), for the log.
        public static List<string> Hidden(DataImport pOData, bool pbSecondGame, byte pyRace)
        {
            List<string> lONames = new List<string>();

            foreach (Choice lOChoice in Choices(pOData, pbSecondGame, RaceAny))
            {
                if (!fTakes(pyRace, lOChoice.Person, IsOtherGame(lOChoice.ObjectId) ? !pbSecondGame : pbSecondGame, lOChoice.ObjectId & 0xFF, lOChoice.Name))
                    lONames.Add(lOChoice.Name);
            }

            return lONames;
        }

        // Every creature, whatever the race (Hidden).
        private const byte RaceAny = 0xFF;

        private static void fAddChoices(List<Choice> pOList, Dictionary<string, int> pONameCount, DataImport pOData, bool pbSecondGame, bool pbOther,
            byte pyRace)
        {
            // The races of the usual man and woman (the first game's adventurer has a race of its own).
            int liManRace = fRace(pOData, DefaultObjectId(pbSecondGame, false));
            int liWomanRace = fRace(pOData, DefaultObjectId(pbSecondGame, true));

            for (int liId = UWCritterAnimations.NpcFirstObjectId; liId < UWCritterAnimations.NpcFirstObjectId + 0x40; liId++)
            {
                if (!fHasWalkingPictures(pOData, pbSecondGame, liId))
                    continue;

                int liRace = fRace(pOData, liId);
                bool lbPerson = liRace >= 0 && (liRace == liManRace || liRace == liWomanRace);
                string lsName = UWText.ObjectName(pOData, liId);

                if (pyRace != RaceAny && !fTakes(pyRace, lbPerson, pbSecondGame, liId, lsName))
                    continue;

                if (string.IsNullOrEmpty(lsName))
                    continue;

                lsName = char.ToUpperInvariant(lsName[0]) + lsName.Substring(1);

                // The same name twice is another kind in other colours (two goblins, two rats, the other game's
                // fighters): numbered.
                pONameCount.TryGetValue(lsName, out int liSeen);
                pONameCount[lsName] = liSeen + 1;

                pOList.Add(new Choice
                {
                    ObjectId = (ushort)(pbOther ? liId | OtherGame : liId),
                    Name = liSeen > 0 ? lsName + " " + (liSeen + 1) : lsName,
                    Person = lbPerson
                });
            }
        }

        // Whether a race takes a creature of a game: the mountain folk the first game's mountainmen only, a goblin the goblins,
        // a Trilkhai the Trilkhai, a human the people but the mountainmen.
        private static bool fTakes(byte pyRace, bool pbPerson, bool pbSecondGame, int piId, string psName)
        {
            bool lbMountainman = !pbSecondGame && System.Array.IndexOf(CoopMountainFolk.ObjectIds, piId) >= 0;

            if (pyRace == RaceGoblin)
                return IsGoblinName(psName);

            if (pyRace == RaceTrilkhai)
                return IsTrilkhaiName(psName);

            return pyRace == RaceMountainFolk ? lbMountainman : pbPerson && !lbMountainman;
        }

        public static bool HasWalkingPictures(DataImport pOData, bool pbSecondGame, int piObjectId)
        {
            if (IsOtherGame(piObjectId))
                return fHasWalkingPictures(CoopOtherGame.Data, !pbSecondGame, piObjectId & 0xFF);

            return fHasWalkingPictures(pOData, pbSecondGame, piObjectId);
        }

        private static bool fHasWalkingPictures(DataImport pOData, bool pbSecondGame, int piObjectId)
        {
            if (pOData == null)
                return false;

            if (pbSecondGame)
            {
                UWCritterArtUw2 lOArt = pOData.GameData != null ? pOData.GameData.CritterArtUw2 : null;

                if (lOArt == null || !lOArt.IsLoaded)
                    return false;

                int liMap = lOArt.MapOf(piObjectId - UWCritterAnimations.NpcFirstObjectId);

                return liMap != UWCritterArtUw2.NoMap && lOArt.SequenceLength(liMap, 1) > 0 && lOArt.SequenceLength(liMap, 0) > 0;
            }

            if (pOData.CritterAnimations == null || !pOData.CritterAnimations.IsLoaded)
                return false;

            int liAnimation = pOData.CritterAnimations.GetAnimationForObject(piObjectId);

            // Page 1 holds the eight sides standing and walking; the void creatures have none.
            UWCritterAnimations.Page lOPage = liAnimation >= 0 ? pOData.CritterAnimations.GetPage(liAnimation, 1) : null;

            return lOPage != null && lOPage.Frames != null && lOPage.Frames.Length > 0;
        }

        private static int fRace(DataImport pOData, int piObjectId)
        {
            return pOData.ObjectClassProperties != null && pOData.ObjectClassProperties.TryGetCritter(piObjectId, out UWObjectClassProperties.Critter lORow)
                ? lORow.Race : -1;
        }
    }
}
