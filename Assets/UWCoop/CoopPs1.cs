using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnderworldRevisited;
using UnityEngine;

namespace UWCoop
{
    // THE JAPANESE PLAYSTATION DISC (per user 2026-12-08: "extract the portrait art, paperdoll art, and music from the PS1
    // version of Ultima Underworld (only released in Japan) for use in UWCoop. Like DFUCoop, on install, the game can look
    // for the presence of the PS1 ISO as a requirement to hook the content into UWCoop", and the disc images put into
    // UWCoop\ps1). The user's own disc is read where it lies - nothing of it is copied into the project or shipped; without
    // it nothing of the PlayStation's is offered.
    //
    // WHERE THE DISC IS: -coop-ps1 PATH (a .cue, .bin or .iso, or a folder holding one, searched two levels down), else
    // the PS1 folder of the user folder. Track 1 of a dump (MODE2/2352 as the Redump project keeps it, MODE1/2352 or a plain
    // 2048-byte ISO) is read as ISO 9660; a .chd image is not (it needs MAME's decompression).
    //
    // WHAT IT HOLDS (as read from SLPS-00742): /DATA/AVATAR is one archive of 231 entries, a table of 32-bit offsets at its
    // start. The pictures are Sony TIM files (8 bits a pixel with a 256-colour palette of 15-bit colours, a palette to a
    // picture):
    //   33-42     the ten faces the character creation offers (five men, five women), 34x34
    //   138-229   the faces of the people and creatures, 34x34 - the same size as the first game's GENHEAD faces
    //   52-61     the ten paperdoll bodies (five men, five women), 36x69 - the size of both PC games' bodies
    //   50, 51    the armour's pieces; 48 the creation's sheet; the rest textures and screens
    // The music: entry 0 is a VAB (the instruments), 1 its samples, 2 a bank of 40 sequences (25 tiny ones are the sound
    // effects) - see CoopPs1Music.
    public static class CoopPs1
    {
        public const int FaceWidth = 34;
        public const int FaceHeight = 34;

        // A face's number is its place in this list: the creation's ten first, then the entries 138-229.
        public const int FaceCount = 102;
        public const int BodyCount = 10;

        private const int FirstCreationEntry = 33;
        private const int CreationFaces = 10;
        private const int FirstFaceEntry = 138;
        private const int FirstBodyEntry = 52;

        // Faces by who may wear them (the entry numbers as listed above; seen by eye on the contact sheets, 2026-12-08):
        // the people - the creation's, the old men and hooded priests, the young - the mountain folk (helmets with horns,
        // the long beards), the goblins. The rest (ghouls, gargoyles, lizardmen, trolls, the golem, the door, the ghost, the
        // wisp) are nobody's to play.
        private static readonly int[] HumanEntries =
        {
            33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 138, 149, 150, 155, 156, 159, 160, 163, 167, 171, 172, 174, 175, 176, 177, 178, 179, 180, 181,
            183, 184, 185, 186, 187, 189, 190, 191, 192, 193, 194, 195, 196, 197, 198, 199, 201, 202, 204, 205, 208, 209, 215, 225
        };
        private static readonly int[] MountainEntries = { 139, 140, 148, 157, 168, 169, 170, 203, 206, 220, 222 };
        private static readonly int[] GoblinEntries = { 146, 147, 166, 216, 217 }; // (212 is the winged imp)

        public sealed class Image
        {
            public int Width;
            public int Height;
            public byte[] Rgba; // rows top down
        }

        private static bool mbTried;
        private static string msFile;
        private static FileStream mOStream;
        private static int miSectorSize;
        private static int miDataOffset;
        private static string msProblem;
        private static byte[] myArchive;
        private static int[] miEntries;
        private static readonly Dictionary<int, Image> mOFaces = new Dictionary<int, Image>();
        private static readonly Dictionary<int, Image> mOBodies = new Dictionary<int, Image>();

        // Set from -coop-ps1.
        public static string Path;

        // The disc's data file, null where none is found; asked once.
        public static bool Available
        {
            get
            {
                fLoad();

                return myArchive != null;
            }
        }

        public static string Problem => msProblem;

        // The archive's bytes (null without the disc).
        public static byte[] Archive
        {
            get
            {
                fLoad();

                return myArchive;
            }
        }

        // An entry's place in the archive: its first byte and its size (the next entry's start minus its own).
        public static bool Entry(int piEntry, out int piAt, out int piSize)
        {
            piAt = piSize = 0;
            fLoad();

            if (myArchive == null || miEntries == null || piEntry < 0 || piEntry >= miEntries.Length - 1)
                return false;

            piAt = miEntries[piEntry];
            piSize = miEntries[piEntry + 1] - miEntries[piEntry];

            return piSize > 0;
        }

        public static int EntryCount
        {
            get
            {
                fLoad();

                return miEntries != null ? miEntries.Length - 1 : 0;
            }
        }

        // ------------------------------------------------------------------ faces

        // The faces a race may have (their numbers, the order of the lists above), nothing without the disc.
        public static int[] FacesOf(byte pyRace)
        {
            if (!Available)
                return new int[0];

            return FaceNumbersOf(pyRace);
        }

        // The same without asking the disc (the PSX Content Injector's pictures are numbered as these are).
        public static int[] FaceNumbersOf(byte pyRace)
        {
            int[] liEntries = pyRace == CoopLook.RaceMountainFolk ? MountainEntries : pyRace == CoopLook.RaceGoblin ? GoblinEntries
                : pyRace == CoopLook.RaceTrilkhai ? new int[0] : HumanEntries;
            int[] liFaces = new int[liEntries.Length];

            for (int liAt = 0; liAt < liEntries.Length; liAt++)
                liFaces[liAt] = FaceOfEntry(liEntries[liAt]);

            return liFaces;
        }

        public static int FaceOfEntry(int piEntry)
        {
            return piEntry < FirstFaceEntry ? piEntry - FirstCreationEntry : piEntry - FirstFaceEntry + CreationFaces;
        }

        private static int fEntryOfFace(int piFace)
        {
            return piFace < CreationFaces ? piFace + FirstCreationEntry : piFace - CreationFaces + FirstFaceEntry;
        }

        // A face (0 to FaceCount - 1), opaque, null without the disc.
        public static Image Face(int piFace)
        {
            if (piFace < 0 || piFace >= FaceCount || !Available)
                return null;

            if (mOFaces.TryGetValue(piFace, out Image lOFace))
                return lOFace;

            lOFace = fTim(fEntryOfFace(piFace), false);
            mOFaces[piFace] = lOFace;

            return lOFace;
        }

        // A paperdoll body (0 to BodyCount - 1: the five men, the five women), its background clear.
        public static Image Body(int piBody)
        {
            if (piBody < 0 || piBody >= BodyCount || !Available)
                return null;

            if (mOBodies.TryGetValue(piBody, out Image lOBody))
                return lOBody;

            lOBody = fTim(FirstBodyEntry + piBody, true);
            mOBodies[piBody] = lOBody;

            return lOBody;
        }

        // A TIM of an entry as 8-bit-with-palette or 16-bit pixels; pbClear: the colour 0x0000 is the background.
        public static Image Tim(int piEntry, bool pbClear)
        {
            return fTim(piEntry, pbClear);
        }

        private static Image fTim(int piEntry, bool pbClear)
        {
            if (!Entry(piEntry, out int liAt, out int liSize))
                return null;

            try
            {
                return fDecodeTim(myArchive, liAt, liAt + liSize, pbClear);
            }
            catch (Exception lOProblem)
            {
                Debug.LogWarning("[Coop] the PlayStation disc's picture " + piEntry + " could not be read: " + lOProblem.Message);

                return null;
            }
        }

        private static ushort fU16(byte[] pyData, int piAt)
        {
            return (ushort)(pyData[piAt] | (pyData[piAt + 1] << 8));
        }

        private static int fI32(byte[] pyData, int piAt)
        {
            return pyData[piAt] | (pyData[piAt + 1] << 8) | (pyData[piAt + 2] << 16) | (pyData[piAt + 3] << 24);
        }

        private static void fColour(ushort puColour, bool pbClear, byte[] pyRgba, int piAt)
        {
            int liR = (puColour & 31) << 3;
            int liG = ((puColour >> 5) & 31) << 3;
            int liB = ((puColour >> 10) & 31) << 3;

            pyRgba[piAt] = (byte)(liR | (liR >> 5));
            pyRgba[piAt + 1] = (byte)(liG | (liG >> 5));
            pyRgba[piAt + 2] = (byte)(liB | (liB >> 5));
            pyRgba[piAt + 3] = (byte)(pbClear && puColour == 0 ? 0 : 255);
        }

        // Sony's TIM: 0x10, flags (the low three bits the depth: 0 four bits, 1 eight, 2 sixteen, 3 twenty-four; bit 3 a
        // palette), the palette block (length, x, y, width, height, colours), the pixel block (the same).
        private static Image fDecodeTim(byte[] pyData, int piAt, int piEnd, bool pbClear)
        {
            if (piAt + 12 > piEnd || fI32(pyData, piAt) != 0x10)
                return null;

            int liFlags = fI32(pyData, piAt + 4);
            int liMode = liFlags & 7;
            bool lbPalette = (liFlags & 8) != 0;
            int liAtBlock = piAt + 8;
            ushort[] luPalette = null;

            if (liMode > 3)
                return null;

            if (lbPalette)
            {
                int liLength = fI32(pyData, liAtBlock);
                int liColours = (liLength - 12) / 2;

                luPalette = new ushort[Math.Max(0, liColours)];

                for (int liColour = 0; liColour < liColours; liColour++)
                    luPalette[liColour] = fU16(pyData, liAtBlock + 12 + (liColour * 2));

                liAtBlock += liLength;
            }

            int liPixelLength = fI32(pyData, liAtBlock);
            int liWords = fU16(pyData, liAtBlock + 8);
            int liHeight = fU16(pyData, liAtBlock + 10);
            int liData = liAtBlock + 12;
            int liWidth = liMode == 0 ? liWords * 4 : liMode == 1 ? liWords * 2 : liMode == 2 ? liWords : (liWords * 2) / 3;

            if (liWidth <= 0 || liHeight <= 0 || liAtBlock + liPixelLength > piEnd)
                return null;

            Image lOImage = new Image { Width = liWidth, Height = liHeight, Rgba = new byte[liWidth * liHeight * 4] };

            for (int liY = 0; liY < liHeight; liY++)
            {
                for (int liX = 0; liX < liWidth; liX++)
                {
                    int liTo = ((liY * liWidth) + liX) * 4;
                    ushort luColour;

                    if (liMode == 0)
                    {
                        byte lyByte = pyData[liData + (liY * (liWidth / 2)) + (liX / 2)];
                        int liIndex = (liX & 1) != 0 ? lyByte >> 4 : lyByte & 15;

                        luColour = luPalette != null && liIndex < luPalette.Length ? luPalette[liIndex] : (ushort)0;
                    }
                    else if (liMode == 1)
                    {
                        int liIndex = pyData[liData + (liY * liWidth) + liX];

                        luColour = luPalette != null && liIndex < luPalette.Length ? luPalette[liIndex] : (ushort)0;
                    }
                    else if (liMode == 2)
                    {
                        luColour = fU16(pyData, liData + (((liY * liWidth) + liX) * 2));
                    }
                    else
                    {
                        int liFrom = liData + (((liY * liWidth) + liX) * 3);

                        lOImage.Rgba[liTo] = pyData[liFrom];
                        lOImage.Rgba[liTo + 1] = pyData[liFrom + 1];
                        lOImage.Rgba[liTo + 2] = pyData[liFrom + 2];
                        lOImage.Rgba[liTo + 3] = 255;

                        continue;
                    }

                    fColour(luColour, pbClear, lOImage.Rgba, liTo);
                }
            }

            return lOImage;
        }

        // ------------------------------------------------------------------ the CD's audio tracks

        // An audio track of the disc: CD audio (16-bit stereo, 44100 Hz) in Source from Offset for Length bytes.
        public sealed class AudioTrack
        {
            public int Number;
            public string Source;
            public long Offset;
            public long Length;
        }

        private sealed class CueTrack
        {
            public int Number;
            public bool Audio;
            public string Source;
            public long Index0 = -1;
            public long Index1 = -1;
        }

        // The audio tracks as the .cue beside the data track lists them: where the sound begins (INDEX 01, after the pause) and where
        // the track ends. The files are the cue's own names taken from the data track's folder only. Empty without a cue.
        public static List<AudioTrack> AudioTracks()
        {
            List<AudioTrack> lOTracks = new List<AudioTrack>();

            fLoad();

            if (msFile == null || myArchive == null)
                return lOTracks;

            try
            {
                string lsFolder = System.IO.Path.GetDirectoryName(msFile) ?? string.Empty;
                string lsName = System.IO.Path.GetFileName(msFile);
                string[] lsCueLines = null;

                foreach (string lsCue in Directory.GetFiles(lsFolder, "*.cue"))
                {
                    string[] lsLines = File.ReadAllLines(lsCue);

                    foreach (string lsLine in lsLines)
                    {
                        if (lsLine.IndexOf(lsName, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            lsCueLines = lsLines;

                            break;
                        }
                    }

                    if (lsCueLines != null)
                        break;
                }

                if (lsCueLines == null)
                    return lOTracks;

                List<CueTrack> lOCue = new List<CueTrack>();
                string lsSource = null;

                foreach (string lsLine in lsCueLines)
                {
                    string lsTrimmed = lsLine.Trim();

                    if (lsTrimmed.StartsWith("FILE", StringComparison.OrdinalIgnoreCase))
                    {
                        int liFrom = lsTrimmed.IndexOf('"');
                        int liTo = lsTrimmed.LastIndexOf('"');

                        lsSource = liFrom >= 0 && liTo > liFrom
                            ? System.IO.Path.Combine(lsFolder, System.IO.Path.GetFileName(lsTrimmed.Substring(liFrom + 1, liTo - liFrom - 1))) : null;
                    }
                    else if (lsTrimmed.StartsWith("TRACK", StringComparison.OrdinalIgnoreCase))
                    {
                        string[] lsParts = lsTrimmed.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

                        if (lsParts.Length >= 3 && int.TryParse(lsParts[1], out int liNumber))
                            lOCue.Add(new CueTrack { Number = liNumber, Audio = lsParts[2].Equals("AUDIO", StringComparison.OrdinalIgnoreCase), Source = lsSource });
                    }
                    else if (lsTrimmed.StartsWith("INDEX", StringComparison.OrdinalIgnoreCase) && lOCue.Count > 0)
                    {
                        string[] lsParts = lsTrimmed.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

                        if (lsParts.Length < 3 || !int.TryParse(lsParts[1], out int liIndex))
                            continue;

                        string[] lsTime = lsParts[2].Split(':');

                        if (lsTime.Length != 3 || !int.TryParse(lsTime[0], out int liMinutes) || !int.TryParse(lsTime[1], out int liSeconds) || !int.TryParse(lsTime[2], out int liFrames))
                            continue;

                        long liSector = (((liMinutes * 60L) + liSeconds) * 75L) + liFrames;

                        if (liIndex == 0)
                            lOCue[lOCue.Count - 1].Index0 = liSector;
                        else if (liIndex == 1)
                            lOCue[lOCue.Count - 1].Index1 = liSector;
                    }
                }

                for (int liAt = 0; liAt < lOCue.Count; liAt++)
                {
                    CueTrack lOTrack = lOCue[liAt];

                    if (!lOTrack.Audio || lOTrack.Index1 < 0 || lOTrack.Source == null || !File.Exists(lOTrack.Source))
                        continue;

                    long liEnd = new FileInfo(lOTrack.Source).Length / 2352;

                    if (liAt + 1 < lOCue.Count && lOCue[liAt + 1].Source == lOTrack.Source)
                        liEnd = lOCue[liAt + 1].Index0 >= 0 ? lOCue[liAt + 1].Index0 : lOCue[liAt + 1].Index1;

                    if (liEnd <= lOTrack.Index1)
                        continue;

                    lOTracks.Add(new AudioTrack
                    {
                        Number = lOTrack.Number,
                        Source = lOTrack.Source,
                        Offset = lOTrack.Index1 * 2352,
                        Length = (liEnd - lOTrack.Index1) * 2352
                    });
                }
            }
            catch (Exception lOProblem)
            {
                Debug.LogWarning("[Coop] the PlayStation disc's audio tracks could not be listed: " + lOProblem.Message);
            }

            return lOTracks;
        }

        // ------------------------------------------------------------------ the disc

        private static string fFind()
        {
            string lsWhere = Path;

            if (string.IsNullOrEmpty(lsWhere))
                lsWhere = UWUserFolder.Combine("PS1");

            if (string.IsNullOrEmpty(lsWhere))
                return null;

            if (File.Exists(lsWhere))
                return fFromFile(lsWhere);

            if (!Directory.Exists(lsWhere))
                return null;

            // A .cue first (its first FILE is track 1), then an .iso, then the largest .bin (track 1 is the data).
            foreach (string lsCue in fFiles(lsWhere, "*.cue"))
            {
                string lsTrack = fFromFile(lsCue);

                if (lsTrack != null)
                    return lsTrack;
            }

            foreach (string lsIso in fFiles(lsWhere, "*.iso"))
                return lsIso;

            string lsBest = null;
            long liBest = 0;

            foreach (string lsBin in fFiles(lsWhere, "*.bin"))
            {
                long liLength = new FileInfo(lsBin).Length;

                if (liLength > liBest)
                {
                    liBest = liLength;
                    lsBest = lsBin;
                }
            }

            return lsBest;
        }

        private static List<string> fFiles(string psFolder, string psPattern)
        {
            List<string> lOFiles = new List<string>();

            try
            {
                lOFiles.AddRange(Directory.GetFiles(psFolder, psPattern, SearchOption.TopDirectoryOnly));

                foreach (string lsSub in Directory.GetDirectories(psFolder))
                {
                    lOFiles.AddRange(Directory.GetFiles(lsSub, psPattern, SearchOption.TopDirectoryOnly));

                    foreach (string lsSubSub in Directory.GetDirectories(lsSub))
                        lOFiles.AddRange(Directory.GetFiles(lsSubSub, psPattern, SearchOption.TopDirectoryOnly));
                }
            }
            catch (Exception)
            {
            }

            return lOFiles;
        }

        // A file named: a .cue gives its first track's file, a .bin or .iso is taken as it is.
        private static string fFromFile(string psFile)
        {
            if (!psFile.EndsWith(".cue", StringComparison.OrdinalIgnoreCase))
                return psFile;

            try
            {
                foreach (string lsLine in File.ReadAllLines(psFile))
                {
                    string lsTrimmed = lsLine.Trim();

                    if (!lsTrimmed.StartsWith("FILE", StringComparison.OrdinalIgnoreCase))
                        continue;

                    int liFrom = lsTrimmed.IndexOf('"');
                    int liTo = lsTrimmed.LastIndexOf('"');

                    if (liFrom < 0 || liTo <= liFrom)
                        continue;

                    string lsTrack = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(psFile) ?? string.Empty, lsTrimmed.Substring(liFrom + 1, liTo - liFrom - 1));

                    return File.Exists(lsTrack) ? lsTrack : null;
                }
            }
            catch (Exception)
            {
            }

            return null;
        }

        private static void fLoad()
        {
            if (mbTried)
                return;

            mbTried = true;

            try
            {
                msFile = fFind();

                if (msFile == null)
                {
                    msProblem = "no disc image found (" + (string.IsNullOrEmpty(Path) ? "the PS1 folder of the user folder" : Path) + ")";
                    Debug.Log("[Coop] the PlayStation disc: " + msProblem);

                    return;
                }

                if (msFile.EndsWith(".chd", StringComparison.OrdinalIgnoreCase))
                {
                    msProblem = "a .chd image is not read; give the .cue and its tracks";

                    return;
                }

                mOStream = new FileStream(msFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

                if (!fLayout())
                {
                    msProblem = msFile + " is not an ISO 9660 image of a data track";
                    Debug.Log("[Coop] the PlayStation disc: " + msProblem);

                    return;
                }

                if (!fReadArchive())
                {
                    msProblem = "no /DATA/AVATAR in " + msFile;
                    Debug.Log("[Coop] the PlayStation disc: " + msProblem);

                    return;
                }

                Debug.Log("[Coop] the PlayStation disc: " + msFile + " (" + miSectorSize + " byte sectors), AVATAR " + myArchive.Length + " bytes, " + (miEntries.Length - 1)
                    + " entries");
            }
            catch (Exception lOProblem)
            {
                msProblem = lOProblem.Message;
                myArchive = null;
                Debug.LogWarning("[Coop] the PlayStation disc could not be read: " + lOProblem.Message);
            }
            finally
            {
                if (mOStream != null)
                {
                    mOStream.Dispose();
                    mOStream = null;
                }
            }
        }

        // The sector layout: where in a sector the 2048 bytes of a Form 1 sector begin, found by the ISO 9660 mark at sector 16.
        private static bool fLayout()
        {
            int[][] liTries = { new[] { 2352, 24 }, new[] { 2352, 16 }, new[] { 2048, 0 }, new[] { 2336, 8 } };
            byte[] lyMark = new byte[6];

            foreach (int[] liTry in liTries)
            {
                long liAt = ((long)16 * liTry[0]) + liTry[1];

                if (liAt + 6 > mOStream.Length)
                    continue;

                mOStream.Seek(liAt, SeekOrigin.Begin);
                mOStream.Read(lyMark, 0, 6);

                if (lyMark[0] == 1 && lyMark[1] == (byte)'C' && lyMark[2] == (byte)'D' && lyMark[3] == (byte)'0' && lyMark[4] == (byte)'0' && lyMark[5] == (byte)'1')
                {
                    miSectorSize = liTry[0];
                    miDataOffset = liTry[1];

                    return true;
                }
            }

            return false;
        }

        private static byte[] fSectors(int piLba, int piBytes)
        {
            byte[] lyData = new byte[piBytes];
            byte[] lySector = new byte[2048];

            for (int liDone = 0; liDone < piBytes; liDone += 2048)
            {
                mOStream.Seek(((long)(piLba + (liDone / 2048)) * miSectorSize) + miDataOffset, SeekOrigin.Begin);

                int liRead = 0;

                while (liRead < 2048)
                {
                    int liNow = mOStream.Read(lySector, liRead, 2048 - liRead);

                    if (liNow <= 0)
                        throw new EndOfStreamException("the image ends inside a file");

                    liRead += liNow;
                }

                Buffer.BlockCopy(lySector, 0, lyData, liDone, Math.Min(2048, piBytes - liDone));
            }

            return lyData;
        }

        // The extent of a path's file in ISO 9660 (names without their ;version, case ignored).
        private static bool fFindFile(string[] psPath, out int piLba, out int piSize)
        {
            piLba = piSize = 0;

            byte[] lyVolume = fSectors(16, 2048);
            int liLba = fI32(lyVolume, 156 + 2);
            int liSize = fI32(lyVolume, 156 + 10);

            for (int liPart = 0; liPart < psPath.Length; liPart++)
            {
                byte[] lyDirectory = fSectors(liLba, ((liSize + 2047) / 2048) * 2048);
                int liAt = 0;
                bool lbFound = false;

                while (liAt < lyDirectory.Length)
                {
                    int liLength = lyDirectory[liAt];

                    if (liLength == 0)
                    {
                        liAt = ((liAt / 2048) + 1) * 2048;

                        continue;
                    }

                    int liNameLength = lyDirectory[liAt + 32];
                    string lsName = Encoding.ASCII.GetString(lyDirectory, liAt + 33, liNameLength);
                    int liVersion = lsName.IndexOf(';');

                    if (liVersion >= 0)
                        lsName = lsName.Substring(0, liVersion);

                    if (lsName.EndsWith(".", StringComparison.Ordinal))
                        lsName = lsName.Substring(0, lsName.Length - 1);

                    if (string.Equals(lsName, psPath[liPart], StringComparison.OrdinalIgnoreCase))
                    {
                        liLba = fI32(lyDirectory, liAt + 2);
                        liSize = fI32(lyDirectory, liAt + 10);
                        lbFound = true;

                        break;
                    }

                    liAt += liLength;
                }

                if (!lbFound)
                    return false;
            }

            piLba = liLba;
            piSize = liSize;

            return true;
        }

        private static bool fReadArchive()
        {
            if (!fFindFile(new[] { "DATA", "AVATAR" }, out int liLba, out int liSize) || liSize < 4096)
                return false;

            byte[] lyData = fSectors(liLba, liSize);

            // The table of offsets at the start: it ends where they stop rising.
            int liFirst = fI32(lyData, 0);

            if (liFirst < 8 || liFirst > 65536 || (liFirst & 3) != 0)
                return false;

            List<int> lOEntries = new List<int>();
            int liPrevious = -1;

            for (int liAt = 0; liAt < liFirst; liAt += 4)
            {
                int liOffset = fI32(lyData, liAt);

                if (liOffset <= liPrevious || liOffset > liSize)
                    break;

                lOEntries.Add(liOffset);
                liPrevious = liOffset;
            }

            lOEntries.Add(liSize);
            miEntries = lOEntries.ToArray();
            myArchive = lyData;

            return miEntries.Length - 1 >= FirstFaceEntry + (FaceCount - CreationFaces);
        }
    }
}
