using System;
using System.IO;
using UnityEngine;
using UWDataImport.UWData;

/// <summary>
/// THE COMBAT MUSIC MOD (per user 2026-12-08: "make it so combat music is disabled (and toggleable on) so when you're in
/// combat, the game's music doesn't change from the area music or whatever music was playing before the fight broke
/// out"). Not part of the co-op; it needs nothing of it. Both games: while combat music is off, a fight changes no music -
/// the combat themes, the armed theme of a drawn weapon, the victory fanfare and the first game's fleeing theme are not
/// played, and the piece that was playing goes on (UWMusicMachine.FightMusicOff, the one place both games change their
/// music). Off by default; "Combat music" in the Sound window switches it on, kept in combat-music.json in the user folder.
/// </summary>
public static class UWCombatMusic
{
    private const string FileName = "combat-music.json";

    [Serializable]
    private class Stored
    {
        public bool CombatMusic;
    }

    private static Stored msStored;

    /// <summary>The game's combat music plays (the original's way); false by default.</summary>
    public static bool Enabled
    {
        get => fGet().CombatMusic;
        set
        {
            if (value == fGet().CombatMusic)
                return;

            fGet().CombatMusic = value;
            fApply();
            fSave();
            Debug.Log("[CombatMusic] combat music " + (value ? "on" : "off"));
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void fStart()
    {
        fApply();
        Debug.Log("[CombatMusic] combat music " + (Enabled ? "on" : "off"));
    }

    private static void fApply()
    {
        UWMusicMachine.FightMusicOff = !Enabled;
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
            Debug.LogWarning("[CombatMusic] " + FileName + " could not be read, combat music off: " + lOError.Message);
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
            Debug.LogWarning("[CombatMusic] " + FileName + " could not be written: " + lOError.Message);
        }
    }
}
