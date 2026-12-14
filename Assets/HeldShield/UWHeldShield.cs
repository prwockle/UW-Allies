using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UWDataImport.UWData;

// THE HELD SHIELD, a mod of this fork (per user 2026-12-11: "Hold shield when equipped"; DFU's Shield Widget is the model): the
// shield the character wears in the shield hand is drawn in the first-person view, at the lower left, as the weapon is drawn at
// the lower right. The game has no picture of a held shield, so what it draws is the shield's own inventory picture, each of its
// pixels a whole number of the view's pixels (the scale that fits the view's height, never a fraction: the pixels stay one size).
// With the weapon drawn (the attack stance) the shield is raised before the body; sheathed, it hangs low with only its top in
// view. It follows the walking sway against the weapon's, and goes with the weapon's view, in the classic frame of both games and
// in the modern interface. Nothing travels over the wire: it is the player's own view.
//
// The helper here knows which shield, its picture and how big and how high it stands; each of the three views (UWClassicHud,
// UWGameScreenUw2, UWModernWeaponView) places an image with it, marked `Co-op:`. The switch is in the Graphics window, kept in
// held-shield.json; at once.
public static class UWHeldShield
{
    private const string FileName = "held-shield.json";

    // The shield's height as a part of the view's, and the room it keeps off the view's left edge, in the original's pixels.
    private const float HeightOfView = 0.42f;
    private const float EdgeGap = 5f;

    // How much of the shield hangs below the view's bottom raised, and sheathed (of its height).
    private const float RaisedSink = 0.06f;
    private const float LoweredSink = 0.62f;

    // The lift's speed: the whole way in this many seconds.
    private const float LiftSeconds = 0.18f;

    [Serializable]
    private class Stored
    {
        public bool On = true;
    }

    // What a view draws: the picture and where, in the original's pixels measured from the view's lower left (x to the right, y up).
    public struct Pose
    {
        public bool Shown;
        public Texture2D Picture;
        public UWTexture Source;
        public int ObjectId;
        public float Left;
        public float Bottom;
        public float Width;
        public float Height;

        // Screen pixels to one pixel of the icon (a whole number).
        public float TexelScreen;
    }

    private static Stored msStored;
    private static readonly Dictionary<UWTexture, Texture2D> msOPictures = new Dictionary<UWTexture, Texture2D>();

    // Counted for the test: how many frames drew a shield.
    public static int Frames;

    public static bool Enabled
    {
        get => fGet().On;
        set
        {
            if (value == fGet().On)
                return;

            fGet().On = value;
            fSave();
            Debug.Log("[HeldShield] held shield " + (value ? "on" : "off"));
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void fStart()
    {
        Debug.Log("[HeldShield] held shield " + (Enabled ? "on" : "off"));
    }

    // The shield worn in the shield hand, or null.
    public static UWObject WornShield(Func<UWArmorItemMap.BodySlot, UWObject> pFEquipped, bool pbLeftHanded)
    {
        if (!Enabled || pFEquipped == null)
            return null;

        UWObject lOItem = pFEquipped(UWArmourProtection.GetShieldSlot(pbLeftHanded));

        return lOItem != null && UWPlayerCritterRow.IsShield(lOItem.ID) ? lOItem : null;
    }

    // One view's lift: 0 hanging low, 1 raised; moves toward the stance as time goes.
    public sealed class Lift
    {
        private float mfNow;
        private bool mbSet;

        public float Step(bool pbRaised, float pfSeconds)
        {
            float lfTarget = pbRaised ? 1f : 0f;

            if (!mbSet)
            {
                mfNow = lfTarget;
                mbSet = true;
            }

            mfNow = Mathf.MoveTowards(mfNow, lfTarget, pfSeconds / LiftSeconds);

            return mfNow;
        }
    }

    // The pose of the shield for a view pfViewHeight original pixels high, drawn at pfScreenPerUnit screen pixels to a unit;
    // pfLift is the Lift's value, pfSway the walking sway in original pixels (to the right). Each pixel of the icon is a whole
    // number of screen pixels, so the sizes are what a whole number of them makes, in the view's units.
    public static Pose PoseFor(Func<UWArmorItemMap.BodySlot, UWObject> pFEquipped, bool pbLeftHanded, UWTextures pOTextures, FilterMode peFilter,
        float pfViewHeight, float pfScreenPerUnit, float pfLift, float pfSway)
    {
        Pose lOPose = default;
        UWObject lOShield = WornShield(pFEquipped, pbLeftHanded);

        if (lOShield == null || pOTextures == null)
            return lOPose;

        UWTexture lOSource = pOTextures.GetTextureByType(UWTexture.TextureTypes.OBJECTS, lOShield.ID);

        if (lOSource == null)
            return lOPose;

        Texture2D lOPicture = fPicture(lOSource, peFilter);

        if (lOPicture == null)
            return lOPose;

        float lfHeight = lOPicture.height;
        float lfWidth = lOPicture.width;
        float lfScreen = Mathf.Max(0.01f, pfScreenPerUnit);

        // The icon's pixel as large as the wanted height asks, rounded to a whole number of screen pixels (at least one).
        float lfTexel = Mathf.Max(1f, Mathf.Round(pfViewHeight * HeightOfView * lfScreen / lfHeight));
        float lfSink = Mathf.Lerp(LoweredSink, RaisedSink, Mathf.Clamp01(pfLift));

        lOPose.Shown = true;
        lOPose.Picture = lOPicture;
        lOPose.Source = lOSource;
        lOPose.ObjectId = lOShield.ID;
        lOPose.Width = lfWidth * lfTexel / lfScreen;
        lOPose.Height = lfHeight * lfTexel / lfScreen;
        lOPose.TexelScreen = lfTexel;
        lOPose.Left = EdgeGap + pfSway;
        lOPose.Bottom = -lOPose.Height * lfSink;
        Frames++;

        return lOPose;
    }

    private static Texture2D fPicture(UWTexture pOSource, FilterMode peFilter)
    {
        return UWIconCache.Texture(pOSource, peFilter);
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
            Debug.LogWarning("[HeldShield] " + FileName + " could not be read, left on: " + lOError.Message);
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
            Debug.LogWarning("[HeldShield] " + FileName + " could not be written: " + lOError.Message);
        }
    }
}
