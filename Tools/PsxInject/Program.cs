using System;
using System.IO;
using UWCoop;

namespace PsxInject
{
    // psxinject --disc <.cue, .bin, .iso or a folder holding one> [--mods <the game's Mods folder>] [--out <mod folder>] [--no-music] [--no-pictures]
    internal static class Program
    {
        private static int Main(string[] pysArgs)
        {
            string lsDisc = null;
            string lsMods = null;
            string lsOut = null;
            bool lbMusic = true;
            bool lbPictures = true;
            bool lbManifestOnly = false;

            for (int liAt = 0; liAt < pysArgs.Length; liAt++)
            {
                switch (pysArgs[liAt])
                {
                    case "--disc":
                        lsDisc = liAt + 1 < pysArgs.Length ? pysArgs[++liAt] : null;
                        break;

                    case "--mods":
                        lsMods = liAt + 1 < pysArgs.Length ? pysArgs[++liAt] : null;
                        break;

                    case "--out":
                        lsOut = liAt + 1 < pysArgs.Length ? pysArgs[++liAt] : null;
                        break;

                    case "--no-music":
                        lbMusic = false;
                        break;

                    case "--no-pictures":
                        lbPictures = false;
                        break;

                    case "--manifest-only":
                        lbManifestOnly = true;
                        break;

                    default:
                        return Usage();
                }
            }

            // Inside its own mod folder (the published layout: <mod>/Injector/psxinject) it writes into that folder.
            if (lsOut == null && lsMods == null)
                lsOut = OwnModFolder();

            if (lsOut == null)
                lsOut = Path.Combine(lsMods ?? DefaultMods(), CoopPsxInjector.ModFolderName);

            if (lbManifestOnly)
            {
                CoopPsxInjector.WriteManifest(lsOut);
                Console.WriteLine("mod.json and README.md written in " + lsOut);

                return 0;
            }

            if (string.IsNullOrEmpty(lsDisc))
                return Usage();

            Console.WriteLine("PSX Content Injector " + CoopPsxInjector.Version);
            Console.WriteLine("disc:   " + lsDisc);
            Console.WriteLine("mod:    " + lsOut);

            CoopPsxInjector.Report lOReport = CoopPsxInjector.Inject(lsDisc, lsOut, lbPictures, lbMusic, psLine => Console.WriteLine(psLine));

            if (lOReport.Problem != null)
            {
                Console.Error.WriteLine("Not made: " + lOReport.Problem);

                return 1;
            }

            Console.WriteLine("Done: " + lOReport.Faces + " faces, " + lOReport.Bodies + " bodies, " + lOReport.Pieces + " pieces of music in " + lsOut);
            Console.WriteLine("Start the game; the mod is on in its Mods window (switch it off there to go back to the PC game).");

            return 0;
        }

        // The folder above the program's own, when that is the PSX Content Injector's mod folder (its mod.json names the id).
        private static string OwnModFolder()
        {
            try
            {
                string lsParent = Directory.GetParent(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))?.FullName;

                if (lsParent != null && File.Exists(Path.Combine(lsParent, "mod.json")) && File.ReadAllText(Path.Combine(lsParent, "mod.json")).Contains("\"" + CoopPsxInjector.ModId + "\""))
                    return lsParent;
            }
            catch (Exception)
            {
            }

            return null;
        }

        // Where the port keeps its mods: the user folder's Mods (a portable copy has UserData\Mods beside the program: name it with --mods).
        private static string DefaultMods()
        {
            string lsHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                return Path.Combine(lsHome, "AppData", "LocalLow", "Underworld Revisited", "Underworld Revisited", "Mods");

            return Path.Combine(lsHome, ".config", "unity3d", "Underworld Revisited", "Underworld Revisited", "Mods");
        }

        private static int Usage()
        {
            Console.Error.WriteLine("PSX Content Injector " + CoopPsxInjector.Version + ": makes a mod of Underworld Revisited from your own Japanese PlayStation disc of Ultima Underworld.");
            Console.Error.WriteLine("  psxinject --disc <.cue, .bin or .iso, or the folder holding it> [--mods <Mods folder>] [--out <mod folder>] [--no-music] [--no-pictures]");
            Console.Error.WriteLine("  --mods  the game's Mods folder (default: the user folder's Mods, e.g. %USERPROFILE%/AppData/LocalLow/Underworld Revisited/Underworld Revisited/Mods;");
            Console.Error.WriteLine("          a portable copy keeps it in UserData/Mods beside UR.exe)");
            Console.Error.WriteLine("  The mod folder prwockle.psx-content-injector is made inside it (run from <mod>/Injector, the mod folder it sits in is the one used);");
            Console.Error.WriteLine("  nothing of the disc is copied anywhere else. --manifest-only writes only mod.json and README.md (no disc needed).");

            return 2;
        }
    }
}
