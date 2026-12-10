using System;
using System.IO;
using UnityEngine;

// TRUE DARK, a mod of this fork (per user 2026-12-10: darkness as it should be, but a city with torches on its walls,
// and one switch back to the classic games). While it is on:
//   - the base light is capped: the viewer's "Ambient light" counts up to AmbientCap only (it can still go lower), and
//     the second game's minimum light (DL.DAT) is drawn lower in the original look;
//   - the walls where people live get torches (UWWallTorches), which light their surroundings in every look;
//   - the second game's painted fireplaces give light (CoopFireplaces);
//   - a campfire burns near the start of the first game (CoopStartFire).
// Off, the light is the game's own and none of these are there. Only what is seen changes - the rules (what the automap
// explores, how far one sees in the second game) read the game's own light levels either way.
// The switch is in the effects window and in the launcher, kept in true-dark.json in the user folder.
public static class UWTrueDark
{
    private const string FileName = "true-dark.json";

    /// <summary>The viewer's ambient light counts up to this much while True Dark is on.</summary>
    public const float AmbientCap = 0.5f;

    /// <summary>The most the second game's minimum light is drawn with in the original look while True Dark is on
    /// (the game's own is up to 4).</summary>
    public const int MinimumCap = 2;

    [Serializable]
    private class Stored
    {
        public bool On = true;
    }

    private static Stored msStored;

    /// <summary>Counts the changes, for what is built with the switch.</summary>
    public static int Version { get; private set; }

    public static bool On
    {
        get => fGet().On;
        set
        {
            if (value == fGet().On)
                return;

            fGet().On = value;
            Version++;
            fSave();
        }
    }

    /// <summary>The ambient light the picture is drawn with: the viewer's, capped while True Dark is on.</summary>
    public static float Ambient => On ? Mathf.Min(UWUserSettings.AmbientLight, AmbientCap) : UWUserSettings.AmbientLight;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void fStart()
    {
        Debug.Log("[TrueDark] " + (On ? "on" : "off"));
    }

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
            Debug.LogWarning("[TrueDark] " + FileName + " could not be read, left on: " + lOError.Message);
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
            Debug.LogWarning("[TrueDark] " + FileName + " could not be written: " + lOError.Message);
        }
    }
}
