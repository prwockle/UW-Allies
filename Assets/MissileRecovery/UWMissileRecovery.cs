using System;
using System.IO;
using UnityEngine;
using UWDataImport.UWData;

// RECOVERABLE MISSILES, a mod of this fork (per user 2026-12-11 as DFU Allies' Recoverable Arrows; widened from arrows and bolts
// to every missile per user 2026-12-14, after a sling stone vanished on landing): a sling stone, bolt, arrow or thrown weapon of
// the player's that hits nobody can be picked up again. The original loses a missile two ways:
//   - an impact wears it out like any thing (its hit points against the speed it strikes with, halved per quality class -
//     UWObjectDamageRules.Wear), and a worn-out missile is debris;
//   - coming to rest it breaks by its own chance (COMOBJ byte 7: arrow 3 of 8, sling stone and bolt 4 of 8, the stone or
//     skull 5 of 8 - UWMobileObjectMotion.fObjectHitsFloorTile) unless it is valuable.
// With this on neither takes it (the `Chance` of the file, 100 per cent unless it says another). Water, lava and the Void
// still do, as they take anything. A missile that struck a creature is left to the original (it has hit somebody), as are
// spells, traps' and creatures' missiles. A lying missile knocked into the air again - another missile or a walker into it -
// counts too: the original would give it the same chance to break a second time.
//
// The hooks are UWMissileWorld.DamageSelf (the impact) and UWMobileObjectMotion.fObjectHitsFloorTile (the landing), marked
// `Co-op:`. The switch is in the Gameplay window; the chance is the file's. Each machine decides for its own player's missiles
// (the other's are drawn from the flight feed; what comes to rest arrives by the world sync as any dropped thing does).
public static class UWMissileRecovery
{
    private const string FileName = "missile-recovery.json";

    // Object ids 0 to 0x0F are the hand weapons.
    private const int LastHandWeaponId = 0x0F;

    // How often a kept missile may be launched again for want of a footing before it lies where it is.
    private const int MostRelaunches = 6;

    [Serializable]
    private class Stored
    {
        public bool On = true;

        // Per cent of the missiles the original would have lost, that stay.
        public int Chance = 100;
    }

    // How many missiles were kept at an impact and at a landing that would have broken them, and how many were rolled and
    // lost (the test counts them).
    public static int SparedAtImpact;
    public static int SparedAtLanding;
    public static int Lost;

    // Impacts that wore a missile of any flight, and how many of them destroyed it (the test counts them).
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
            Debug.Log("[MissileRecovery] recoverable missiles " + (value ? "on" : "off"));
        }
    }

    public static int Chance => Mathf.Clamp(fGet().Chance, 0, 100);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void fStart()
    {
        UWCoopHooks.MissileSpared = Spares;
        UWCoopHooks.MissileLandingSpared = fSparesLanding;
        UWCoopHooks.MissileImpact = fImpact;
        UWCoopHooks.MissileLiesStill = fLiesStill;
        Debug.Log("[MissileRecovery] recoverable missiles " + (Enabled ? "on" : "off") + ", chance " + Chance + " %");
    }

    // What counts as a missile: what the original itself breaks by chance on landing (a chance of 1 to 7 of 8 - the
    // ammunition, the thrown stone; 8 and 9 are spells) and a hand weapon thrown.
    private static bool fIsMissile(int piItemId, int piLandingCull)
    {
        return (piLandingCull > 0 && piLandingCull < 8) || piItemId <= LastHandWeaponId;
    }

    private static void fImpact(int piItemId, int piDamage, int piQualityClass, int piHitPoints, bool pbDestroyed)
    {
        Impacts++;

        if (pbDestroyed)
            Destroying++;

        if (Impacts <= 6)
            Debug.Log("[MissileRecovery] an impact of " + piDamage + " on item 0x" + piItemId.ToString("X2") + " of quality class " + piQualityClass + ", " + piHitPoints
                + " hit points: " + (pbDestroyed ? "wears it out" : "it holds"));
    }

    // Whether the missile of this flight that an impact would have destroyed comes through instead.
    public static bool Spares(UWFlight pOFlight, int piLandingCull)
    {
        if (!fRecoverable(pOFlight, piLandingCull))
            return false;

        return fRoll(pOFlight, "an impact", ref SparedAtImpact);
    }

    // Whether the missile that is breaking as it comes to rest stays instead. The record's number names its flight.
    private static bool fSparesLanding(int piRecordIndex, int piLandingCull)
    {
        UWFlight lOFlight = UWMotionHost.Instance != null ? UWMotionHost.Instance.FlightAt(piRecordIndex)?.Flight : null;

        if (!fRecoverable(lOFlight, piLandingCull))
            return false;

        return fRoll(lOFlight, "its landing", ref SparedAtLanding);
    }

    // A missile this mod has kept, coming to rest where the core finds no footing: it may slide or fall on a few times, then
    // it lies there.
    private static bool fLiesStill(int piRecordIndex)
    {
        UWFlight lOFlight = UWMotionHost.Instance != null ? UWMotionHost.Instance.FlightAt(piRecordIndex)?.Flight : null;

        return Enabled && lOFlight != null && lOFlight.Recovery == UWFlight.RecoveryEnum.Spared && ++lOFlight.Relaunches > MostRelaunches;
    }

    private static bool fRecoverable(UWFlight pOFlight, int piLandingCull)
    {
        if (!Enabled || pOFlight == null || pOFlight.Record == null || !fIsMissile(pOFlight.Record.ItemId, piLandingCull))
            return false;

        // The player's by who shot it, not by the owner byte alone: a missile that rolls off an edge is launched again by the
        // core with the owner wiped (MakeMobile), and it is still the one the player shot.
        bool lbPlayers = pOFlight.Shooter != null || pOFlight.PlayersOwn;

        return pOFlight.KnockedLoose || (lbPlayers && !pOFlight.StruckCreature);
    }

    // One roll per missile: spared, it is spared at every later bounce and at its landing; not spared, it is the original's.
    private static bool fRoll(UWFlight pOFlight, string psWhere, ref int piSpared)
    {
        if (pOFlight.Recovery == UWFlight.RecoveryEnum.Unrolled)
        {
            bool lbSpared = UnityEngine.Random.Range(0, 100) < Chance;

            pOFlight.Recovery = lbSpared ? UWFlight.RecoveryEnum.Spared : UWFlight.RecoveryEnum.Broken;

            if (lbSpared)
                piSpared++;
            else
                Lost++;

            Debug.Log("[MissileRecovery] item 0x" + pOFlight.Record.ItemId.ToString("X2") + (lbSpared ? " kept" : " lost") + " at " + psWhere);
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
            Debug.LogWarning("[MissileRecovery] " + FileName + " could not be read, defaults kept: " + lOError.Message);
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
            Debug.LogWarning("[MissileRecovery] " + FileName + " could not be written: " + lOError.Message);
        }
    }
}
