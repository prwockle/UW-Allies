using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnderworldRevisited.Build;
using UWDataImport;
using UWDataImport.UWData;

namespace UWCoop
{
    // The other player, drawn with a creature's pictures by the game's own UWCritterAnimator on a body with no brain,
    // no hit points and no collider. The animator is driven from outside (UWCritterAnimator.CoopDrive): the player's
    // facing, and standing or walking by how fast the body moves.
    //
    // Pictures: the original has none for the player, so a creature's pictures stand in - the one the player chose
    // (CoopLook, in its colours and size, either game's: CoopOtherGame), else the race's usual figure (CoopLook.FigureOf). The second game's
    // animator draws what a creature's record holds (sequence, frame, facing), so there the figure has a record of its
    // own that belongs to no level.
    //
    // The animator wants the loader's two billboard materials, which are private; read by reflection.
    public sealed class CoopAvatar : MonoBehaviour
    {
        private const int SpriteLayer = 8;

        // The second game's sequences (UWCritterVariantUw2).
        private const int Uw2Standing = 0;
        private const int Uw2Walking = 1;
        private const int Uw2Dying = 7;
        private const int Uw2FirstAttack = 3;
        private const int Uw2Cast = 6;
        private const int Uw2RecordBytes = 19;

        private const float WalkFramesPerSecond = 4f;

        // A swing plays its pictures at this pace for this long (the creatures' own attack pictures: a few to a slot).
        private const float SwingFramesPerSecond = 8f;
        private const float SwingSeconds = 0.55f;
        private const float StartWalkSpeed = 12f;
        private const float StopWalkSeconds = 0.25f;

        // The other player's footsteps, as DFU Allies shares the players' sounds: the game's two step sounds (SOUNDS.DAT 1 and 2)
        // in turn at the figure while it walks, as loud as the original's attenuation leaves them at that distance
        // (UWAudioService.PlayEffectAt). About the original's walking pace.
        private const float StepSeconds = 0.45f;

        private static readonly string[] FallbackNames = { "fighter", "outcast", "knight", "warrior", "goblin" };

        private MeshRenderer mORenderer;
        private UWCritterAnimator mOAnimator;
        private Vector3 mOTarget;
        private Vector3 mOLastPosition;
        private bool mbHasPosition;
        private float mfYaw;
        private bool mbWalking;
        private float mfStopped;
        private float mfWalkClock;
        private float mfNextStep;
        private bool mbStepToggle;
        private bool mbDowned;
        private float mfDownedAt;
        private float mfSwingAt = -100f;
        private int miSwingKind;
        private UWNpc mORecordUw2;
        private UWCritterArtUw2 mOArtUw2;
        private int miMapUw2;

        public int ObjectId { get; private set; } = -1;

        public string ObjectName { get; private set; } = string.Empty;

        public bool Female { get; private set; }

        // Drawn as a ghost: the other player is invisible.
        public bool Invisible { get; private set; }

        public bool HasPicture { get; private set; }

        // This player's own figure for the vanity camera (CoopVanity): it stands exactly where they are, and its steps are
        // not sounded (the game sounds them).
        public bool Self { get; set; }

        public bool IsWalking => mbWalking;

        // The other player's swings, shots and casts seen (the tests count them).
        public int SwingsSeen { get; private set; }

        public bool IsSwinging => Time.unscaledTime - mfSwingAt < SwingSeconds;

        // The other player began a swing (0 slash, 1 bash, 2 stab, 3 missile launched, 4 spell cast): the figure plays the attack
        // pictures once.
        public void Swing(int piKind)
        {
            if (mbDowned)
                return;

            mfSwingAt = Time.unscaledTime;
            miSwingKind = piKind;
            SwingsSeen++;
        }

        // How many steps were sounded, for the logs.
        public int StepsSounded { get; private set; }

        // The look it was made in (null: the usual figure).
        public CoopLook Appearance { get; private set; }

        // The recoloured pictures are kept by the animator's cache under a number of their own (from 1; up to 63 in a
        // run): the same colours, the same number.
        private static readonly Dictionary<string, int> msRecolourNumbers = new Dictionary<string, int>();

        private static int fRecolourNumber(byte[] pyMap, string psColours)
        {
            if (pyMap == null && string.IsNullOrEmpty(psColours))
                return 0;

            string lsKey = (pyMap != null ? System.Convert.ToBase64String(pyMap) : string.Empty) + "/" + psColours;

            if (!msRecolourNumbers.TryGetValue(lsKey, out int liNumber))
            {
                liNumber = msRecolourNumbers.Count + 1;

                if (liNumber > 63)
                {
                    Debug.LogWarning("[Coop] more than 63 sets of colours in one run: the figure keeps its own colours");

                    return -1;
                }

                msRecolourNumbers[lsKey] = liNumber;
            }

            return liNumber;
        }

        public static CoopAvatar Create(UWLevelLoader pOLoader, bool pbFemale, CoopLook pOLook, bool pbInvisible, out string psProblem)
        {
            psProblem = null;

            DataImport lOData = pOLoader != null ? pOLoader.UWDataImporter : null;
            bool lbSecond = CoopGame.IsUw2;
            UWCritterArtUw2 lOArt = lbSecond && lOData != null && lOData.GameData != null ? lOData.GameData.CritterArtUw2 : null;

            if (lbSecond ? lOArt == null || !lOArt.IsLoaded : lOData == null || lOData.CritterAnimations == null || !lOData.CritterAnimations.IsLoaded)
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

            // The figure: the chosen one, else the race's usual one (CoopLook.FigureOf) - the other game's creatures from its
            // files (CoopOtherGame), this game's usual man or woman lending the sorting radius; without those files the
            // usual man or woman.
            int liObjectId = CoopLook.FigureOf(lOData, lbSecond, pOLook, pbFemale);
            bool lbOther = CoopLook.IsOtherGame(liObjectId);
            int liId = liObjectId & 0xFF;
            int liRadiusId = lbOther ? CoopLook.DefaultObjectId(lbSecond, pbFemale) : liId;
            byte[] lyPort = lbOther ? CoopOtherGame.PortMap(lOData.Palettes.GetPalette(0)) : null;
            UWCritterAnimations lOFirstArt = lbOther && lbSecond ? CoopOtherGame.FirstArt : null;
            UWCritterArtUw2 lOSecondArt = lbOther && !lbSecond ? CoopOtherGame.SecondArt : null;

            if (lbOther && (lyPort == null || (lOFirstArt == null && lOSecondArt == null)))
            {
                Debug.LogWarning("[Coop] the other game's creature 0x" + liId.ToString("X2") + " could not be read; the usual figure stands in");
                lbOther = false;
                lOFirstArt = null;
                lOSecondArt = null;
                liId = liRadiusId = CoopLook.DefaultObjectId(lbSecond, pbFemale);
            }

            if (lbOther)
            {
                // (Its pictures are the other game's: liRadiusId only lends the sorting radius.)
            }
            else if (lbSecond)
            {
                if (lOArt.MapOf(liId - UWCritterAnimations.NpcFirstObjectId) == UWCritterArtUw2.NoMap)
                    liId = liRadiusId = -1;
            }
            else if (lOData.CritterAnimations.GetAnimationForObject(liId) < 0)
            {
                liId = liRadiusId = fFallbackObjectId(lOData);
            }

            if (liId < 0)
            {
                psProblem = "no creature with a picture found";

                return null;
            }

            GameObject lOBody = new GameObject("CoopRemotePlayer");

            lOBody.layer = SpriteLayer;
            lOBody.AddComponent<MeshFilter>();
            lOBody.AddComponent<MeshRenderer>();

            CoopAvatar lOAvatar = lOBody.AddComponent<CoopAvatar>();

            lOAvatar.ObjectId = liId;
            lOAvatar.ObjectName = lbOther ? UWText.ObjectName(CoopOtherGame.Data, liId) + " (" + CoopOtherGame.Name + ")" : UWText.ObjectName(lOData, liId);
            lOAvatar.Female = pbFemale;
            lOAvatar.Invisible = pbInvisible;
            lOAvatar.Appearance = pOLook != null ? pOLook.Copy() : null;
            lOAvatar.mORenderer = lOBody.GetComponent<MeshRenderer>();
            lOAvatar.mOAnimator = lOBody.AddComponent<UWCritterAnimator>();

            // Invisible: the game's own see-through colours instead (CoopLook.Ghost), as its ghosts are drawn.
            byte[] lyRecolour = pbInvisible ? CoopLook.Ghost(lOData, lOData.Palettes.GetPalette(0)) : null;
            float lfSize = CoopLook.SizeFactor(pOLook != null ? pOLook.Size : CoopLook.SizeAverage);

            // The other game's colours onto this palette first, then the ghost's; its size against this
            // game's man as against its own.
            if (lbOther)
            {
                lyRecolour = CoopOtherGame.Then(lyPort, lyRecolour) ?? lyPort;
                lfSize *= CoopOtherGame.Scale;
            }

            // The player's own colours (CoopColours), part by part over the figure's pixels; a ghost has none.
            UWCritterPaint lOPaint = pbInvisible || pOLook == null ? null
                : CoopColours.PaintFor(lOData, lbSecond, lbOther ? liId | CoopLook.OtherGame : liId, pOLook.Colours, false);
            int liNumber = fRecolourNumber(lyRecolour, lOPaint != null ? pOLook.ColourKey() : null);

            lOAvatar.mOAnimator.CoopAppearance(liNumber > 0 ? lyRecolour : null, liNumber, lfSize, liNumber > 0 ? lOPaint : null);

            if (lOFirstArt != null)
            {
                lOAvatar.mOAnimator.CoopInitialiseForeign(lOData, lOFirstArt, liId, liRadiusId, lOOpaque, lOTranslucent);
            }
            else if (lOSecondArt != null)
            {
                // The second game's creature in the first game: played from a record of its own as in the second game.
                lOAvatar.mOArtUw2 = lOSecondArt;
                lOAvatar.miMapUw2 = lOSecondArt.MapOf(liId - UWCritterAnimations.NpcFirstObjectId);
                lOAvatar.mORecordUw2 = new UWNpc((ushort)liId) { RawNpcBytes = new byte[Uw2RecordBytes] };
                lOAvatar.mOAnimator.CoopDrive(0);
                lOAvatar.mOAnimator.CoopInitialiseForeignUw2(lOData, lOSecondArt, lOAvatar.mORecordUw2, liRadiusId, lOOpaque, lOTranslucent);
            }
            else if (lbSecond)
            {
                lOAvatar.mOArtUw2 = lOArt;
                lOAvatar.miMapUw2 = lOArt.MapOf(liId - UWCritterAnimations.NpcFirstObjectId);
                lOAvatar.mORecordUw2 = new UWNpc((ushort)liId) { RawNpcBytes = new byte[Uw2RecordBytes] };
                lOAvatar.mOAnimator.CoopDrive(0);
                lOAvatar.mOAnimator.InitialiseUw2(lOData, lOAvatar.mORecordUw2, lOOpaque, lOTranslucent);
            }
            else
            {
                lOAvatar.mOAnimator.Initialise(lOData, liId, lOOpaque, lOTranslucent);
            }

            lOAvatar.mOAnimator.CoopDrive(0);
            lOAvatar.HasPicture = lOAvatar.mORenderer.sharedMaterial != null && lOBody.GetComponent<MeshFilter>().sharedMesh != null;
            lOAvatar.mORenderer.enabled = false;

            // Under the level object, where the render paths look for pictures to swap, and announced to the active
            // path: anything made after the level was built is not drawn by the Palette mode otherwise.
            lOBody.transform.SetParent(pOLoader.transform, true);

            UWRenderPathHost lOPaths = pOLoader.GetComponent<UWRenderPathHost>();

            if (lOPaths != null)
                lOPaths.OnObjectSpawned(lOBody);

            return lOAvatar;
        }

        // Where the other player stands; short moves are smoothed, long ones snap.
        public void Place(Vector3 pOFeet, bool pbVisible, bool pbSnap)
        {
            mOTarget = pOFeet;

            if (!mbHasPosition || pbSnap || (transform.position - pOFeet).sqrMagnitude > UWWorldScale.TileSize * UWWorldScale.TileSize * 9f)
            {
                transform.position = pOFeet;
                mOLastPosition = pOFeet;
                mbHasPosition = true;
            }

            if (mORenderer != null)
                mORenderer.enabled = pbVisible && HasPicture;
        }

        // The way the other player's view points, in degrees.
        public void Look(float pfYawDegrees)
        {
            mfYaw = pfYawDegrees;
        }

        // Down: lies on the floor in the creature's death pictures, until they are up again.
        public void SetDowned(bool pbDowned)
        {
            if (pbDowned && !mbDowned)
                mfDownedAt = Time.unscaledTime;

            mbDowned = pbDowned;
        }

        public bool IsDowned => mbDowned;

        public void Hide()
        {
            if (mORenderer != null)
                mORenderer.enabled = false;
        }

        public bool IsDrawn => mORenderer != null && mORenderer.enabled && mORenderer.isVisible;

        public bool IsShown => mORenderer != null && mORenderer.enabled;

        // The top middle of the figure as drawn, while it is (the call's flare stands over it).
        public bool TryGetTop(out Vector3 pOTop)
        {
            pOTop = default;

            if (!IsShown)
                return false;

            Bounds lOBounds = mORenderer.bounds;

            pOTop = new Vector3(lOBounds.center.x, lOBounds.max.y, lOBounds.center.z);

            return true;
        }

        // What the figure is doing right now, for the logs.
        public string Motion()
        {
            return (mbDowned ? "down" : IsSwinging ? "swinging (kind " + miSwingKind + ")" : mbWalking ? "walking" : "standing") + ", facing " + UWHeadings.DegreesToEighth(mfYaw) + "/8 (yaw " + mfYaw.ToString("F0")
                + "), frame " + (mbWalking ? (Mathf.FloorToInt(mfWalkClock * WalkFramesPerSecond) & 3).ToString() : "0") + ", " + StepsSounded + " steps sounded";
        }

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

            float lfDelta = Time.unscaledDeltaTime;
            float lfBlend = 1f - Mathf.Exp(-12f * lfDelta);

            transform.position = Self ? mOTarget : Vector3.Lerp(transform.position, mOTarget, lfBlend);

            if (mOAnimator == null || mORenderer == null || !mORenderer.enabled || lfDelta <= 0f)
            {
                mOLastPosition = transform.position;

                return;
            }

            float lfSpeed = Vector2.Distance(new Vector2(transform.position.x, transform.position.z), new Vector2(mOLastPosition.x, mOLastPosition.z)) / lfDelta;

            mOLastPosition = transform.position;

            if (mbDowned)
            {
                // The death pictures play once and the last one stays.
                mbWalking = false;
                fShow(UWCritterBrain.AnimDying, Mathf.FloorToInt((Time.unscaledTime - mfDownedAt) * WalkFramesPerSecond));

                return;
            }

            if (IsSwinging)
            {
                fShow(fSwingAnimation(), Mathf.FloorToInt((Time.unscaledTime - mfSwingAt) * SwingFramesPerSecond));

                return;
            }

            if (lfSpeed > StartWalkSpeed)
            {
                mbWalking = true;
                mfStopped = 0f;
            }
            else
            {
                mfStopped += lfDelta;

                if (mfStopped > StopWalkSeconds)
                    mbWalking = false;
            }

            if (mbWalking)
            {
                mfWalkClock += lfDelta;

                if (!Self && Time.unscaledTime >= mfNextStep)
                {
                    mfNextStep = Time.unscaledTime + StepSeconds;
                    UWAudioService.PlayEffectAt(mbStepToggle ? UWSoundEffectId.FootstepA : UWSoundEffectId.FootstepB, transform.position);
                    mbStepToggle = !mbStepToggle;
                    StepsSounded++;
                }

                fShow(UWCritterBrain.AnimWalking, Mathf.FloorToInt(mfWalkClock * WalkFramesPerSecond));
            }
            else
            {
                mfWalkClock = 0f;
                fShow(UWCritterBrain.AnimStanding, 0);
            }
        }

        // The first game's animation slot of the swing: the bash, slash and thrust pages 1-3, the missile page 5, the spell page 0x0D.
        private int fSwingAnimation()
        {
            switch (miSwingKind)
            {
                case 0:
                    return UWCritterAnimations.SlotAttackSlash;
                case 2:
                    return UWCritterAnimations.SlotAttackThrust;
                case 3:
                    return UWCritterBrain.AnimMissile;
                case 4:
                    return UWCritterBrain.AnimSpell;
                default:
                    return UWCritterAnimations.SlotAttackBash;
            }
        }

        // The creature's own numbering: facing in eighths, 0 north and clockwise; the first game's animation 0x20
        // standing, 0x2C walking, 0x0C dying. The frame counts on: walking comes round, dying stays on its last.
        private void fShow(int piAnimation, int piFrame)
        {
            int liFacing = UWHeadings.DegreesToEighth(mfYaw);

            mOAnimator.CoopDrive(liFacing);

            if (mORecordUw2 == null)
            {
                mOAnimator.ShowMotion(piAnimation, piAnimation == UWCritterBrain.AnimWalking ? piFrame & 3 : piFrame);

                return;
            }

            int liSequence = piAnimation == UWCritterBrain.AnimWalking ? Uw2Walking : piAnimation == UWCritterBrain.AnimDying ? Uw2Dying : Uw2Standing;
            bool lbOnce = liSequence == Uw2Dying;

            if (IsSwinging && !mbDowned && piAnimation != UWCritterBrain.AnimStanding && piAnimation != UWCritterBrain.AnimWalking)
            {
                // The second game's attack sequences 3-5 (a bash, a slash, a thrust or a shot) and 6 (a cast), played once.
                liSequence = miSwingKind == 4 ? Uw2Cast : Uw2FirstAttack + (miSwingKind == 0 ? 1 : miSwingKind == 2 ? 2 : 0);
                lbOnce = true;
            }

            int liLength = Mathf.Clamp(mOArtUw2.SequenceLength(miMapUw2, liSequence), 1, 16);
            int liFrame = lbOnce ? Mathf.Min(piFrame, liLength - 1) : piFrame % liLength;
            byte[] lyRecord = mORecordUw2.RawNpcBytes;

            mORecordUw2.Heading = (ushort)liFacing;
            lyRecord[UWNpcRecordCodec.AnimationByte] = (byte)((lyRecord[UWNpcRecordCodec.AnimationByte] & ~UWNpcRecordCodec.AnimationMask) | liSequence);
            UWBinary.Write16(lyRecord, UWNpcRecordCodec.GoalWord, liFrame << 12);
        }

        private static int fFallbackObjectId(DataImport pOData)
        {
            foreach (string lsWanted in FallbackNames)
            {
                for (int liId = 0x40; liId < 0x80; liId++)
                {
                    string lsName = UWText.ObjectName(pOData, liId);

                    if (!string.IsNullOrEmpty(lsName) && lsName.ToLowerInvariant().Contains(lsWanted) && pOData.CritterAnimations.GetAnimationForObject(liId) >= 0)
                        return liId;
                }
            }

            for (int liId = 0x40; liId < 0x80; liId++)
            {
                if (pOData.CritterAnimations.GetAnimationForObject(liId) >= 0)
                    return liId;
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
