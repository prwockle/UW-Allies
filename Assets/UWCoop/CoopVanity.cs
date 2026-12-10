using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UWDataImport.UWData;

namespace UWCoop
{
    // THE VANITY CAMERA (per user 2026-12-10: "Did we start on the vanity camera already? If not, go ahead on that"; as
    // DFU Allies has it). The vanity key (Backslash) swings the view a few steps in front of the player, turned back to
    // them, and shows the character as the other player sees it. It keeps its side of the player, so turning in place
    // shows every side; walls and closed doors pull it in. The same key puts it away.
    //
    // THE PICTURE ONLY: a camera of its own over the game's. Camera.main stays with the body, so the creatures, the traps,
    // aiming and walking go on as before (UWRemoteCamera is not used: what it shows is what the spells and clicks go by).
    // While it is out there is no hand on screen (CoopRaces.HidesHands) and no looking at or using things with the
    // pointer, which would act on what the body sees and the screen does not show. The player's light goes to the camera,
    // as with the game's own other views: left at the body, things seen from this side stood against it in black.
    //
    // (After UWRemoteCamera, which sends the light back to the body every frame it has no view of its own.)
    [DefaultExecutionOrder(100)]
    public sealed class CoopVanity : MonoBehaviour
    {
        private const float Distance = 100f;
        private const float Closest = 20f;
        private const float WallMargin = 10f;
        private const float March = 4f;

        private static CoopVanity msOOne;

        public static bool IsOn { get; private set; }

        private Camera mOCamera;
        private UniversalAdditionalCameraData mOData;
        private CoopAvatar mOFigure;
        private int miFigureLevel = -1;
        private float mfNextFigureTry;

        // Level, from the player to the camera.
        private Vector3 mODirection;

        // The vanity camera while it shows, else pOElse: for what is drawn by the way the viewer looks (the creatures' sides,
        // the original's sweep over the sprites).
        public static Camera ViewOr(Camera pOElse)
        {
            return IsOn && msOOne != null && msOOne.mOCamera != null && msOOne.mOCamera.enabled ? msOOne.mOCamera : pOElse;
        }

        // For the test and the logs.
        public static CoopAvatar Figure => msOOne != null ? msOOne.mOFigure : null;

        public static float Away { get; private set; }

        public static void Swing(int piKind)
        {
            if (IsOn && msOOne != null && msOOne.mOFigure != null)
                msOOne.mOFigure.Swing(piKind);
        }

        private void Awake()
        {
            msOOne = this;
        }

        private void OnDestroy()
        {
            Stop();

            if (msOOne == this)
                msOOne = null;
        }

        private static bool fMayShow()
        {
            CoopSession lOSession = CoopSession.Instance;
            UWControlScheme lOControls = UWControlScheme.Shared;
            UWRemoteCamera lORemote = UWRemoteCamera.Current;

            return lOSession != null && lOSession.InGame && (lORemote == null || !lORemote.IsActive) && !UWScreenUi.IsScreenMenuOpen
                && !CoopGame.IsMapOpen && (lOControls == null || !lOControls.IsConversationOpen);
        }

        public void Toggle()
        {
            if (IsOn)
            {
                Stop();

                return;
            }

            Camera lOMain = Camera.main;

            if (lOMain == null || !fMayShow())
                return;

            Vector3 lOAhead = lOMain.transform.forward;

            lOAhead.y = 0f;
            mODirection = lOAhead.sqrMagnitude > 0.0001f ? lOAhead.normalized : Vector3.forward;
            mfNextFigureTry = 0f;
            IsOn = true;
            CoopGame.Say("* Vanity camera. The same key puts it away.");
        }

        public void Stop()
        {
            IsOn = false;
            Away = 0f;

            if (mOCamera != null)
                mOCamera.enabled = false;

            if (UWScene.Lighting != null)
                UWScene.Lighting.FollowRemoteView(null);

            if (mOFigure != null)
                Destroy(mOFigure.gameObject);

            mOFigure = null;
        }

        private void Update()
        {
            CoopSession lOSession = CoopSession.Instance;
            Keyboard lOKeyboard = Keyboard.current;

            if (lOSession == null || lOKeyboard == null || !lOKeyboard[lOSession.Options.VanityKey].wasPressedThisFrame
                || lOSession.IsTyping || UWControls.IsTextEntryActive)
                return;

            Toggle();
        }

        // After the game has placed its camera for this frame.
        private void LateUpdate()
        {
            if (!IsOn)
                return;

            Camera lOMain = Camera.main;

            if (!fMayShow() || lOMain == null || !CoopGame.IsPlaying(out UWLevelLoader lOLoader) || lOLoader.CurrentLevel == null)
            {
                Stop();

                return;
            }

            Vector3 lOEye = lOMain.transform.position;
            Vector3 lOFeet = UWPlayerThrow.GetFeet(lOMain.transform);
            float lfHeight = Mathf.Max(24f, lOEye.y - lOFeet.y);

            fShowFigure(lOLoader, lOFeet, lOMain.transform.eulerAngles.y);

            Vector3 lOMiddle = new Vector3(lOEye.x, lOFeet.y + (lfHeight * 0.65f), lOEye.z);
            float lfRoom = fRoom(lOLoader, lOMiddle, mODirection, Distance);
            Vector3 lOAt = lOMiddle + (mODirection * lfRoom) + (Vector3.up * (lfHeight * 0.35f));

            lOAt.y = Mathf.Min(lOAt.y, UWWorldScale.CeilingHeight - 6f);
            Away = lfRoom;
            fSetCamera(lOMain);
            mOCamera.transform.SetPositionAndRotation(lOAt, Quaternion.LookRotation(lOMiddle - lOAt, Vector3.up));

            if (UWScene.Lighting != null)
                UWScene.Lighting.FollowRemoteView(lOAt);
        }

        // The game's camera's picture settings, every frame: the look and the window may change.
        private void fSetCamera(Camera pOMain)
        {
            if (mOCamera == null)
            {
                GameObject lOHost = new GameObject("CoopVanityCamera");

                lOHost.transform.SetParent(transform, false);
                mOCamera = lOHost.AddComponent<Camera>();
                mOCamera.CopyFrom(pOMain);
                mOCamera.ResetProjectionMatrix();
                mOData = lOHost.AddComponent<UniversalAdditionalCameraData>();
                mOData.renderType = CameraRenderType.Base;
                lOHost.tag = "Untagged";
            }

            mOCamera.depth = pOMain.depth + 1;
            mOCamera.rect = pOMain.rect;
            mOCamera.aspect = pOMain.aspect;
            mOCamera.fieldOfView = pOMain.fieldOfView;
            mOCamera.cullingMask = pOMain.cullingMask;
            mOCamera.clearFlags = pOMain.clearFlags;
            mOCamera.backgroundColor = pOMain.backgroundColor;

            UniversalAdditionalCameraData lOMainData = pOMain.GetComponent<UniversalAdditionalCameraData>();

            if (lOMainData != null)
            {
                mOData.renderPostProcessing = lOMainData.renderPostProcessing;
                mOData.antialiasing = lOMainData.antialiasing;
                mOData.renderShadows = lOMainData.renderShadows;
                mOData.requiresColorOption = lOMainData.requiresColorOption;
                mOData.requiresDepthOption = lOMainData.requiresDepthOption;
            }

            mOCamera.enabled = true;
        }

        private void fShowFigure(UWLevelLoader pOLoader, Vector3 pOFeet, float pfYaw)
        {
            CoopSession lOSession = CoopSession.Instance;
            UWPlayerVitals lOVitals = CoopGame.Vitals;
            CoopLook lOLook = lOSession.LocalLook;
            bool lbFemale = CoopGame.IsFemale;
            bool lbInvisible = lOSession.Options.Invisible || (lOVitals != null && (lOVitals.StealthBonus & UWArmourProtection.InvisibilityBit) != 0);

            // A new level, sex or look: the picture is built again.
            if (mOFigure != null && (miFigureLevel != pOLoader.CurrentLevelIndex || mOFigure.Female != lbFemale || mOFigure.Invisible != lbInvisible
                || mOFigure.Appearance == null || !mOFigure.Appearance.Same(lOLook)))
            {
                Destroy(mOFigure.gameObject);
                mOFigure = null;
            }

            if (mOFigure == null)
            {
                if (Time.unscaledTime < mfNextFigureTry)
                    return;

                mfNextFigureTry = Time.unscaledTime + 1f;
                mOFigure = CoopAvatar.Create(pOLoader, lbFemale, lOLook, lbInvisible, out string lsProblem);

                if (mOFigure == null)
                {
                    Debug.LogWarning("[Coop] vanity camera: cannot draw this player yet: " + lsProblem);

                    return;
                }

                mOFigure.name = "CoopSelfFigure";
                mOFigure.Self = true;
                miFigureLevel = pOLoader.CurrentLevelIndex;
            }

            mOFigure.Look(pfYaw);
            mOFigure.SetDowned(lOSession.Down.IsDown);
            mOFigure.Place(pOFeet, true, false);
        }

        // How far from pOFrom along pODirection the camera can stand: in open squares, above their floors, short of walls and
        // shut doors.
        private static float fRoom(UWLevelLoader pOLoader, Vector3 pOFrom, Vector3 pODirection, float pfWanted)
        {
            int liStartX = UWUnits.WorldAxisToTile(pOFrom.x);
            int liStartZ = UWUnits.WorldAxisToTile(pOFrom.z);

            for (float lfAt = March; lfAt <= pfWanted + WallMargin; lfAt += March)
            {
                if (!fOpen(pOLoader, pOFrom + (pODirection * lfAt), liStartX, liStartZ))
                    return Mathf.Max(Closest, lfAt - WallMargin);
            }

            return pfWanted;
        }

        private static bool fOpen(UWLevelLoader pOLoader, Vector3 pOAt, int piStartX, int piStartZ)
        {
            int liX = UWUnits.WorldAxisToTile(pOAt.x);
            int liZ = UWUnits.WorldAxisToTile(pOAt.z);
            UWTile lOTile = pOLoader.CurrentLevel.GetTile(liX, liZ);

            if (lOTile == null || lOTile.TileType == UWTile.TileTypeEnum.solid || lOTile.FloorHeight > pOAt.y - 4f)
                return false;

            // A diagonal square is open on the side it is named for.
            float lfEast = ((pOAt.x - UWUnits.TileCentreToWorldAxis(liX)) / UWWorldScale.TileSize) + 0.5f;
            float lfNorth = ((pOAt.z - UWUnits.TileCentreToWorldAxis(liZ)) / UWWorldScale.TileSize) + 0.5f;

            if ((lOTile.TileType == UWTile.TileTypeEnum.diagonal_ne && lfEast + lfNorth < 1f)
                || (lOTile.TileType == UWTile.TileTypeEnum.diagonal_sw && lfEast + lfNorth > 1f)
                || (lOTile.TileType == UWTile.TileTypeEnum.diagonal_se && lfEast < lfNorth)
                || (lOTile.TileType == UWTile.TileTypeEnum.diagonal_nw && lfEast > lfNorth))
                return false;

            return !lOTile.HasDoor || (liX == piStartX && liZ == piStartZ) || !fDoorShut(pOLoader, liX, liZ);
        }

        // Items 0x140-0x147 are the shut doors (0x148-0x14F the open ones).
        private static bool fDoorShut(UWLevelLoader pOLoader, int piX, int piZ)
        {
            foreach (UWEntityInfo lOEntity in pOLoader.GetWorldEntities())
            {
                if (lOEntity == null || lOEntity.ObjectData == null || lOEntity.ObjectData.ID < 0x140 || lOEntity.ObjectData.ID > 0x147)
                    continue;

                if (UWUnits.WorldAxisToTile(lOEntity.transform.position.x) == piX && UWUnits.WorldAxisToTile(lOEntity.transform.position.z) == piZ)
                    return true;
            }

            return false;
        }
    }
}
