using System;
using System.IO;
using UnityEngine;

namespace UWCoop
{
    // THE SETTINGS BAKED INTO THE BUILD (per user 2026-12-08: "my host instance now has the perfect graphic & gameplay
    // settings - let's bake these settings into the build"): a copy of the game with no settings of its own yet (a new
    // install, a new folder of play_coop.ps1) starts from StreamingAssets/CoopDefaults - settings.json and graphics.json as
    // the user set them, with the installation paths, the save folder, the last game and the window size left out. Each
    // file only where it is missing: settings a player already has stay theirs. Before the settings are first read
    // (UWUserSettings and UWDisplayMode read them before the scene loads).
    public static class CoopDefaults
    {
        private const string FolderName = "CoopDefaults";
        private static readonly string[] msFiles = { "settings.json", "graphics.json" };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void fInstall()
        {
            if (Application.isEditor)
                return;

            try
            {
                string lsFrom = Path.Combine(Application.streamingAssetsPath, FolderName);

                if (!Directory.Exists(lsFrom))
                    return;

                // The user folder first: a first portable start copies the player's other settings over before this looks.
                string lsTo = UWUserFolder.Path;

                foreach (string lsName in msFiles)
                {
                    string lsSource = Path.Combine(lsFrom, lsName);
                    string lsTarget = Path.Combine(lsTo, lsName);

                    if (!File.Exists(lsSource) || File.Exists(lsTarget))
                        continue;

                    Directory.CreateDirectory(lsTo);
                    File.Copy(lsSource, lsTarget);
                    Debug.Log("[Coop] defaults: " + lsName + " taken from the build's settings (" + lsTarget + ")");
                }
            }
            catch (Exception lOError)
            {
                Debug.LogWarning("[Coop] defaults: the build's settings could not be put in place: " + lOError.Message);
            }
        }
    }
}
