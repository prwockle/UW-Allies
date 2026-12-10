using System;
using System.Collections.Generic;
using System.IO;
using UnderworldRevisited;
using UnityEngine;
using UWDataImport;
using UWDataImport.UWData;

namespace UWCoop
{
    // THE OTHER GAME (per user 2026-12-08: "UW1 has more Dwarf portraits than UW2 does - Can we make those portraits
    // available in UW2 as well? Same for any other Dwarf in-world sprites available from UW1?", and "while we're bringing
    // over content from UW1 to UW2, we're also recursively making UW2 portait/menu/body content available in UW1").
    //
    // The faces, figures and bodies of the game not running, beside the running game's: its static data read whole
    // (DataImport over UWGameData, no world), found as the settings find it for that game (its own setting, or its GOG
    // image extracted into GameData/UW1 or GameData/UW2 - the GOG installation holds both). Without its files nothing of
    // it is offered. Its creatures are drawn in the running game's colours (PortMap: each colour of its palette onto the
    // nearest of this one, slot 0 the clear one staying), so the running game's lighting and see-through tables hold.
    public static class CoopOtherGame
    {
        private static bool mbTried;
        private static string msPath;
        private static DataImport mOData;
        private static bool mbDataTried;
        private static readonly Dictionary<UWPalette, byte[]> mOPortMaps = new Dictionary<UWPalette, byte[]>();

        // The other game everything above was found for: a copy switches games at its start (the tests' copies start in
        // the first game), and then the other game is the other one.
        private static bool mbForSecond;

        private static void fFollowGame()
        {
            if ((mbTried || mbDataTried) && mbForSecond == IsSecond)
                return;

            if (mbTried || mbDataTried)
                Debug.Log("[Coop] the running game changed: the other game is now " + (IsSecond ? "the second" : "the first"));

            mbForSecond = IsSecond;
            mbTried = mbDataTried = false;
            msPath = null;
            mOData = null;
            mOPortMaps.Clear();
        }

        // The other game is the second while the first is the chosen one. By the chosen game, not by a world running:
        // the second game's character creation is in its main menu, before its world is built (until 2026-12-10 the other
        // game there was the second itself, and its generic heads - a copy of the first game's, the lizardmen among them -
        // were offered to humans).
        public static bool IsSecond => CoopGame.Chosen != "uw2";

        public static string Name => IsSecond ? "the second game's" : "the first game's";

        // Its DATA folder, null where it cannot be found. Asked of the settings as that game for a moment (main thread).
        public static string DataPath()
        {
            fFollowGame();

            if (mbTried)
                return msPath;

            mbTried = true;

            IUWGameProfile lOWas = UWSettings.Game;
            IUWGameProfile lOOther = IsSecond ? UWGameProfiles.Uw2 : UWGameProfiles.Uw1;

            try
            {
                UWSettings.Game = lOOther;
                msPath = UWSettings.Instance != null ? UWSettings.Instance.DataPath : null;
            }
            catch (Exception lOProblem)
            {
                Debug.LogWarning("[Coop] the other game's files could not be found: " + lOProblem.Message);
                msPath = null;
            }
            finally
            {
                UWSettings.Game = lOWas;
            }

            // Else its extraction where the settings put it (its image may not be found from this game's installation).
            if (!UWSettings.IsValidDataPath(msPath))
            {
                string lsCached = Path.Combine(UWUserFolder.Combine("GameData"), IsSecond ? "UW2" : "UW1", "DATA");

                msPath = UWSettings.IsValidDataPath(lsCached) ? lsCached : null;
            }

            Debug.Log("[Coop] the other game (" + (IsSecond ? "second" : "first") + "): its files " + (msPath != null ? "at " + msPath : "NOT found"));

            return msPath;
        }

        // Its data, null without its files. Read once (a second or two the first time).
        public static DataImport Data
        {
            get
            {
                fFollowGame();

                if (mbDataTried)
                    return mOData;

                mbDataTried = true;

                string lsPath = DataPath();

                if (lsPath == null)
                    return null;

                try
                {
                    float lfStart = Time.realtimeSinceStartup;

                    mOData = new DataImport(new UWGameData(lsPath, null, IsSecond ? UWGameProfiles.Uw2 : UWGameProfiles.Uw1));
                    Debug.Log("[Coop] the other game's pictures read in " + (Time.realtimeSinceStartup - lfStart).ToString("F2") + " s");
                }
                catch (Exception lOProblem)
                {
                    Debug.LogWarning("[Coop] the other game's files could not be read: " + lOProblem.Message);
                    mOData = null;
                }

                return mOData;
            }
        }

        public static bool Available => Data != null;

        // Its creature art: the second game's maps, the first game's animations.
        public static UWCritterArtUw2 SecondArt => IsSecond && Data != null && Data.GameData != null && Data.GameData.CritterArtUw2 != null
            && Data.GameData.CritterArtUw2.IsLoaded ? Data.GameData.CritterArtUw2 : null;

        public static UWCritterAnimations FirstArt => !IsSecond && Data != null && Data.CritterAnimations != null && Data.CritterAnimations.IsLoaded
            ? Data.CritterAnimations : null;

        // Its colour slots onto the nearest colours of this palette (CoopLook's "redmean"); slot 0, the clear, stays.
        public static byte[] PortMap(UWPalette pOTarget)
        {
            if (pOTarget == null)
                return null;

            fFollowGame();

            if (mOPortMaps.TryGetValue(pOTarget, out byte[] lyKnown))
                return lyKnown;

            UWPalette lOSource = Data != null && Data.Palettes != null ? Data.Palettes.GetPalette(0) : null;

            if (lOSource == null)
                return null;

            byte[] lyMap = new byte[256];

            for (int liSlot = 1; liSlot < 256; liSlot++)
                lyMap[liSlot] = CoopLook.NearestSlot(pOTarget, new Color32(lOSource.Red[liSlot], lOSource.Green[liSlot], lOSource.Blue[liSlot], 255));

            mOPortMaps[pOTarget] = lyMap;

            return lyMap;
        }

        // The port, then the player's colours (or the ghost's) on this palette.
        public static byte[] Then(byte[] pyPort, byte[] pyAfter)
        {
            if (pyPort == null || pyAfter == null)
                return pyPort;

            byte[] lyMap = new byte[256];

            for (int liSlot = 0; liSlot < 256; liSlot++)
                lyMap[liSlot] = pyAfter[pyPort[liSlot]];

            return lyMap;
        }

        // How much bigger its creatures stand in the running game's world: the first game's man is 48 rows at 5/4 units
        // (60), the second's 69 at 3/4 (51.75); each game's creatures keep their size against its own man.
        public static float Scale => IsSecond ? 1f / CoopMountainFolk.SecondGameScale : CoopMountainFolk.SecondGameScale;
    }
}
