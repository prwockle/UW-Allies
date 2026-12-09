using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace UWCoop
{
    // THE PSX CONTENT INJECTOR (per user 2026-12-09: "turn all of the PSX content hooking into a mod ... a 'PSX Content Injector' mod
    // that people can download separately to use with their disc image with or without UWCoop"). It turns the user's own Japanese
    // PlayStation disc into a MOD FOLDER of the port's mod system (Docs/MOD-TOOLS.md), on the user's own machine:
    //
    //   <Mods>/prwockle.psx-content-injector/
    //     mod.json            the mod's manifest (id, name, version, kind "psx-content", games uw1 and uw2)
    //     README.md           what it is and where its files come from
    //     injected.json       what was made (counts, the disc's file name - no path)
    //     Faces/000.png ...   the 102 faces, 34x34, in CoopPs1's order (the creation's ten first, then the people and creatures)
    //     Bodies/00.png ...   the ten paperdoll bodies, 36x69, the background clear
    //     Music/uw1/NN.wav    the first game's pieces as the disc arranges them (NN the game's piece number; s36, s39, cd2, cd3 the
    //                         disc's other pieces), with Music/uw1/pieces.json: which files stand for a piece (the three level
    //                         pieces share the whole pool, so the extras take their turns)
    //
    // NOTHING OF THE DISC IS IN THE MOD UNTIL THE USER RUNS THIS; the mod as published is this code and the manifest, so it can be
    // shared without the rights holders' data. The files are generated and stay on the user's machine. The mod folder is switched on
    // and off in the port's Mods window like any mod; the game reads the music from it (CoopModMusic, a hook in the audio mixer) and
    // UWCoop reads the faces and bodies (CoopPsx). One tool, two doors: Tools/PsxInject (a command line program) and UWCoop's
    // own start (-coop-ps1 PATH, -coop-ps1-music), which call this.
    //
    // ENGINE-FREE: this file, CoopPs1 (the disc's reader) and CoopPs1Music (the sequencer) compile without Unity, in the tool.
    public static class CoopPsxInjector
    {
        public const string ModId = "prwockle.psx-content-injector";
        public const string ModFolderName = ModId;
        public const string Version = "1.0.0";

        // The music's folder in the mod, by the game's mod id ("uw1": the disc is the first game's).
        public const string MusicGame = "uw1";

        public sealed class Report
        {
            public string Problem;
            public int Faces;
            public int Bodies;
            public int Pieces;
        }

        public static string MusicFolderOf(string psModFolder)
        {
            return Path.Combine(Path.Combine(psModFolder, "Music"), MusicGame);
        }

        // Whether the mod already holds the pictures (its first face and last body are there).
        public static bool HasPictures(string psModFolder)
        {
            return File.Exists(Path.Combine(Path.Combine(psModFolder, "Faces"), FaceFile(0))) && File.Exists(Path.Combine(Path.Combine(psModFolder, "Faces"), FaceFile(CoopPs1.FaceCount - 1)))
                && File.Exists(Path.Combine(Path.Combine(psModFolder, "Bodies"), BodyFile(CoopPs1.BodyCount - 1)));
        }

        // Whether the mod holds the music (the list of pieces is written once they are).
        public static bool HasMusic(string psModFolder)
        {
            return File.Exists(Path.Combine(MusicFolderOf(psModFolder), "pieces.json"));
        }

        public static string FaceFile(int piFace)
        {
            return piFace.ToString("000") + ".png";
        }

        public static string BodyFile(int piBody)
        {
            return piBody.ToString("00") + ".png";
        }

        // Makes what is asked for, blocking, and what is already there stays (nothing is made twice). psDisc: the image (a .cue, .bin
        // or .iso, or a folder holding one); null leaves CoopPs1's own search (its Path, else the PS1 folder of the user folder).
        public static Report Inject(string psDisc, string psModFolder, bool pbPictures, bool pbMusic, Action<string> pOLog)
        {
            Report lOReport = new Report();

            try
            {
                if (!string.IsNullOrEmpty(psDisc))
                    CoopPs1.Path = psDisc;

                if (!CoopPs1.Available)
                {
                    lOReport.Problem = CoopPs1.Problem ?? "the disc cannot be read";

                    return lOReport;
                }

                WriteManifest(psModFolder);

                if (pbPictures)
                    fPictures(psModFolder, lOReport, pOLog);

                if (pbMusic)
                {
                    string lsFolder = MusicFolderOf(psModFolder);

                    lOReport.Pieces = CoopPs1Music.Render(lsFolder, pOLog);
                    fWritePieces(lsFolder);
                }

                if (HasPictures(psModFolder))
                {
                    lOReport.Faces = CoopPs1.FaceCount;
                    lOReport.Bodies = CoopPs1.BodyCount;
                }

                fWriteText(Path.Combine(psModFolder, "injected.json"), "{\n  \"injector\": \"" + Version + "\",\n  \"faces\": " + lOReport.Faces + ",\n  \"bodies\": " + lOReport.Bodies
                    + ",\n  \"music\": " + (HasMusic(psModFolder) ? Directory.GetFiles(MusicFolderOf(psModFolder), "*.wav").Length : 0) + "\n}\n");
            }
            catch (Exception lOProblem)
            {
                lOReport.Problem = lOProblem.Message;
            }

            return lOReport;
        }

        // The mod's manifest and readme (what the mod is as published: no disc in it).
        public static void WriteManifest(string psModFolder)
        {
            Directory.CreateDirectory(psModFolder);
            fWriteText(Path.Combine(psModFolder, "mod.json"), fManifest());
            fWriteText(Path.Combine(psModFolder, "README.md"), fReadme());
        }

        private static void fPictures(string psModFolder, Report pOReport, Action<string> pOLog)
        {
            string lsFaces = Path.Combine(psModFolder, "Faces");
            string lsBodies = Path.Combine(psModFolder, "Bodies");

            Directory.CreateDirectory(lsFaces);
            Directory.CreateDirectory(lsBodies);

            int liMade = 0;

            for (int liFace = 0; liFace < CoopPs1.FaceCount; liFace++)
            {
                string lsFile = Path.Combine(lsFaces, FaceFile(liFace));

                if (File.Exists(lsFile))
                    continue;

                CoopPs1.Image lOImage = CoopPs1.Face(liFace);

                if (lOImage == null)
                    continue;

                WritePng(lsFile, lOImage.Width, lOImage.Height, lOImage.Rgba);
                liMade++;
            }

            for (int liBody = 0; liBody < CoopPs1.BodyCount; liBody++)
            {
                string lsFile = Path.Combine(lsBodies, BodyFile(liBody));

                if (File.Exists(lsFile))
                    continue;

                CoopPs1.Image lOImage = CoopPs1.Body(liBody);

                if (lOImage == null)
                    continue;

                WritePng(lsFile, lOImage.Width, lOImage.Height, lOImage.Rgba);
                liMade++;
            }

            if (pOLog != null)
                pOLog("pictures: " + liMade + " made now (" + CoopPs1.FaceCount + " faces and " + CoopPs1.BodyCount + " bodies in all)");
        }

        // Which files stand for which piece: the three level pieces share the whole pool of the disc's pieces (the port picks one at random
        // whenever a piece ends, so the extras and the CD's tracks take their turns), the others are the one file.
        private static void fWritePieces(string psFolder)
        {
            List<string> lOPool = new List<string>();
            Dictionary<string, string> lOSingle = new Dictionary<string, string>();

            foreach (string lsName in CoopPs1Music.Pieces)
            {
                string lsFile = lsName + ".wav";

                if (!fThere(psFolder, lsFile))
                    continue;

                if (Array.IndexOf(CoopPs1Music.LevelPieces, lsName) >= 0)
                    lOPool.Add(lsFile);
                else
                    lOSingle[lsName] = lsFile;
            }

            foreach (string lsName in CoopPs1Music.Extras)
            {
                if (fThere(psFolder, lsName + ".wav"))
                    lOPool.Add(lsName + ".wav");
            }

            try
            {
                string[] lsTracks = Directory.GetFiles(psFolder, "cd*.wav");

                Array.Sort(lsTracks, StringComparer.OrdinalIgnoreCase);

                foreach (string lsTrack in lsTracks)
                {
                    if (fThere(psFolder, Path.GetFileName(lsTrack)))
                        lOPool.Add(Path.GetFileName(lsTrack));
                }
            }
            catch (Exception)
            {
            }

            StringBuilder lOJson = new StringBuilder("{\n");
            bool lbFirst = true;

            if (lOPool.Count > 0)
            {
                foreach (string lsLevel in CoopPs1Music.LevelPieces)
                {
                    if (!lbFirst)
                        lOJson.Append(",\n");

                    lbFirst = false;
                    lOJson.Append("  \"").Append(lsLevel).Append("\": [").Append(fList(lOPool)).Append(']');
                }
            }

            foreach (KeyValuePair<string, string> lOPair in lOSingle)
            {
                if (!lbFirst)
                    lOJson.Append(",\n");

                lbFirst = false;
                lOJson.Append("  \"").Append(lOPair.Key).Append("\": [\"").Append(lOPair.Value).Append("\"]");
            }

            lOJson.Append("\n}\n");

            if (!lbFirst)
                fWriteText(Path.Combine(psFolder, "pieces.json"), lOJson.ToString());
        }

        private static string fList(List<string> pOFiles)
        {
            StringBuilder lOList = new StringBuilder();

            for (int liAt = 0; liAt < pOFiles.Count; liAt++)
            {
                if (liAt > 0)
                    lOList.Append(", ");

                lOList.Append('"').Append(pOFiles[liAt]).Append('"');
            }

            return lOList.ToString();
        }

        private static bool fThere(string psFolder, string psFile)
        {
            string lsPath = Path.Combine(psFolder, psFile);

            return File.Exists(lsPath) && new FileInfo(lsPath).Length > 1000;
        }

        private static string fManifest()
        {
            return "{\n"
                + "  \"id\": \"" + ModId + "\",\n"
                + "  \"name\": \"PSX Content Injector\",\n"
                + "  \"version\": \"" + Version + "\",\n"
                + "  \"author\": \"prwockle\",\n"
                + "  \"kind\": \"psx-content\",\n"
                + "  \"games\": [\"uw1\", \"uw2\"],\n"
                + "  \"description\": \"The faces, the bodies and the music of the Japanese PlayStation disc, made from your own disc image on your own machine "
                + "(the mod as published holds none of the disc: the injector writes these files). Music: the first game's pieces as the disc arranges them. "
                + "Faces and bodies: offered by UWCoop's character creation. Switch the mod off in the Mods window to go back to the PC game.\"\n"
                + "}\n";
        }

        private static string fReadme()
        {
            return "# PSX Content Injector\n\n"
                + "The faces, the paperdoll bodies and the music of the Japanese PlayStation disc of Ultima Underworld (SLPS-00742), for Underworld\n"
                + "Revisited - made from **your own disc image, on your own machine**. **This mod holds none of the disc as published**: the folders\n"
                + "below are empty until you run the injector, and what it writes is yours alone - do not share it.\n\n"
                + "## Use\n\n"
                + "1. Put this folder (`prwockle.psx-content-injector`) into the game's `Mods` folder (the user folder's `Mods`, or `UserData/Mods` beside\n"
                + "   `UR.exe` in a portable copy).\n"
                + "2. Run the injector once, from this folder, with your disc image (a `.cue`, `.bin` or `.iso`, or the folder holding it; a few seconds):\n\n"
                + "       Injector/psxinject --disc \"path/to/your/disc/folder\"\n\n"
                + "   It needs the .NET 10 runtime. UWCoop does the same by itself when it finds the disc (`-coop-ps1 PATH`, `-coop-ps1-music`).\n"
                + "3. Start the game. The mod is in the Mods window like any other: switch it off there to go back to the PC game.\n\n"
                + "## What it makes\n\n"
                + "- `Music/uw1/` - the first game's pieces as the PlayStation's own sequences render them (that music is sequenced, not recorded), and the\n"
                + "  disc's CD audio tracks. `pieces.json` says which files stand for which of the game's pieces (numbered as its `UW02.XMI`...; the three\n"
                + "  level pieces share the whole pool). A piece with no file here plays as ever. Needs a game build that reads recordings from mods (UWCoop's does).\n"
                + "- `Faces/` - the 102 faces (34x34); `Bodies/` - the ten paperdoll bodies (36x69, the background clear). UWCoop's character creation offers them.\n\n"
                + "Injector " + Version + ". To make the files again, delete the folders and run the injector once more.\n";
        }

        private static void fWriteText(string psPath, string psText)
        {
            string lsTemp = psPath + ".part";

            File.WriteAllText(lsTemp, psText, new UTF8Encoding(false));

            if (File.Exists(psPath))
                File.Delete(psPath);

            File.Move(lsTemp, psPath);
        }

        // ------------------------------------------------------------------ PNG

        // An 8-bit RGBA PNG, rows top down (no filter, one IDAT).
        public static void WritePng(string psPath, int piWidth, int piHeight, byte[] pyRgba)
        {
            byte[] lyRows = new byte[(piWidth * 4 + 1) * piHeight];

            for (int liRow = 0; liRow < piHeight; liRow++)
            {
                lyRows[liRow * (piWidth * 4 + 1)] = 0;
                Buffer.BlockCopy(pyRgba, liRow * piWidth * 4, lyRows, liRow * (piWidth * 4 + 1) + 1, piWidth * 4);
            }

            using (MemoryStream lOZlib = new MemoryStream())
            {
                lOZlib.WriteByte(0x78);
                lOZlib.WriteByte(0x9C);

                using (DeflateStream lODeflate = new DeflateStream(lOZlib, CompressionLevel.Optimal, true))
                    lODeflate.Write(lyRows, 0, lyRows.Length);

                uint luAdler = fAdler32(lyRows);

                lOZlib.WriteByte((byte)(luAdler >> 24));
                lOZlib.WriteByte((byte)(luAdler >> 16));
                lOZlib.WriteByte((byte)(luAdler >> 8));
                lOZlib.WriteByte((byte)luAdler);

                string lsTemp = psPath + ".part";

                using (FileStream lOFile = new FileStream(lsTemp, FileMode.Create, FileAccess.Write))
                {
                    lOFile.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, 0, 8);

                    byte[] lyHeader = new byte[13];

                    fBigEndian(lyHeader, 0, (uint)piWidth);
                    fBigEndian(lyHeader, 4, (uint)piHeight);
                    lyHeader[8] = 8;
                    lyHeader[9] = 6;
                    fChunk(lOFile, "IHDR", lyHeader);
                    fChunk(lOFile, "IDAT", lOZlib.ToArray());
                    fChunk(lOFile, "IEND", new byte[0]);
                }

                if (File.Exists(psPath))
                    File.Delete(psPath);

                File.Move(lsTemp, psPath);
            }
        }

        private static void fBigEndian(byte[] pyTo, int piAt, uint puValue)
        {
            pyTo[piAt] = (byte)(puValue >> 24);
            pyTo[piAt + 1] = (byte)(puValue >> 16);
            pyTo[piAt + 2] = (byte)(puValue >> 8);
            pyTo[piAt + 3] = (byte)puValue;
        }

        private static void fChunk(Stream pOTo, string psType, byte[] pyData)
        {
            byte[] lyLength = new byte[4];
            byte[] lyBody = new byte[4 + pyData.Length];

            fBigEndian(lyLength, 0, (uint)pyData.Length);

            for (int liAt = 0; liAt < 4; liAt++)
                lyBody[liAt] = (byte)psType[liAt];

            Buffer.BlockCopy(pyData, 0, lyBody, 4, pyData.Length);

            byte[] lyCrc = new byte[4];

            fBigEndian(lyCrc, 0, fCrc32(lyBody));
            pOTo.Write(lyLength, 0, 4);
            pOTo.Write(lyBody, 0, lyBody.Length);
            pOTo.Write(lyCrc, 0, 4);
        }

        private static uint[] muCrcTable;

        private static uint fCrc32(byte[] pyData)
        {
            if (muCrcTable == null)
            {
                uint[] luTable = new uint[256];

                for (uint luN = 0; luN < 256; luN++)
                {
                    uint luC = luN;

                    for (int liK = 0; liK < 8; liK++)
                        luC = (luC & 1) != 0 ? 0xEDB88320u ^ (luC >> 1) : luC >> 1;

                    luTable[luN] = luC;
                }

                muCrcTable = luTable;
            }

            uint luCrc = 0xFFFFFFFFu;

            foreach (byte lyByte in pyData)
                luCrc = muCrcTable[(luCrc ^ lyByte) & 0xFF] ^ (luCrc >> 8);

            return luCrc ^ 0xFFFFFFFFu;
        }

        private static uint fAdler32(byte[] pyData)
        {
            uint luA = 1;
            uint luB = 0;

            foreach (byte lyByte in pyData)
            {
                luA = (luA + lyByte) % 65521;
                luB = (luB + luA) % 65521;
            }

            return (luB << 16) | luA;
        }
    }
}
