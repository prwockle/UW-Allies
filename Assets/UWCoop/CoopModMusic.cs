using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UWDataImport.UWData;

namespace UWCoop
{
    // MUSIC FROM MODS (per user 2026-12-09, the PSX Content Injector as a mod). The port plays a piece of its music as the player's own
    // recording when there is one (UWMusicRecordings: UW1/Music/02.ogg ...); this lets a MOD bring recordings too: in the folder of a mod
    // in force for the game (the Mods window's switch), Music/<game>/ ("uw1", "uw2") holds them - a file named by the game's piece number
    // (02.ogg, 02.wav) or, with a pieces.json beside them, any files: {"02": ["02.wav", "extra.wav"], "05": ["05.wav"]} - several files
    // for a piece take their turns at random, never the same twice running. The later mod in the load order wins; a mod in a zip is not read
    // (a recording is played from its file). Asked by UWAudioMixer.PlayPiece before the player's own recordings. A hook the port has no
    // equivalent of; the PSX Content Injector (CoopPsxInjector) is its first mod.
    public static class CoopModMusic
    {
        // The mods' pieces are left out for this run, the game's own play: set by the co-op chat command /music pc, or from
        // the start by -psx-music-off (the launcher's PlayStation music switch; it works in single player too).
        public static bool Off = Array.IndexOf(Environment.GetCommandLineArgs(), "-psx-music-off") >= 0;

        // How many times a piece of a mod was chosen (the tests count them).
        public static int Picks;

        private sealed class Folder
        {
            public DateTime ListWritten;
            public Dictionary<string, List<string>> Pieces = new Dictionary<string, List<string>>();
            public Dictionary<string, string> Last = new Dictionary<string, string>();
        }

        private static readonly Dictionary<string, Folder> mOFolders = new Dictionary<string, Folder>();
        private static readonly System.Random mORandom = new System.Random();

        // The file a mod gives for a piece of the game now running ("02" for UW02.XMI, the second game's pieces by their own numbers),
        // null where no mod in force has one.
        public static string Find(string psPiece)
        {
            if (Off || string.IsNullOrEmpty(psPiece))
                return null;

            try
            {
                string lsGame = UWMods.GameId(UnderworldRevisited.UWSettings.Game);
                IReadOnlyList<UWModCatalog.Entry> lOMods = UWMods.Catalog.SetFor(lsGame).Mods;

                for (int liMod = lOMods.Count - 1; liMod >= 0; liMod--)
                {
                    UWModCatalog.Entry lOMod = lOMods[liMod];

                    if (lOMod.Source == null || lOMod.Source.IsZip)
                        continue;

                    string lsFolder = Path.Combine(Path.Combine(lOMod.Source.Location, "Music"), lsGame);

                    if (!Directory.Exists(lsFolder))
                        continue;

                    string lsFile = fPick(lsFolder, psPiece);

                    if (lsFile != null)
                    {
                        Picks++;
                        Debug.Log("[Mods] music: " + lsGame.ToUpperInvariant() + psPiece + " plays " + Path.GetFileName(lsFile) + " from " + lOMod.Id);

                        return lsFile;
                    }
                }
            }
            catch (Exception lOProblem)
            {
                Debug.LogWarning("[Mods] music from mods failed: " + lOProblem.Message);
            }

            return null;
        }

        // Whether a mod in force for this game brings any music (for /music).
        public static string Describe()
        {
            try
            {
                string lsGame = UWMods.GameId(UnderworldRevisited.UWSettings.Game);

                foreach (UWModCatalog.Entry lOMod in UWMods.Catalog.SetFor(lsGame).Mods)
                {
                    if (lOMod.Source != null && !lOMod.Source.IsZip && Directory.Exists(Path.Combine(Path.Combine(lOMod.Source.Location, "Music"), lsGame)))
                        return lOMod.Manifest.Name ?? lOMod.Id;
                }
            }
            catch (Exception)
            {
            }

            return null;
        }

        private static string fPick(string psFolder, string psPiece)
        {
            Folder lOFolder = fRead(psFolder);
            List<string> lOFiles;

            if (!lOFolder.Pieces.TryGetValue(psPiece, out lOFiles))
            {
                lOFiles = new List<string>();

                foreach (string lsExtension in new[] { ".ogg", ".wav" })
                {
                    string lsFile = psPiece + lsExtension;

                    if (File.Exists(Path.Combine(psFolder, lsFile)))
                    {
                        lOFiles.Add(lsFile);

                        break;
                    }
                }
            }

            List<string> lOThere = new List<string>();

            foreach (string lsFile in lOFiles)
            {
                if (File.Exists(Path.Combine(psFolder, lsFile)))
                    lOThere.Add(lsFile);
            }

            if (lOThere.Count == 0)
                return null;

            if (lOThere.Count > 1 && lOFolder.Last.TryGetValue(psPiece, out string lsLast))
                lOThere.Remove(lsLast);

            string lsPicked = lOThere[mORandom.Next(lOThere.Count)];

            lOFolder.Last[psPiece] = lsPicked;

            return Path.Combine(psFolder, lsPicked);
        }

        // The folder's pieces.json, read again when it was written anew.
        private static Folder fRead(string psFolder)
        {
            string lsList = Path.Combine(psFolder, "pieces.json");
            DateTime lWritten = File.Exists(lsList) ? File.GetLastWriteTimeUtc(lsList) : DateTime.MinValue;

            if (mOFolders.TryGetValue(psFolder, out Folder lOKnown) && lOKnown.ListWritten == lWritten)
                return lOKnown;

            Folder lOFolder = new Folder { ListWritten = lWritten };

            if (lWritten != DateTime.MinValue)
            {
                Dictionary<string, object> lOJson = UWJsonReader.TryParseObject(File.ReadAllText(lsList), out string lsError);

                if (lOJson == null)
                {
                    Debug.LogWarning("[Mods] " + lsList + ": " + lsError);
                }
                else
                {
                    foreach (string lsPiece in lOJson.Keys)
                    {
                        List<string> lOFiles = new List<string>();

                        foreach (string lsFile in UWJsonReader.GetStrings(lOJson, lsPiece))
                        {
                            // Only files inside the folder (a name with a path in it is no piece).
                            if (!string.IsNullOrEmpty(lsFile) && lsFile == Path.GetFileName(lsFile))
                                lOFiles.Add(lsFile);
                        }

                        lOFolder.Pieces[lsPiece] = lOFiles;
                    }
                }
            }

            mOFolders[psFolder] = lOFolder;

            return lOFolder;
        }
    }
}
