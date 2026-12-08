using System;
using System.IO;
using UnityEngine;

/// <summary>
/// THE WARM LIGHT MOD (per user 2026-12-08: "the game has a lot of white light coming from candles and things - a separate
/// mod that turns candle lights into warmer tones, with adjustability for amount of warmth"). Not part of the co-op; it
/// needs nothing of it. One value, WARMTH from 0 (the port as it is) to 1 (deep candle light), a slider "Light warmth" in
/// the effects window, kept in warm-light.json in the user folder (default 0.5).
///
///   - EVERY LIGHT OF AN ITEM (candles, torches, lanterns, fires, the carried light and the magic light: UWLightColour.Toned)
///     is pulled towards CandleColour by the warmth, at its own brightness; the placed lights and the carried light are
///     built again when it changes (UWRemasterLights, UWLighting watch Version). Remastered shows this as it is.
///   - PALETTE COLOURS draws only the light's strength through the original's light table, so its lights had no colour
///     at all - the white the user saw. With warmth above 0 the light's hue colours the table's colour there too
///     (UWHallucination.hlsl, _UWWarmLight), as strongly as the warmth says; the dim light of no item (the ambient) has no
///     hue and changes nothing.
/// The lava's lights are no items' and keep their red.
/// </summary>
public static class UWWarmLight
{
    private const string FileName = "warm-light.json";

    /// <summary>The colour of full warmth: a candle's flame (about 1900 K), as its brightest channel 1.</summary>
    public static readonly Color CandleColour = new Color(1f, 0.6f, 0.28f);

    public const float DefaultWarmth = 0.5f;

    private static readonly int msWarmLightId = Shader.PropertyToID("_UWWarmLight");

    [Serializable]
    private class Stored
    {
        public float Warmth = DefaultWarmth;
    }

    private static Stored msStored;

    /// <summary>Counts the changes, for the lights that are built with the colour.</summary>
    public static int Version { get; private set; }

    public static float Warmth
    {
        get => fGet().Warmth;
        set
        {
            float lfValue = Mathf.Clamp01(Mathf.Round(value * 100f) / 100f);

            if (Mathf.Approximately(lfValue, fGet().Warmth))
                return;

            fGet().Warmth = lfValue;
            Version++;
            fApplyGlobal();
            fSave();
        }
    }

    /// <summary>A light's colour made warmer by the warmth, at the same luminance.</summary>
    public static Color Apply(Color pOColour)
    {
        float lfWarmth = Warmth;

        if (lfWarmth <= 0f)
            return pOColour;

        float lfLuminance = fLuminance(pOColour);
        Color lOWarm = CandleColour * (lfLuminance / Mathf.Max(fLuminance(CandleColour), 0.0001f));
        Color lOMixed = Color.Lerp(pOColour, lOWarm, lfWarmth);

        lOMixed *= lfLuminance / Mathf.Max(fLuminance(lOMixed), 0.0001f);
        lOMixed.a = pOColour.a;

        return lOMixed;
    }

    private static float fLuminance(Color pOColour)
    {
        return (0.2126f * pOColour.r) + (0.7152f * pOColour.g) + (0.0722f * pOColour.b);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void fStart()
    {
        fApplyGlobal();
        Debug.Log("[WarmLight] warmth " + Mathf.RoundToInt(Warmth * 100f) + " %");
    }

    private static void fApplyGlobal()
    {
        Shader.SetGlobalFloat(msWarmLightId, Warmth);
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
            Debug.LogWarning("[WarmLight] " + FileName + " could not be read, warmth " + DefaultWarmth + ": " + lOError.Message);
        }

        msStored.Warmth = Mathf.Clamp01(msStored.Warmth);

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
            Debug.LogWarning("[WarmLight] " + FileName + " could not be written: " + lOError.Message);
        }
    }
}
