using UnityEngine;
using UWDataImport.UWData;

namespace UWCoop
{
    // THE OTHER PLAYER'S LIGHT. The game lights its world from the one player's torch, lantern or spell; with two players each
    // machine drew only its own, so a player without a light walked in the dark behind one who had it (True Dark most of all).
    // Each pose carries the light its body gives (CoopProtocol.Pose.LightBrightness and LightItem); here it burns where the
    // other player stands, on the same level.
    //
    // Remastered: a point light set up as the player's own is (UWLighting.SetUpRemoteLight), flickering as the item does.
    // Palette colours: no point lights - the palette path takes it for one more source that follows the figure
    // (UWPaletteEffects.fCollectSources asks TryGet).
    public sealed class CoopRemoteLight
    {
        // Over the feet: a torch in the hand, a lantern at the belt, about as high.
        private const float Height = 30f;

        private GameObject mOObject;
        private Light mOLight;
        private UWLightFlicker mOFlicker;

        // What the light was set up for, to set it up again only when one of these changes.
        private int miSetBrightness = -1;
        private int miSetItem = -1;
        private bool mbSetRemastered;
        private int miSetRevision = -1;
        private bool mbSetUp;

        // The level of the light's brightness: 0 while there is none.
        public int Brightness { get; private set; }

        /// <summary>Where the other player's light is and how bright, for the palette path; false when there is none.</summary>
        public static bool TryGet(out Transform pOAt, out int piBrightness)
        {
            CoopRemoteLight lOLight = CoopSession.Instance != null ? CoopSession.Instance.RemoteLight : null;

            pOAt = null;
            piBrightness = 0;

            if (lOLight == null || lOLight.mOObject == null || !lOLight.mOObject.activeSelf || lOLight.Brightness <= 0)
                return false;

            pOAt = lOLight.mOObject.transform;
            piBrightness = lOLight.Brightness;

            return true;
        }

        public void Tick(CoopSession pOSession, UWLevelLoader pOLoader)
        {
            if (!pOSession.HasRemote || !pOSession.HelloOk || pOLoader == null || pOSession.Remote.Level != pOLoader.CurrentLevelIndex
                || pOSession.Remote.LightBrightness == 0)
            {
                Hide();

                return;
            }

            CoopProtocol.Pose lORemote = pOSession.Remote;

            if (mOObject == null)
            {
                mOObject = new GameObject("Other player's light");
                mOLight = mOObject.AddComponent<Light>();
                mOFlicker = mOObject.AddComponent<UWLightFlicker>();
                mbSetUp = false;
            }

            Vector3 lOFeet = pOSession.Avatar != null && pOSession.Avatar.IsShown
                ? pOSession.Avatar.transform.position
                : new Vector3(lORemote.X, lORemote.Y, lORemote.Z);

            mOObject.transform.position = lOFeet + (Vector3.up * Height);
            mOObject.SetActive(true);
            Brightness = lORemote.LightBrightness;

            bool lbRemastered = UWRenderPathHost.Mode == UnderworldRevisited.UWSettings.RenderModeEnum.Remastered;
            UnderworldRevisited.UWSettings lOSettings = UnderworldRevisited.UWSettings.Instance;
            int liRevision = lOSettings != null ? lOSettings.Revision : 0;

            if (mbSetUp && miSetBrightness == Brightness && miSetItem == lORemote.LightItem && mbSetRemastered == lbRemastered && miSetRevision == liRevision)
                return;

            if (!lbRemastered)
            {
                // The palette path has no point lights; its source follows this object.
                mOLight.enabled = false;
                mOFlicker.enabled = false;
                fRemember(lORemote, lbRemastered, liRevision);

                return;
            }

            UWLighting lOLighting = UWScene.Lighting;

            if (lOLighting == null)
                return;

            lOLighting.SetUpRemoteLight(mOLight, Brightness, lORemote.LightItem, out bool lbOpenFire);

            // Open fire flickers as a placed torch does (half of it, as the True Dark wall torches); a lantern hardly.
            float lfFlicker = 0f;
            int liItem = lORemote.LightItem;
            int liBase = UWObjectMechanics.IsLitLight(liItem) ? liItem - UWObjectMechanics.LitLightOffset : liItem;

            if (liItem > 0 && UWLightSourceTable.TryGet(liBase, out UWLightSourceTable.Row lORow))
                lfFlicker = lbOpenFire ? lORow.Flicker * (lOSettings != null ? lOSettings.RemasterFireFlicker : 0.35f) * 0.5f : lORow.Flicker;

            mOFlicker.Initialise(mOLight.intensity, lfFlicker, 0f, null, 0f, 0f);
            mOFlicker.enabled = lfFlicker > 0f;
            fRemember(lORemote, lbRemastered, liRevision);

            Debug.Log("[Coop] " + pOSession.PeerName + "'s light: level " + Brightness + (liItem > 0 ? ", object " + liItem : ", a spell") + ", range "
                + (mOLight.range / UWWorldScale.TileSize).ToString("F1") + " tiles");
        }

        private void fRemember(CoopProtocol.Pose pORemote, bool pbRemastered, int piRevision)
        {
            miSetBrightness = pORemote.LightBrightness;
            miSetItem = pORemote.LightItem;
            mbSetRemastered = pbRemastered;
            miSetRevision = piRevision;
            mbSetUp = true;
        }

        public void Hide()
        {
            Brightness = 0;

            if (mOObject != null && mOObject.activeSelf)
                mOObject.SetActive(false);
        }
    }
}
