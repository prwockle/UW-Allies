using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UWDataImport;
using UWDataImport.Presentation;
using UWDataImport.UWData;

namespace UWCoop
{
    // One of the others as the party panel shows them.
    public sealed class CoopPartyMember
    {
        public string Name = string.Empty;

        // The last pose that came.
        public CoopProtocol.Pose Pose;

        // Poses come (the other is in the dungeon); without, the last ones known stay, the face grey.
        public bool Here;

        // On this player's level.
        public bool SameLevel;
    }

    // THE PARTY PANEL, as DFU Allies' status boxes: for each other player, top left in the 3D view, their face from
    // HEADS.GR at its own size (the conversation's), under it health and mana in the flasks' colours (health green while
    // poisoned, as the game's flask turns), beside it the name, a word of state and the picture of what their weapon hand
    // holds (none for bare hands) - lit while they fight, dim otherwise. A face pulses red while that player is down and
    // is grey while they are away (menu, loading). With the pointer on a face, a card: class and level, health and mana in
    // numbers, what is in hand. All text in the game's font (CoopHud).
    public sealed class CoopPartyPanel
    {
        private const int FaceSize = 34;
        private const int BarWidth = FaceSize;
        private const int BarHeight = 2;
        private const int HealthTop = FaceSize + 1;
        private const int ManaTop = HealthTop + BarHeight + 1;
        private const int BoxHeight = ManaTop + BarHeight;

        // From a box's top to the status lines under the panel.
        private const int PanelHeight = BoxHeight + 3;
        private const int ColumnGap = 3;
        private const int BoxGap = 6;
        private const int LineHeight = 8;

        private static readonly Color32 HealthRed = new Color32(204, 32, 24, 255);
        private static readonly Color32 PoisonGreen = new Color32(48, 172, 52, 255);
        private static readonly Color32 ManaBlue = new Color32(64, 104, 232, 255);
        private static readonly Color32 Track = new Color32(56, 52, 48, 255);
        private static readonly Color32 Backing = new Color32(0, 0, 0, 200);
        private static readonly Color Away = new Color(0.45f, 0.45f, 0.45f, 1f);
        private static readonly Color DownRed = new Color(1f, 0.22f, 0.18f, 1f);

        private sealed class Box
        {
            public RawImage Back;
            public RawImage Face;
            public RawImage HealthTrack;
            public RawImage Health;
            public RawImage ManaTrack;
            public RawImage Mana;
            public RawImage Weapon;
            public CoopHud.Line Name;
            public CoopHud.Line State;
            public string Logged;
        }

        private readonly RectTransform mOFrame;
        private readonly List<Box> mOBoxes = new List<Box>();
        private readonly RawImage mOCardBack;
        private readonly CoopHud.Line mOCard;

        // Pictures made from the game's files, per face and per object; forgotten when the data is another (a game switch).
        private readonly Dictionary<int, Texture2D> mOFaces = new Dictionary<int, Texture2D>();
        private readonly Dictionary<int, Texture2D> mOObjects = new Dictionary<int, Texture2D>();
        private DataImport mOData;

        public bool CardShown { get; private set; }

        // A test run's: the first member's card shows as with the pointer on the face (CoopTest, -coop-party).
        public static bool CardForTest;

        public CoopPartyPanel(RectTransform pOFrame)
        {
            mOFrame = pOFrame;

            // Over the boxes, made after them.
            mOCardBack = CoopHud.MakeImage(pOFrame, "PartyCardBack");
            mOCard = CoopHud.MakeLine(pOFrame, "PartyCard");
            mOCardBack.texture = Texture2D.whiteTexture;
            mOCardBack.color = Backing;
        }

        // Draws the members; the height it takes from the status top (0 for none).
        public int Show(UWLevelLoader pOLoader, UWFont pOFont, IReadOnlyList<CoopPartyMember> pOMembers)
        {
            DataImport lOData = pOLoader != null ? pOLoader.UWDataImporter : null;

            if (lOData != mOData)
            {
                fForgetPictures();
                mOData = lOData;
            }

            int liCount = pOMembers != null && lOData != null ? pOMembers.Count : 0;
            int liLeft = CoopHud.StatusLeft;
            int liTop = CoopHud.StatusTop;
            CoopPartyMember lOPointed = null;
            int liPointedLeft = 0;

            for (int liAt = 0; liAt < Mathf.Max(liCount, mOBoxes.Count); liAt++)
            {
                if (liAt >= liCount)
                {
                    fHide(mOBoxes[liAt]);

                    continue;
                }

                while (mOBoxes.Count <= liAt)
                    mOBoxes.Add(fMakeBox(mOBoxes.Count));

                Box lOBox = mOBoxes[liAt];
                int liWidth = fDraw(lOBox, pOMembers[liAt], lOData, pOFont, liLeft, liTop);

                if (lOPointed == null && (UWScreenUi.IsMouseOver(lOBox.Face) || (CardForTest && liAt == 0)))
                {
                    lOPointed = pOMembers[liAt];
                    liPointedLeft = liLeft;
                }

                liLeft += liWidth + BoxGap;
            }

            fCard(lOPointed, lOData, pOFont, liPointedLeft - 1, liTop + PanelHeight);

            return liCount > 0 ? PanelHeight : 0;
        }

        public void Destroy()
        {
            foreach (Box lOBox in mOBoxes)
            {
                CoopHud.ReleaseLine(lOBox.Name);
                CoopHud.ReleaseLine(lOBox.State);
            }

            CoopHud.ReleaseLine(mOCard);
            fForgetPictures();
        }

        private Box fMakeBox(int piIndex)
        {
            string lsName = "Party" + piIndex;
            Box lOBox = new Box
            {
                Back = CoopHud.MakeImage(mOFrame, lsName + "Back"),
                Face = CoopHud.MakeImage(mOFrame, lsName + "Face"),
                HealthTrack = CoopHud.MakeImage(mOFrame, lsName + "HealthTrack"),
                Health = CoopHud.MakeImage(mOFrame, lsName + "Health"),
                ManaTrack = CoopHud.MakeImage(mOFrame, lsName + "ManaTrack"),
                Mana = CoopHud.MakeImage(mOFrame, lsName + "Mana"),
                Weapon = CoopHud.MakeImage(mOFrame, lsName + "Weapon"),
                Name = CoopHud.MakeLine(mOFrame, lsName + "Name"),
                State = CoopHud.MakeLine(mOFrame, lsName + "State")
            };

            lOBox.Back.texture = Texture2D.whiteTexture;
            lOBox.Back.color = Backing;
            lOBox.HealthTrack.texture = Texture2D.whiteTexture;
            lOBox.HealthTrack.color = Track;
            lOBox.Health.texture = Texture2D.whiteTexture;
            lOBox.ManaTrack.texture = Texture2D.whiteTexture;
            lOBox.ManaTrack.color = Track;
            lOBox.Mana.texture = Texture2D.whiteTexture;
            lOBox.Mana.color = ManaBlue;

            // Keep the card on top: the boxes are made after it.
            mOCardBack.transform.SetAsLastSibling();
            mOCard.Back.transform.SetAsLastSibling();
            mOCard.Image.transform.SetAsLastSibling();

            return lOBox;
        }

        // One member's box at the given top left; its width.
        private int fDraw(Box pOBox, CoopPartyMember pOMember, DataImport pOData, UWFont pOFont, int piLeft, int piTop)
        {
            CoopProtocol.Pose lOPose = pOMember.Pose;

            CoopHud.Place(pOBox.Back, piLeft - 1, piTop - 1, FaceSize + 2, BoxHeight + 2);
            pOBox.Back.enabled = true;

            Texture2D lOFace = fFace(pOData, lOPose.Portrait);

            pOBox.Face.texture = lOFace;
            CoopHud.Place(pOBox.Face, piLeft, piTop, FaceSize, FaceSize);
            pOBox.Face.enabled = lOFace != null;

            if (!pOMember.Here)
                pOBox.Face.color = Away;
            else if (lOPose.Downed)
                pOBox.Face.color = Color.Lerp(Color.white, DownRed, Mathf.PingPong(Time.unscaledTime * 2f, 1f));
            else
                pOBox.Face.color = Color.white;

            pOBox.Health.color = lOPose.Poisoned ? PoisonGreen : HealthRed;
            fBar(pOBox.HealthTrack, pOBox.Health, piLeft, piTop + HealthTop, lOPose.HitPoints, lOPose.MaxHitPoints);
            fBar(pOBox.ManaTrack, pOBox.Mana, piLeft, piTop + ManaTop, lOPose.Mana, lOPose.MaxMana);

            int liColumn = piLeft + FaceSize + ColumnGap;
            int liWidth = FaceSize;
            string lsState = fState(pOMember, out Color32 lOStateColour);

            CoopHud.SetLine(pOBox.Name, pOFont, new[] { pOMember.Name }, CoopHud.Yellow, liColumn, piTop, false);
            CoopHud.SetLine(pOBox.State, pOFont, string.IsNullOrEmpty(lsState) ? null : new[] { lsState }, lOStateColour, liColumn, piTop + LineHeight, false);
            liWidth = Mathf.Max(liWidth, FaceSize + ColumnGap + CoopHud.MeasureText(pOFont, pOMember.Name));

            if (!string.IsNullOrEmpty(lsState))
                liWidth = Mathf.Max(liWidth, FaceSize + ColumnGap + CoopHud.MeasureText(pOFont, lsState));

            // What the weapon hand holds, its bottom level with the face's. Nothing for bare hands: the fist's own picture is
            // the word "Fist" in the first game and empty in the second.
            Texture2D lOWeapon = lOPose.Weapon != UWCombat.FistObjectId ? fObject(pOData, lOPose.Weapon) : null;

            pOBox.Weapon.texture = lOWeapon;
            pOBox.Weapon.enabled = lOWeapon != null;

            if (lOWeapon != null)
            {
                CoopHud.Place(pOBox.Weapon, liColumn, piTop + FaceSize - lOWeapon.height, lOWeapon.width, lOWeapon.height);
                pOBox.Weapon.color = !pOMember.Here ? Away : (lOPose.WeaponDrawn ? Color.white : new Color(1f, 1f, 1f, 0.45f));
                liWidth = Mathf.Max(liWidth, FaceSize + ColumnGap + lOWeapon.width);
            }

            fLog(pOBox, pOMember, lsState);

            return liWidth;
        }

        private static void fBar(RawImage pOTrack, RawImage pOBar, int piLeft, int piTop, int piNow, int piMost)
        {
            CoopHud.Place(pOTrack, piLeft, piTop, BarWidth, BarHeight);
            pOTrack.enabled = true;

            int liFilled = piMost > 0 ? Mathf.Clamp(Mathf.RoundToInt(BarWidth * (float)piNow / piMost), piNow > 0 ? 1 : 0, BarWidth) : 0;

            CoopHud.Place(pOBar, piLeft, piTop, Mathf.Max(1, liFilled), BarHeight);
            pOBar.enabled = liFilled > 0;
        }

        // The word beside the face: what matters most first.
        private static string fState(CoopPartyMember pOMember, out Color32 pOColour)
        {
            CoopProtocol.Pose lOPose = pOMember.Pose;

            pOColour = CoopHud.White;

            if (!pOMember.Here)
                return "away";

            if (lOPose.Downed)
            {
                pOColour = CoopHud.Coral;

                return "down";
            }

            if (!pOMember.SameLevel)
                return "on level " + (lOPose.Level + 1);

            if (lOPose.Talking)
                return "talking";

            if (lOPose.Invisible)
                return "invisible";

            if (lOPose.Poisoned)
            {
                pOColour = CoopHud.Coral;

                return "poisoned";
            }

            return null;
        }

        // The card under the panel while the pointer is on a face.
        private void fCard(CoopPartyMember pOMember, DataImport pOData, UWFont pOFont, int piLeft, int piTop)
        {
            CardShown = pOMember != null;

            if (pOMember == null)
            {
                mOCardBack.enabled = false;
                CoopHud.SetLine(mOCard, pOFont, null, CoopHud.White, 0, 0, false);

                return;
            }

            CoopProtocol.Pose lOPose = pOMember.Pose;
            string lsClass = lOPose.CharacterClass <= 7 ? UWCharacterText.TitleCase(UWCharacterText.ClassName(pOData.Strings, lOPose.CharacterClass)) : string.Empty;
            List<string> lsLines = new List<string>
            {
                string.IsNullOrEmpty(lsClass) ? "level " + lOPose.CharacterLevel : UWText.F("hud.sheet.class_level", lsClass, lOPose.CharacterLevel),
                "health " + lOPose.HitPoints + "/" + lOPose.MaxHitPoints + ", mana " + lOPose.Mana + "/" + lOPose.MaxMana,
                lOPose.Weapon == UWCombat.FistObjectId ? "bare-handed"
                    : "in hand: " + UWText.ObjectName(pOData, lOPose.Weapon, false, true, "0x" + lOPose.Weapon.ToString("X2"))
            };

            CoopHud.SetLine(mOCard, pOFont, lsLines, CoopHud.White, piLeft + 2, piTop + 2, false);

            // The back fits the text's picture, its shadow and a margin.
            Vector2 lOText = ((RectTransform)mOCard.Image.transform).sizeDelta;

            CoopHud.Place(mOCardBack, piLeft, piTop, Mathf.RoundToInt(lOText.x) + 5, Mathf.RoundToInt(lOText.y) + 5);
            mOCardBack.enabled = mOCard.Image.enabled;
        }

        private static void fHide(Box pOBox)
        {
            pOBox.Back.enabled = false;
            pOBox.Face.enabled = false;
            pOBox.HealthTrack.enabled = false;
            pOBox.Health.enabled = false;
            pOBox.ManaTrack.enabled = false;
            pOBox.Mana.enabled = false;
            pOBox.Weapon.enabled = false;
            pOBox.Name.Image.enabled = false;
            pOBox.Name.Back.enabled = false;
            pOBox.State.Image.enabled = false;
            pOBox.State.Back.enabled = false;
            pOBox.Logged = null;
        }

        // What the panel shows, in the log when it changes (not the bars, which move in every fight).
        private static void fLog(Box pOBox, CoopPartyMember pOMember, string psState)
        {
            CoopProtocol.Pose lOPose = pOMember.Pose;
            string lsShown = pOMember.Name + ": face " + lOPose.Portrait + ", class " + lOPose.CharacterClass + " level " + lOPose.CharacterLevel
                + ", in hand 0x" + lOPose.Weapon.ToString("X2") + (lOPose.WeaponDrawn ? " (fighting)" : string.Empty)
                + (string.IsNullOrEmpty(psState) ? string.Empty : ", " + psState);

            if (lsShown == pOBox.Logged)
                return;

            pOBox.Logged = lsShown;
            Debug.Log("[Coop] party panel: " + lsShown + "; health " + lOPose.HitPoints + "/" + lOPose.MaxHitPoints + ", mana " + lOPose.Mana + "/" + lOPose.MaxMana);
        }

        // A face of HEADS.GR, opaque as the conversation shows it.
        private Texture2D fFace(DataImport pOData, int piIndex)
        {
            if (mOFaces.TryGetValue(piIndex, out Texture2D lOFace))
                return lOFace;

            UWTexture lOSource = null;

            try
            {
                lOSource = pOData.Textures != null ? pOData.Textures.GetTextureByType(UWTexture.TextureTypes.HEADS, piIndex) : null;
            }
            catch
            {
                lOSource = null;
            }

            if (lOSource != null && lOSource.PaletteIndices != null && lOSource.Width > 0 && lOSource.Height > 0)
                lOFace = UWTextureFactory.Upload(UWUploadPixels.FromTextureWhole(lOSource, UWColourVision.Filter, false), lOSource.Width, lOSource.Height,
                    FilterMode.Point, TextureWrapMode.Clamp, "Coop party face " + piIndex);

            mOFaces[piIndex] = lOFace;

            return lOFace;
        }

        // An object's picture with its colour 0 clear, as the inventory shows it.
        private Texture2D fObject(DataImport pOData, int piId)
        {
            if (mOObjects.TryGetValue(piId, out Texture2D lOPicture))
                return lOPicture;

            lOPicture = UWScreenUi.BuildObjectPicture(pOData.Textures, piId);
            mOObjects[piId] = lOPicture;

            return lOPicture;
        }

        private void fForgetPictures()
        {
            foreach (Texture2D lOTexture in mOFaces.Values)
            {
                if (lOTexture != null)
                    Object.Destroy(lOTexture);
            }

            foreach (Texture2D lOTexture in mOObjects.Values)
            {
                if (lOTexture != null)
                    Object.Destroy(lOTexture);
            }

            mOFaces.Clear();
            mOObjects.Clear();
        }
    }
}
