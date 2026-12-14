using System;
using System.IO;
using UnityEngine;
using UWDataImport.UWData;

// RECOVERABLE ARROWS, a mod of this fork (per user 2026-12-11, as DFU Allies' Recoverable Arrows): an arrow or crossbow bolt of
// the player's that hits nobody can be picked up again. The original wears a missile out on its impact like any thing (the hit
// points of the arrow against the speed it strikes with, halved per quality class - UWObjectDamageRules.Wear) and an arrow
// worn out is debris; with this on, an arrow that WOULD have broken against a wall, a door or the floor has a chance (50 %
// unless the file says another) to come through, and falls where it struck like any dropped thing, picked up from there.
// One roll per arrow: spared, it is spared at every later bounce; not spared, it is the original's arrow. An arrow that struck a
// creature is not spared (it has hit somebody), nor is a spell, a trap's arrow, a creature's missile or a thrown weapon.
//
// The hook is UWMissileWorld.DamageSelf (the wear of the impact), marked `Co-op:`; the one verdict is Spares. The switch is in the
// Gameplay window; the chance is the file's. Each machine decides for its own player's arrows (the other's are drawn from the
// flight feed; what comes to rest arrives by the world sync as any dropped thing does).
public static class UWArrowRecovery
{
    private const string FileName = "arrow-recovery.json";

    [Serializable]
    private class Stored
    {
        public bool On = true;

        // Per cent of the arrows that would have broken, that come through.
        public int Chance = 50;
    }

    // How many arrows were spared, and how many were rolled and not (the test counts them).
    public static int Spared;
    public static int Broken;

    // Impacts that wore an arrow or bolt of any flight, and how many of them destroyed it (the test counts them).
    public static int Impacts;
    public static int Destroying;

    private static Stored msStored;

    public static bool Enabled
    {
        get => fGet().On;
        set
        {
            if (value == fGet().On)
                return;

            fGet().On = value;
            fSave();
            Debug.Log("[ArrowRecovery] recoverable arrows " + (value ? "on" : "off"));
        }
    }

    public static int Chance => Mathf.Clamp(fGet().Chance, 0, 100);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void fStart()
    {
        UWCoopHooks.ArrowSpared = Spares;
        UWCoopHooks.ArrowImpact = fImpact;
        Debug.Log("[ArrowRecovery] recoverable arrows " + (Enabled ? "on" : "off") + ", chance " + Chance + " %");
    }

    private static void fImpact(int piItemId, int piDamage, int piQualityClass, int piHitPoints, bool pbDestroyed)
    {
        if (piItemId != UWObjectMechanics.ArrowObjectId && piItemId != UWObjectMechanics.CrossbowBoltObjectId)
            return;

        Impacts++;

        if (pbDestroyed)
            Destroying++;

        if (Impacts <= 6)
            Debug.Log("[ArrowRecovery] an impact of " + piDamage + " on item 0x" + piItemId.ToString("X2") + " of quality class " + piQualityClass + ", " + piHitPoints
                + " hit points: " + (pbDestroyed ? "wears it out" : "it holds"));
    }

    // Whether the arrow of this flight that the impact would have destroyed comes through instead. Rolled once per flight.
    public static bool Spares(UWFlight pOFlight)
    {
        if (!Enabled || pOFlight == null || pOFlight.Record == null || !pOFlight.PlayersOwn || pOFlight.StruckCreature)
            return false;

        int liItem = pOFlight.Record.ItemId;

        if (liItem != UWObjectMechanics.ArrowObjectId && liItem != UWObjectMechanics.CrossbowBoltObjectId)
            return false;

        if (pOFlight.Recovery == UWFlight.RecoveryEnum.Unrolled)
        {
            bool lbSpared = UnityEngine.Random.Range(0, 100) < Chance;

            pOFlight.Recovery = lbSpared ? UWFlight.RecoveryEnum.Spared : UWFlight.RecoveryEnum.Broken;

            if (lbSpared)
                Spared++;
            else
                Broken++;

            Debug.Log("[ArrowRecovery] " + (liItem == UWObjectMechanics.ArrowObjectId ? "arrow" : "bolt") + (lbSpared ? " spared" : " broke") + " at the impact");
        }

        return pOFlight.Recovery == UWFlight.RecoveryEnum.Spared;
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
            Debug.LogWarning("[ArrowRecovery] " + FileName + " could not be read, defaults kept: " + lOError.Message);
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
            Debug.LogWarning("[ArrowRecovery] " + FileName + " could not be written: " + lOError.Message);
        }
    }
}
