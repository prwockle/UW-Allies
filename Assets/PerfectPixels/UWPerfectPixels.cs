using System;
using System.IO;
using UnityEngine;

// PERFECT PIXEL RATIOS, a mod of this fork (per user 2026-12-11): every pixel of a picture or a letter drawn the same size.
// The original's pictures were made for 4:3 monitors, where a 320x200 pixel stands 20 % taller than wide, and upstream shows
// them that way - squeezed to 5:6 and scaled by whatever fraction the window gives, so one stroke is 3 screen pixels wide
// and the next 4. With this on (the default):
//   - the classic 320x200 screens have square pixels at the largest whole number the window holds, black bars round them;
//   - the modern interface's scale, a part's own size and the weapon are whole numbers, its pictures and the game's font
//     not narrowed to 5:6 (UWModernHudArt.PixelAspectX is 1);
//   - the 3D view keeps its proportions; the second game's conversation heads, the party panel's faces and the Looks
//     preview's figure are laid out for it.
// Off, it is upstream's: 4:3 shapes at any scale. The switch is in the graphics window (and in the launcher), kept in
// perfect-pixels.json in the user folder. A CHANGE TAKES EFFECT AT THE NEXT START: the letters, strips and backs are built
// once for the proportion in force, so the code asks Active, the one read when the game started, not On.
public static class UWPerfectPixels
{
    private const string FileName = "perfect-pixels.json";

    [Serializable]
    private class Stored
    {
        public bool On = true;
    }

    private static Stored msStored;

    private static bool? msActive;

    /// <summary>The choice, as the window shows it and the file keeps it - in force from the next start.</summary>
    public static bool On
    {
        get => fGet().On;
        set
        {
            if (value == fGet().On)
                return;

            fGet().On = value;
            fSave();
        }
    }

    /// <summary>What is in force in this run: the choice as it stood when the game first asked.</summary>
    public static bool Active
    {
        get
        {
            if (msActive == null)
                msActive = fGet().On;

            return msActive.Value;
        }
    }

    /// <summary>The choice differs from what is in force: the window says it takes effect at the next start.</summary>
    public static bool WaitsForRestart => On != Active;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void fStart()
    {
        Debug.Log("[PerfectPixels] " + (Active ? "on" : "off"));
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
            Debug.LogWarning("[PerfectPixels] " + FileName + " could not be read, left on: " + lOError.Message);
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
            Debug.LogWarning("[PerfectPixels] " + FileName + " could not be written: " + lOError.Message);
        }
    }
}
