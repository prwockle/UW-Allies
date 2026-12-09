using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using UnityEngine;
using UWDataImport.UWData;

namespace UWCoop
{
    // THE PSX CONTENT INJECTOR IN THE GAME (per user 2026-12-09). The disc is turned into a mod once (CoopPsxInjector, also the command line
    // tool Tools/PsxInject); this is UWCoop's side: it makes the mod itself from the disc UWCoop finds (-coop-ps1 PATH, else the PS1 folder
    // of the user folder) when the mod lacks the pictures - and, with -coop-ps1-music or /music psx, the music - and reads the faces and
    // bodies from the mod's folder while the mod is in force (the Mods window's switch). The music is read by the port's mixer through
    // CoopModMusic, which any mod may use. The disc itself is read only by the injector, so a player who has made the mod needs no disc.
    public static class CoopPsx
    {
        // Set by -coop-ps1-music: make the music too (the pictures are made whenever the disc is found).
        public static bool MusicWanted;

        private static readonly Dictionary<int, CoopPs1.Image> mOFaces = new Dictionary<int, CoopPs1.Image>();
        private static readonly Dictionary<int, CoopPs1.Image> mOBodies = new Dictionary<int, CoopPs1.Image>();
        private static Thread msOThread;
        private static volatile bool mbMusicRunning;
        private static volatile bool mbMusicFinished;
        private static volatile int miMusicPieces;
        private static string msMusicProblem;

        public static string ModFolder => Path.Combine(UWMods.Folder, CoopPsxInjector.ModFolderName);

        // Whether the mod is installed and in force (valid mod.json, not switched off in the Mods window).
        public static bool InForce
        {
            get
            {
                foreach (UWModCatalog.Entry lOEntry in UWMods.Catalog.Loaded)
                {
                    if (lOEntry.Id == CoopPsxInjector.ModId)
                        return true;
                }

                return false;
            }
        }

        public static bool MusicRunning => mbMusicRunning;

        public static int MusicPieces => miMusicPieces;

        // Whether faces and bodies are on offer: the mod in force with its pictures.
        public static bool Available => InForce && CoopPsxInjector.HasPictures(ModFolder);

        // The faces a race may have (their numbers, CoopPs1's lists), those the mod holds.
        public static int[] FacesOf(byte pyRace)
        {
            if (!Available)
                return new int[0];

            return CoopPs1.FaceNumbersOf(pyRace);
        }

        // A face (0 to CoopPs1.FaceCount - 1) of the mod, opaque; null where the mod is not in force or lacks it.
        public static CoopPs1.Image Face(int piFace)
        {
            if (piFace < 0 || piFace >= CoopPs1.FaceCount || !InForce)
                return null;

            if (mOFaces.TryGetValue(piFace, out CoopPs1.Image lOFace))
                return lOFace;

            lOFace = fRead(Path.Combine(Path.Combine(ModFolder, "Faces"), CoopPsxInjector.FaceFile(piFace)));
            mOFaces[piFace] = lOFace;

            return lOFace;
        }

        // A paperdoll body (0 to CoopPs1.BodyCount - 1), its background clear.
        public static CoopPs1.Image Body(int piBody)
        {
            if (piBody < 0 || piBody >= CoopPs1.BodyCount || !InForce)
                return null;

            if (mOBodies.TryGetValue(piBody, out CoopPs1.Image lOBody))
                return lOBody;

            lOBody = fRead(Path.Combine(Path.Combine(ModFolder, "Bodies"), CoopPsxInjector.BodyFile(piBody)));
            mOBodies[piBody] = lOBody;

            return lOBody;
        }

        private static CoopPs1.Image fRead(string psFile)
        {
            if (!File.Exists(psFile))
                return null;

            Texture2D lOTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false);

            try
            {
                if (!ImageConversion.LoadImage(lOTexture, File.ReadAllBytes(psFile)))
                    return null;

                Color32[] lOPixels = lOTexture.GetPixels32();
                int liWidth = lOTexture.width;
                int liHeight = lOTexture.height;
                byte[] lyRgba = new byte[liWidth * liHeight * 4];

                // Unity's rows run bottom up; the pictures' top down.
                for (int liRow = 0; liRow < liHeight; liRow++)
                {
                    for (int liColumn = 0; liColumn < liWidth; liColumn++)
                    {
                        Color32 lOPixel = lOPixels[(liHeight - 1 - liRow) * liWidth + liColumn];
                        int liTo = ((liRow * liWidth) + liColumn) * 4;

                        lyRgba[liTo] = lOPixel.r;
                        lyRgba[liTo + 1] = lOPixel.g;
                        lyRgba[liTo + 2] = lOPixel.b;
                        lyRgba[liTo + 3] = lOPixel.a;
                    }
                }

                return new CoopPs1.Image { Width = liWidth, Height = liHeight, Rgba = lyRgba };
            }
            catch (Exception lOProblem)
            {
                Debug.LogWarning("[Coop] the PSX Content Injector's picture " + psFile + " could not be read: " + lOProblem.Message);

                return null;
            }
            finally
            {
                UnityEngine.Object.Destroy(lOTexture);
            }
        }

        // At the session's start: makes the mod from the disc where the mod lacks the pictures (a second or two, once) and, with the music
        // wanted, starts its rendering in the background. Without a disc nothing is made; a mod made earlier is used as it is.
        public static void Prepare()
        {
            string lsFolder = ModFolder;
            bool lbPictures = CoopPsxInjector.HasPictures(lsFolder);
            bool lbMusic = CoopPsxInjector.HasMusic(lsFolder);

            if (!lbPictures)
            {
                CoopPsxInjector.Report lOReport = CoopPsxInjector.Inject(null, lsFolder, true, false, psLine => Debug.Log("[Coop] PSX Content Injector: " + psLine));

                if (lOReport.Problem != null)
                    Debug.Log("[Coop] PSX Content Injector: no pictures made (" + lOReport.Problem + ")");

                UWMods.Rescan();
            }
            else if (!InForce)
            {
                UWMods.Rescan();
            }

            if (MusicWanted && !lbMusic)
                StartMusic();

            Debug.Log("[Coop] PSX Content Injector: " + (InForce ? "in force at " + lsFolder + ", pictures " + (CoopPsxInjector.HasPictures(lsFolder) ? "yes" : "no")
                + ", music " + (CoopPsxInjector.HasMusic(lsFolder) ? "yes" : "not yet") : (Directory.Exists(lsFolder) ? "installed but switched off" : "not installed (no disc found)")));
        }

        // Renders the music into the mod in the background (a minute the first time); false where it is rendered already, runs now or there
        // is no disc. Its end shows in Tick.
        public static bool StartMusic()
        {
            if (mbMusicRunning || msOThread != null || CoopPsxInjector.HasMusic(ModFolder))
                return false;

            if (!CoopPs1.Available)
            {
                msMusicProblem = CoopPs1.Problem ?? "no disc";

                return false;
            }

            string lsFolder = ModFolder;

            mbMusicRunning = true;
            msMusicProblem = null;
            msOThread = new Thread(() =>
            {
                try
                {
                    CoopPsxInjector.Report lOReport = CoopPsxInjector.Inject(null, lsFolder, true, true, psLine => Debug.Log("[Coop] PSX Content Injector: " + psLine));

                    miMusicPieces = lOReport.Pieces;
                    msMusicProblem = lOReport.Problem;
                }
                catch (Exception lOProblem)
                {
                    msMusicProblem = lOProblem.Message;
                }
                finally
                {
                    mbMusicRunning = false;
                    mbMusicFinished = true;
                }
            }) { IsBackground = true, Name = "PSX Content Injector" };
            msOThread.Start();

            return true;
        }

        // Each frame from the session: when the music was rendered the catalog is scanned anew, so the mod's pieces are in force.
        public static void Tick(CoopSession pOSession)
        {
            if (!mbMusicFinished)
                return;

            mbMusicFinished = false;
            msOThread = null;
            UWMods.Rescan();

            if (msMusicProblem != null)
                pOSession.Notice("PlayStation music could not be made: " + msMusicProblem);
            else
                pOSession.Notice("PlayStation music ready (" + miMusicPieces + " pieces).");

            Debug.Log("[Coop] PSX Content Injector: music finished, " + miMusicPieces + " pieces" + (msMusicProblem != null ? ", problem: " + msMusicProblem : string.Empty));
        }

        // The chat command /music [psx|pc]. psx: the mod's music on (made first where there is none and a disc is found), pc: the game's own for
        // this run (the mod stays as the Mods window has it; its faces and bodies stay).
        public static string Command(string psArgument)
        {
            string lsArgument = (psArgument ?? string.Empty).Trim().ToLowerInvariant();

            if (lsArgument == "pc")
            {
                CoopModMusic.Off = true;
                fRestartLevelMusic();

                return "Music: the PC game's own (the mod's pieces are left out until /music psx).";
            }

            if (lsArgument == "psx")
            {
                CoopModMusic.Off = false;

                if (!InForce && Directory.Exists(ModFolder))
                    return "The PSX Content Injector mod is switched off in the Mods window; switch it on there.";

                if (!CoopPsxInjector.HasMusic(ModFolder))
                {
                    if (mbMusicRunning)
                        return "Music: the PlayStation disc's pieces are being made, a minute at most.";

                    return StartMusic()
                        ? "Music: making the PlayStation disc's pieces from your disc, a minute at most; they play when ready."
                        : "Music: no PlayStation music yet and no disc found (" + (msMusicProblem ?? "-coop-ps1 PATH, or the PS1 folder of the user folder") + ").";
                }

                fRestartLevelMusic();

                return UWMods.GameId(UnderworldRevisited.UWSettings.Game) == CoopPsxInjector.MusicGame
                    ? "Music: the PlayStation disc's."
                    : "Music: the PlayStation disc's, for the first game (the second game plays its own).";
            }

            return "Music: " + (CoopModMusic.Off ? "the PC game's own (/music psx for the PlayStation disc's)" : CoopModMusic.Describe() != null ? CoopModMusic.Describe()
                + " plays its pieces (/music pc for the game's own)" : "the PC game's own; " + (mbMusicRunning ? "the PlayStation pieces are being made"
                : CoopPsxInjector.HasMusic(ModFolder) ? "the PSX mod is switched off in the Mods window" : "/music psx makes the PlayStation disc's from your disc"));
        }

        // A level piece starts anew, from the source the player just chose (nothing in a fight, a conversation or the second game).
        private static void fRestartLevelMusic()
        {
            try
            {
                UWMusicDirectorUw1 lOMusic = UWAudioService.MusicUw1;

                // Another level theme than the one playing (the same theme asked again does not start its piece anew).
                if (lOMusic != null && lOMusic.CurrentTheme >= 2 && lOMusic.CurrentTheme <= 4)
                    lOMusic.Request(2 +((lOMusic.CurrentTheme - 2 + 1 + UnityEngine.Random.Range(0, 2)) % 3));
            }
            catch (Exception lOProblem)
            {
                Debug.LogWarning("[Coop] the music could not be restarted: " + lOProblem.Message);
            }
        }
    }
}
