using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UWDataImport.UWData;

// AMBIENT BEDS, a mod of this fork (per user 2026-12-11): the quiet, long recordings that sit under the music and the effects and
// make a place sound like itself - a cave's drip, a mine's wind, a river, a furnace. The game brings none; the player's own
// (or a mod's) files do, so this is the system and the folder layout, for when the recordings are ready.
//
// WHERE THE RECORDINGS LIVE. In the folder of a mod in force for the game (the Mods window's switch) and in the user folder,
// Ambient/<game>/ ("uw1", "uw2"). A mod later in the load order wins over an earlier one, the user folder's files over all.
// A zip mod is not read (a recording is played from its file). Files are .ogg or .wav; short ones are looped.
//   level01.ogg ... level09.ogg   the bed of a level, by the number the game shows (UW1 1-9; the second game's levels count from 1);
//                                 it fades in as this player enters the level and out as they leave it
//   water.ogg                     a loop that sounds from the nearest water within a few squares of this player, in the world
//   lava.ogg                      the same for lava
//   ambient.json                  optional; names other files and lays zones - see below
// ambient.json, all of it optional (the names are case sensitive):
//   { "FadeSeconds": 2.5, "Volume": 1.0,
//     "Levels": [ { "Level": 3, "File": "caves.ogg", "Volume": 0.8 } ],
//     "Zones":  [ { "Name": "Great hall", "Level": 3, "X0": 10, "Y0": 12, "X1": 22, "Y1": 30, "File": "hall.ogg", "Volume": 1.0 } ],
//     "Water": "river.ogg", "Lava": "furnace.ogg" }
// A zone is a rectangle of squares (x, y as the map shows them, both ends included) on a level; while this player stands in it,
// its bed replaces the level's; the later zone in the list wins where two overlap.
//
// WHAT PLAYS. One bed at a time of the zone-or-level, crossfaded over FadeSeconds, plus the water and lava loops at the nearest such
// square (under 5 squares away, quieter with every square). Each machine plays the beds of ITS OWN player: nothing goes over the
// wire. They follow the sound effects volume and its switch (so they are quiet when the effects are), and the switch of this mod, in
// the Sound window. The volume there is Quiet, Normal or Loud (35, 70, 100 %), the files' own levels and ambient.json's on top.
public static class UWAmbientBeds
{
    private const string FileName = "ambient-beds.json";

    [Serializable]
    private class Stored
    {
        public bool On = true;

        // Per cent: Quiet 35, Normal 70, Loud 100.
        public int Volume = 70;
    }

    public static readonly int[] VolumeSteps = { 35, 70, 100 };

    private static Stored msStored;

    // The beds the current set of folders offers, for the log and the tests.
    public static int Started;

    public static bool Enabled
    {
        get => fGet().On;
        set
        {
            if (value == fGet().On)
                return;

            fGet().On = value;
            fSave();
            Debug.Log("[Ambient] ambient beds " + (value ? "on" : "off"));
        }
    }

    // 0 Quiet, 1 Normal, 2 Loud: the nearest of the steps to what the file holds.
    public static int VolumeIndex
    {
        get
        {
            int liVolume = fGet().Volume;
            int liBest = 0;

            for (int liAt = 1; liAt < VolumeSteps.Length; liAt++)
            {
                if (Mathf.Abs(VolumeSteps[liAt] - liVolume) < Mathf.Abs(VolumeSteps[liBest] - liVolume))
                    liBest = liAt;
            }

            return liBest;
        }
        set
        {
            int liVolume = VolumeSteps[Mathf.Clamp(value, 0, VolumeSteps.Length - 1)];

            if (liVolume == fGet().Volume)
                return;

            fGet().Volume = liVolume;
            fSave();
        }
    }

    // The master gain of the beds: the choice, and the sound effects' volume with its switch.
    public static float Master
    {
        get
        {
            if (!Enabled || !UWSoundOptions.SoundEnabled)
                return 0f;

            return Mathf.Clamp01(fGet().Volume / 100f) * Mathf.Clamp01(UWSoundOptions.SoundVolume);
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void fStart()
    {
        GameObject lOObject = new GameObject("AmbientBeds");

        UnityEngine.Object.DontDestroyOnLoad(lOObject);
        lOObject.AddComponent<UWAmbientBedPlayer>();
        Debug.Log("[Ambient] ambient beds " + (Enabled ? "on" : "off") + ", volume " + fGet().Volume + " %");
    }

    // ------------------------------------------------------------------ what the folders hold

    [Serializable]
    public class LevelEntry
    {
        public int Level;
        public string File = string.Empty;
        public float Volume = 1f;
    }

    [Serializable]
    public class ZoneEntry
    {
        public string Name = string.Empty;
        public int Level;
        public int X0;
        public int Y0;
        public int X1;
        public int Y1;
        public string File = string.Empty;
        public float Volume = 1f;
    }

    [Serializable]
    public class Manifest
    {
        public float FadeSeconds = 2.5f;
        public float Volume = 1f;
        public LevelEntry[] Levels = new LevelEntry[0];
        public ZoneEntry[] Zones = new ZoneEntry[0];
        public string Water = "water";
        public string Lava = "lava";
    }

    // A bed asked for: the file, its own level, and where it sounds from (a position for the loops of water and lava).
    public struct Pick
    {
        public string Path;
        public float Volume;
        public string Name;

        public bool Found => Path != null;
    }

    // The folders of this game, from the earliest (the lowest) to the user's own (the highest), with their manifests; built again
    // every few seconds, so a file put into the folder is heard soon.
    public sealed class Folders
    {
        private sealed class One
        {
            public string Path;
            public Manifest Manifest;
        }

        private readonly List<One> mOList = new List<One>();
        private readonly Dictionary<string, string> mOFiles = new Dictionary<string, string>();

        public string Game { get; }

        public float Built { get; }

        public float FadeSeconds { get; private set; } = 2.5f;

        public float Volume { get; private set; } = 1f;

        public int Count => mOList.Count;

        public Folders(string psGame)
        {
            Game = psGame;
            Built = Time.unscaledTime;

            System.Diagnostics.Stopwatch lOWatch = System.Diagnostics.Stopwatch.StartNew();

            try
            {
                IReadOnlyList<UWModCatalog.Entry> lOMods = UWMods.Catalog.SetFor(psGame).Mods;

                foreach (UWModCatalog.Entry lOMod in lOMods)
                {
                    if (lOMod.Source != null && !lOMod.Source.IsZip)
                        fAdd(System.IO.Path.Combine(System.IO.Path.Combine(lOMod.Source.Location, "Ambient"), psGame));
                }

                fAdd(System.IO.Path.Combine(UWUserFolder.Combine("Ambient"), psGame));
            }
            catch (Exception lOProblem)
            {
                Debug.LogWarning("[Ambient] the folders could not be listed: " + lOProblem.Message);
            }

            if (lOWatch.ElapsedMilliseconds > 100)
                Debug.Log("[Ambient] listing the folders took " + lOWatch.ElapsedMilliseconds + " ms");

            foreach (One lOFolder in mOList)
            {
                if (lOFolder.Manifest != null)
                {
                    FadeSeconds = Mathf.Max(0.1f, lOFolder.Manifest.FadeSeconds);
                    Volume = Mathf.Clamp(lOFolder.Manifest.Volume, 0f, 2f);
                }
            }
        }

        private void fAdd(string psFolder)
        {
            if (!Directory.Exists(psFolder))
                return;

            One lOOne = new One { Path = psFolder };
            string lsManifest = System.IO.Path.Combine(psFolder, "ambient.json");

            if (File.Exists(lsManifest))
            {
                try
                {
                    lOOne.Manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(lsManifest));
                }
                catch (Exception lOProblem)
                {
                    Debug.LogWarning("[Ambient] " + lsManifest + " could not be read: " + lOProblem.Message);
                }
            }

            mOList.Add(lOOne);
        }

        // The file of a name ("level03", "water", or a name with its extension) in the highest folder that has it, or null.
        public string Find(string psName)
        {
            if (string.IsNullOrEmpty(psName))
                return null;

            if (mOFiles.TryGetValue(psName, out string lsKnown))
                return lsKnown;

            string lsFound = null;

            for (int liAt = mOList.Count - 1; liAt >= 0 && lsFound == null; liAt--)
            {
                foreach (string lsExtension in HasExtension(psName) ? new[] { string.Empty } : new[] { ".ogg", ".wav" })
                {
                    string lsFile = System.IO.Path.Combine(mOList[liAt].Path, psName + lsExtension);

                    if (File.Exists(lsFile))
                    {
                        lsFound = lsFile;

                        break;
                    }
                }
            }

            mOFiles[psName] = lsFound;

            return lsFound;
        }

        private static bool HasExtension(string psName)
        {
            return psName.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase) || psName.EndsWith(".wav", StringComparison.OrdinalIgnoreCase);
        }

        // The bed of a level (1, 2 ...): a manifest's entry for it, else the file level01, level02 ...
        public Pick ForLevel(int piLevel)
        {
            for (int liAt = mOList.Count - 1; liAt >= 0; liAt--)
            {
                Manifest lOManifest = mOList[liAt].Manifest;

                if (lOManifest == null || lOManifest.Levels == null)
                    continue;

                for (int liEntry = lOManifest.Levels.Length - 1; liEntry >= 0; liEntry--)
                {
                    LevelEntry lOEntry = lOManifest.Levels[liEntry];

                    if (lOEntry != null && lOEntry.Level == piLevel)
                    {
                        string lsPath = fIn(liAt, lOEntry.File);

                        if (lsPath != null)
                            return new Pick { Path = lsPath, Volume = lOEntry.Volume, Name = "level " + piLevel };
                    }
                }
            }

            string lsFile = Find("level" + piLevel.ToString("00"));

            return lsFile != null ? new Pick { Path = lsFile, Volume = 1f, Name = "level " + piLevel } : default;
        }

        // The zone that holds the square, or none: the later zone of the later folder wins.
        public Pick ForZone(int piLevel, int piX, int piY)
        {
            for (int liAt = mOList.Count - 1; liAt >= 0; liAt--)
            {
                Manifest lOManifest = mOList[liAt].Manifest;

                if (lOManifest == null || lOManifest.Zones == null)
                    continue;

                for (int liZone = lOManifest.Zones.Length - 1; liZone >= 0; liZone--)
                {
                    ZoneEntry lOZone = lOManifest.Zones[liZone];

                    if (lOZone == null || lOZone.Level != piLevel || piX < Mathf.Min(lOZone.X0, lOZone.X1) || piX > Mathf.Max(lOZone.X0, lOZone.X1)
                        || piY < Mathf.Min(lOZone.Y0, lOZone.Y1) || piY > Mathf.Max(lOZone.Y0, lOZone.Y1))
                        continue;

                    string lsPath = fIn(liAt, lOZone.File);

                    if (lsPath != null)
                        return new Pick { Path = lsPath, Volume = lOZone.Volume, Name = string.IsNullOrEmpty(lOZone.Name) ? "a zone" : lOZone.Name };
                }
            }

            return default;
        }

        // The loop of water or of lava (the manifest names a file, else water / lava).
        public Pick Loop(bool pbLava)
        {
            string lsName = pbLava ? "lava" : "water";

            for (int liAt = mOList.Count - 1; liAt >= 0; liAt--)
            {
                Manifest lOManifest = mOList[liAt].Manifest;
                string lsNamed = lOManifest != null ? (pbLava ? lOManifest.Lava : lOManifest.Water) : null;
                string lsPath = !string.IsNullOrEmpty(lsNamed) ? fIn(liAt, lsNamed) : null;

                if (lsPath != null)
                    return new Pick { Path = lsPath, Volume = 1f, Name = lsName };
            }

            string lsFile = Find(lsName);

            return lsFile != null ? new Pick { Path = lsFile, Volume = 1f, Name = lsName } : default;
        }

        private string fIn(int piFolder, string psName)
        {
            if (string.IsNullOrEmpty(psName))
                return null;

            // A file of the folder that names it, or of a higher one (a user's file of the same name takes the mod's place).
            for (int liAt = mOList.Count - 1; liAt >= piFolder; liAt--)
            {
                foreach (string lsExtension in HasExtension(psName) ? new[] { string.Empty } : new[] { ".ogg", ".wav" })
                {
                    string lsFile = System.IO.Path.Combine(mOList[liAt].Path, psName + lsExtension);

                    if (File.Exists(lsFile))
                        return lsFile;
                }
            }

            return null;
        }
    }

    // ------------------------------------------------------------------ the switch's file

    private static Stored fGet()
    {
        if (msStored != null)
            return msStored;

        msStored = new Stored();

        try
        {
            string lsPath = UWUserFolder.Combine(FileName);

            if (File.Exists(lsPath))
                JsonUtility.FromJsonOverwrite(File.ReadAllText(lsPath), msStored);
        }
        catch (Exception lOError)
        {
            Debug.LogWarning("[Ambient] " + FileName + " could not be read, defaults kept: " + lOError.Message);
        }

        return msStored;
    }

    private static void fSave()
    {
        try
        {
            File.WriteAllText(UWUserFolder.Combine(FileName), JsonUtility.ToJson(msStored, true));
        }
        catch (Exception lOError)
        {
            Debug.LogWarning("[Ambient] " + FileName + " could not be written: " + lOError.Message);
        }
    }
}
