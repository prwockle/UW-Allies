using System;
using UnityEngine;

namespace UWCoop
{
    // Quiet mode: a copy that runs beside the player's own game without taking anything from it - no sound, and the
    // system's cursor left alone (UWPointer skips its warps, its lock and its visibility writes). On for the companion
    // (-coop-companion) and for any co-op copy without a window (-batchmode, the test runs).
    public static class CoopQuiet
    {
        public static bool On { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void fStart()
        {
            bool lbCoop = false;
            bool lbCompanion = false;

            foreach (string lsArg in Environment.GetCommandLineArgs())
            {
                lbCoop |= lsArg.StartsWith("-coop-", StringComparison.OrdinalIgnoreCase);
                lbCompanion |= string.Equals(lsArg, "-coop-companion", StringComparison.OrdinalIgnoreCase);
            }

            On = lbCompanion || (Application.isBatchMode && lbCoop);

            if (!On)
                return;

            AudioListener.volume = 0f;
            Debug.Log("[Coop] quiet: no sound, the system cursor is left alone");
        }
    }
}
