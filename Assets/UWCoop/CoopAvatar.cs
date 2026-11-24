using System;
using System.Reflection;
using UnityEngine;
using UWDataImport;
using UWDataImport.UWData;

namespace UWCoop
{
    /// <summary>
    /// The other player as the game draws a creature: a billboard of one of the game's own creature
    /// pictures, made by the game's own UWCritterAnimator on a body with no brain, no hit points and no
    /// collider (the way the Ethereal Void's creatures are made, but they stand still).
    ///
    /// WHICH PICTURE: the original has no picture of the player, so this borrows a human creature's -
    /// the first of "fighter", "outcast", "knight", "warrior", "goblin" the game's own names know
    /// (CoopSession logs which). It always shows its front: the animator picks the side from the
    /// creature's facing and this body has none yet (a later step feeds the remote yaw in).
    ///
    /// The animator wants the level loader's two billboard materials, which are private fields; they
    /// are read by reflection here (the only such reach into the port besides the auto-start of the
    /// tests) - a public getter on UWLevelLoader would replace it.
    /// </summary>
    public sealed class CoopAvatar : MonoBehaviour
    {
        /// <summary>The layer the game puts its sprites on (UWObjectSpawner.SpriteLayer).</summary>
        private const int SpriteLayer = 8;

        private static readonly string[] PreferredNames = { "fighter", "outcast", "knight", "warrior", "goblin" };

        private MeshRenderer mORenderer;
        private Vector3 mOTarget;
        private bool mbHasPosition;

        public int ObjectId { get; private set; } = -1;

        public string ObjectName { get; private set; } = string.Empty;

        /// <summary>Whether the picture could be built; false leaves an empty body that never shows.</summary>
        public bool HasPicture { get; private set; }

        public static CoopAvatar Create(UWLevelLoader pOLoader, out string psProblem)
        {
            psProblem = null;

            DataImport lOData = pOLoader != null ? pOLoader.UWDataImporter : null;

            if (lOData == null || lOData.CritterAnimations == null || !lOData.CritterAnimations.IsLoaded)
            {
                psProblem = "the creature pictures are not loaded yet";

                return null;
            }

            Material lOOpaque = fReadMaterial(pOLoader, "mOBillboardMaterial");
            Material lOTranslucent = fReadMaterial(pOLoader, "mOTranslucentBillboardMaterial");

            if (lOOpaque == null)
            {
                psProblem = "the loader's billboard material is not there";

                return null;
            }

            int liObjectId = fPickObjectId(lOData, out string lsName);

            if (liObjectId < 0)
            {
                psProblem = "no creature with a picture found";

                return null;
            }

            GameObject lOBody = new GameObject("CoopRemotePlayer");

            lOBody.layer = SpriteLayer;
            lOBody.AddComponent<MeshFilter>();
            lOBody.AddComponent<MeshRenderer>();

            CoopAvatar lOAvatar = lOBody.AddComponent<CoopAvatar>();

            lOAvatar.ObjectId = liObjectId;
            lOAvatar.ObjectName = lsName;
            lOAvatar.mORenderer = lOBody.GetComponent<MeshRenderer>();
            lOBody.AddComponent<UWCritterAnimator>().Initialise(lOData, liObjectId, lOOpaque, lOTranslucent);
            lOAvatar.HasPicture = lOAvatar.mORenderer.sharedMaterial != null && lOBody.GetComponent<MeshFilter>().sharedMesh != null;
            lOAvatar.mORenderer.enabled = false;

            // Under the level object, where the render paths look for pictures to swap, and announced to
            // the active path: anything made after the level was built stays on the URP material - and
            // invisible in the Palette mode, which draws only what it has swapped (UWPaletteRenderPath.OnObjectSpawned).
            lOBody.transform.SetParent(pOLoader.transform, true);

            UWRenderPathHost lOPaths = pOLoader.GetComponent<UWRenderPathHost>();

            if (lOPaths != null)
                lOPaths.OnObjectSpawned(lOBody);

            return lOAvatar;
        }

        /// <summary>Puts the body at the other player's feet; smooths short moves, snaps long ones.</summary>
        public void Place(Vector3 pOFeet, bool pbVisible, bool pbSnap)
        {
            mOTarget = pOFeet;

            if (!mbHasPosition || pbSnap || (transform.position - pOFeet).sqrMagnitude > UWWorldScale.TileSize * UWWorldScale.TileSize * 9f)
            {
                transform.position = pOFeet;
                mbHasPosition = true;
            }

            if (mORenderer != null)
                mORenderer.enabled = pbVisible && HasPicture;
        }

        public void Hide()
        {
            if (mORenderer != null)
                mORenderer.enabled = false;
        }

        /// <summary>Whether a camera is drawing it right now (Unity's own isVisible).</summary>
        public bool IsDrawn => mORenderer != null && mORenderer.enabled && mORenderer.isVisible;

        public bool IsShown => mORenderer != null && mORenderer.enabled;

        /// <summary>Where it stands and what the cameras make of it - for the log when a picture is missing.</summary>
        public string Describe()
        {
            if (mORenderer == null)
                return "no renderer";

            Camera lOCamera = Camera.main;
            string lsView = "no main camera";

            if (lOCamera != null)
            {
                bool lbFrustum = GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(lOCamera), mORenderer.bounds);
                bool lbMask = (lOCamera.cullingMask & (1 << gameObject.layer)) != 0;

                lsView = (lbFrustum ? "inside the frustum" : "outside the frustum") + ", camera mask " + (lbMask ? "has" : "LACKS") + " layer "
                    + gameObject.layer + ", " + Vector3.Distance(lOCamera.transform.position, transform.position).ToString("F0") + " units away";
            }

            Material lOMaterial = mORenderer.sharedMaterial;

            return "at " + transform.position + ", bounds " + mORenderer.bounds.size + ", enabled=" + mORenderer.enabled
                + ", isVisible=" + mORenderer.isVisible + ", " + lsView + ", material "
                + (lOMaterial != null ? lOMaterial.name + " / " + lOMaterial.shader.name : "none");
        }

        private void Update()
        {
            if (!mbHasPosition)
                return;

            // About 12 per second of catching up: smooth at the 15 poses a second that arrive.
            float lfBlend = 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime);

            transform.position = Vector3.Lerp(transform.position, mOTarget, lfBlend);
        }

        private static int fPickObjectId(DataImport pOData, out string psName)
        {
            psName = string.Empty;

            foreach (string lsWanted in PreferredNames)
            {
                for (int liId = 0x40; liId < 0x80; liId++)
                {
                    string lsName = UWText.ObjectName(pOData, liId);

                    if (!string.IsNullOrEmpty(lsName) && lsName.ToLowerInvariant().Contains(lsWanted)
                        && pOData.CritterAnimations.GetAnimationForObject(liId) >= 0)
                    {
                        psName = lsName;

                        return liId;
                    }
                }
            }

            for (int liId = 0x40; liId < 0x80; liId++)
            {
                if (pOData.CritterAnimations.GetAnimationForObject(liId) >= 0)
                {
                    psName = UWText.ObjectName(pOData, liId);

                    return liId;
                }
            }

            return -1;
        }

        private static Material fReadMaterial(UWLevelLoader pOLoader, string psField)
        {
            FieldInfo lOField = typeof(UWLevelLoader).GetField(psField, BindingFlags.Instance | BindingFlags.NonPublic);

            return lOField != null ? lOField.GetValue(pOLoader) as Material : null;
        }
    }
}
