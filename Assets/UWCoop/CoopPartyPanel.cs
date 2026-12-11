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

        // Their voice is being heard (proximity voice chat, CoopVoice).
        public bool Speaking;

        // Their look as it came (null before it came): a portrait chosen from all the game's faces shows in place of
        // the body's face.
        public CoopLook Look;
    }

    // THE PARTY PANEL, as DFU Allies' status boxes: for each other player, top left in the 3D view, their face from
    // HEADS.GR at a third of its own size (the conversation's was too big, per user 2026-12-08), under it health and mana
    // in the flasks' colours (health green while poisoned, as the game's flask turns), beside it the picture of what their
    // weapon hand holds (none for bare hands) - lit while they fight, dim otherwise -, then a word of state. No name in the
    // box (per user 2026-12-08): with the pointer on a face a card hangs at the pointer until it leaves the face - the
    // name, then class and level, health and mana in numbers, what is in hand. A face pulses red while that player is
    // down and is grey while they are away (menu, loading). All text in the game's font (CoopHud).
    //
    // A PART OF THE PORT'S LAYOUT (UWModernLayout.ElementEnum.Party, per user 2026-12-08): in the modern interface the
    // layout editor moves it and sizes it like the port's own parts (50 to 200 %; text and pictures alike); while the
    // editor is open and nobody else is here, a sample member shows so there is something to place.
    public sealed class CoopPartyPanel
    {
        private const int FaceSize = 12;
        private const int BarWidth = FaceSize;
        private const int BarHeight = 1;
        private const int HealthTop = FaceSize + 1;
        private const int ManaTop = HealthTop + BarHeight + 1;
        private const int BoxHeight = ManaTop + BarHeight;

        // The weapon's place beside the face, as wide as an object's picture, so the text does not jump with it.
        private const int WeaponSlot = 16;

        // From a box's top to the status lines under the panel.
        private const int PanelHeight = BoxHeight + 3;
        private const int ColumnGap = 2;
        private const int BoxGap = 6;
        private const int LineHeight = 8;

        private const UWModernLayout.ElementEnum Element = UWModernLayout.ElementEnum.Party;
        private static readonly Vector3[] msCorners = new Vector3[4];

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
            public CoopHud.Line State;
            public string Logged;
        }

        private readonly RectTransform mOFrame;

        // Everything of the panel, in the classic screen's pixels from its top left: moved and sized as one.
        private readonly RectTransform mORoot;
        private readonly List<Box> mOBoxes = new List<Box>();
        private readonly RawImage mOCardBack;
        private readonly CoopHud.Line mOCardName;
        private readonly CoopHud.Line mOCard;

        // The card's corner from the pointer's tip, in the classic screen's pixels (the pointer is not sized with the panel).
        private const int CardFromPointerX = 9;
        private const int CardFromPointerY = 6;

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

            GameObject lORoot = new GameObject("Party", typeof(RectTransform));

            lORoot.transform.SetParent(pOFrame, false);
            mORoot = (RectTransform)lORoot.transform;
            mORoot.anchorMin = new Vector2(0f, 1f);
            mORoot.anchorMax = new Vector2(0f, 1f);
            mORoot.pivot = new Vector2(0f, 1f);

            // Over the boxes, made after them.
            mOCardBack = CoopHud.MakeImage(mORoot, "PartyCardBack");
            mOCardName = CoopHud.MakeLine(mORoot, "PartyCardName");
            mOCard = CoopHud.MakeLine(mORoot, "PartyCard");
            mOCardBack.texture = Texture2D.whiteTexture;
            mOCardBack.color = Backing;
        }

        // The size factor and whether the panel stands at its own place (for the tests and the log).
        public float Scale { get; private set; } = 1f;

        public bool Moved { get; private set; }

        // A member to place while the layout editor is open and nobody else is here.
        private static readonly CoopPartyMember msSample = new CoopPartyMember
        {
            Name = "Party",
            Here = true,
            SameLevel = true,
            Pose = new CoopProtocol.Pose { HitPoints = 3, MaxHitPoints = 4, Mana = 1, MaxMana = 2, Weapon = UWCombat.FistObjectId }
        };

        private static readonly List<CoopPartyMember> msSampleList = new List<CoopPartyMember> { msSample };

        // Draws the members; the height it takes below the status top (0 for none, or when it stands elsewhere).
        public int Show(UWLevelLoader pOLoader, UWFont pOFont, IReadOnlyList<CoopPartyMember> pOMembers)
        {
            DataImport lOData = pOLoader != null ? pOLoader.UWDataImporter : null;

            if (lOData != mOData)
            {
                fForgetPictures();
                mOData = lOData;
            }

            if ((pOMembers == null || pOMembers.Count == 0) && UWModernUi.IsActive && UWModernLayout.IsEditing)
                pOMembers = msSampleList;

            int liCount = pOMembers != null && lOData != null ? pOMembers.Count : 0;
            int liLeft = 0;
            int liTop = 0;
            CoopPartyMember lOPointed = null;
            int liPointedLeft = 0;
            bool lbByPointer = false;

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

                bool lbOver = UWScreenUi.IsMouseOver(lOBox.Face);

                if (lOPointed == null && (lbOver || (CardForTest && liAt == 0)))
                {
                    lOPointed = pOMembers[liAt];
                    liPointedLeft = liLeft;
                    lbByPointer = lbOver;
                }

                liLeft += liWidth + BoxGap;
            }

            if (liCount > 0)
                fPlace(liLeft - BoxGap, BoxHeight);

            fCard(lOPointed, lOData, pOFont, lbByPointer, liPointedLeft);

            if (liCount == 0)
                return 0;

            return Moved ? 0 : Mathf.CeilToInt(PanelHeight * Scale);
        }

        // The face at whole screen pixels per picture pixel, in the middle of its square: shrunk or stretched to the square
        // its pixels came out uneven, so a picture a little over is cut at the edges instead (the second game's larger
        // heads: the face itself).
        private void fPlaceFace(RawImage pOImage, Texture2D pOFace, int piLeft, int piTop)
        {
            CoopHud.Place(pOImage, piLeft, piTop, FaceSize, FaceSize);

            if (pOFace == null || !UWPerfectPixels.Active)
                return;

            float lfScreen = Mathf.Max(0.01f, UWUiFit.Scale * (Scale > 0f ? Scale : 1f));
            float lfRoom = FaceSize * lfScreen;
            int liEach = Mathf.Max(1, Mathf.FloorToInt((lfRoom / pOFace.width) + 0.5f));
            int liAcross = Mathf.Min(pOFace.width, Mathf.FloorToInt((lfRoom + 0.001f) / liEach));
            int liUp = Mathf.Min(pOFace.height, Mathf.FloorToInt((lfRoom + 0.001f) / liEach));
            RectTransform lORect = (RectTransform)pOImage.transform;

            pOImage.uvRect = new Rect((pOFace.width - liAcross) / 2 / (float)pOFace.width, (pOFace.height - liUp) / 2 / (float)pOFace.height,
                liAcross / (float)pOFace.width, liUp / (float)pOFace.height);
            lORect.sizeDelta = new Vector2(liAcross * liEach, liUp * liEach) / lfScreen;
            lORect.anchoredPosition = new Vector2(piLeft + (Mathf.Floor((lfRoom - (liAcross * liEach)) * 0.5f) / lfScreen),
                -(piTop + (Mathf.Floor((lfRoom - (liUp * liEach)) * 0.5f) / lfScreen)));
        }

        // The panel's place: top left in the view, or where the layout editor put it (the modern interface; Classic Wide
        // keeps it at the frame's pixels). UWModernLayout works in screen pixels from the bottom left, the panel in the
        // classic screen's: the frame's corners on the screen convert between them.
        private void fPlace(int piWidth, int piHeight)
        {
            float lfScale = 1f;
            Vector2 lOPosition = new Vector2(CoopHud.StatusLeft, -CoopHud.StatusTop);
            bool lbMoved = false;

            if (UWModernUi.IsActive && !UWModernLayout.IsClassic)
            {
                mOFrame.GetWorldCorners(msCorners);

                float lfPerX = (msCorners[2].x - msCorners[0].x) / Mathf.Max(1f, mOFrame.rect.width);
                float lfPerY = (msCorners[2].y - msCorners[0].y) / Mathf.Max(1f, mOFrame.rect.height);

                lfScale = UWModernLayout.Scale(Element);

                float lfWidth = piWidth * lfPerX * lfScale;
                float lfHeight = piHeight * lfPerY * lfScale;
                float lfTop = msCorners[2].y - (CoopHud.StatusTop * lfPerY);
                Rect lODefault = new Rect(msCorners[0].x + (CoopHud.StatusLeft * lfPerX), lfTop - lfHeight, lfWidth, lfHeight);
                Rect lOPlace = UWModernLayout.Place(Element, lODefault);

                UWModernLayout.Report(Element, lOPlace);
                lbMoved = UWModernLayout.IsPlaced(Element);
                lOPosition = new Vector2(Mathf.Round((lOPlace.x - msCorners[0].x) / lfPerX), -Mathf.Round((msCorners[2].y - lOPlace.yMax) / lfPerY));
            }

            mORoot.anchoredPosition = lOPosition;
            mORoot.localScale = new Vector3(lfScale, lfScale, 1f);

            if (!Mathf.Approximately(lfScale, Scale) || lbMoved != Moved)
                Debug.Log("[Coop] party panel: size " + Mathf.RoundToInt(lfScale * 100f) + " %, " + (lbMoved ? "moved to " + lOPosition.x + "," + (-lOPosition.y) : "at its own place"));

            Scale = lfScale;
            Moved = lbMoved;
        }

        public void Destroy()
        {
            foreach (Box lOBox in mOBoxes)
            {
                CoopHud.ReleaseLine(lOBox.State);
            }

            CoopHud.ReleaseLine(mOCardName);
            CoopHud.ReleaseLine(mOCard);
            fForgetPictures();
        }

        private Box fMakeBox(int piIndex)
        {
            string lsName = "Party" + piIndex;
            Box lOBox = new Box
            {
                Back = CoopHud.MakeImage(mORoot, lsName + "Back"),
                Face = CoopHud.MakeImage(mORoot, lsName + "Face"),
                HealthTrack = CoopHud.MakeImage(mORoot, lsName + "HealthTrack"),
                Health = CoopHud.MakeImage(mORoot, lsName + "Health"),
                ManaTrack = CoopHud.MakeImage(mORoot, lsName + "ManaTrack"),
                Mana = CoopHud.MakeImage(mORoot, lsName + "Mana"),
                Weapon = CoopHud.MakeImage(mORoot, lsName + "Weapon"),
                State = CoopHud.MakeLine(mORoot, lsName + "State")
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
            mOCardName.Back.transform.SetAsLastSibling();
            mOCardName.Image.transform.SetAsLastSibling();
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

            CoopLook lOLook = pOMember.Look;
            // The chosen face, else the race's usual one (either game's: CoopPortraits.FaceOf), else the body's.
            CoopPortraits.Face lOChosen = CoopPortraits.FaceOf(lOLook, CoopGame.IsUw2);
            Texture2D lOFace = (lOChosen.Set != CoopPortraits.SetNone ? fFace(pOData, lOChosen.Set, lOChosen.Index) : null)
                ?? fFace(pOData, CoopPortraits.SetPlayer, lOPose.Portrait);

            pOBox.Face.texture = lOFace;
            fPlaceFace(pOBox.Face, lOFace, piLeft, piTop);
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

            // What the weapon hand holds, beside the face, its bottom level with the box's. Nothing for bare hands: the fist's
            // own picture is the word "Fist" in the first game and empty in the second.
            int liWeaponLeft = piLeft + FaceSize + ColumnGap;
            Texture2D lOWeapon = lOPose.Weapon != UWCombat.FistObjectId ? fObject(pOData, lOPose.Weapon) : null;

            pOBox.Weapon.texture = lOWeapon;
            pOBox.Weapon.enabled = lOWeapon != null;

            if (lOWeapon != null)
            {
                CoopHud.Place(pOBox.Weapon, liWeaponLeft + ((WeaponSlot - lOWeapon.width) / 2), piTop + BoxHeight - lOWeapon.height, lOWeapon.width, lOWeapon.height);
                pOBox.Weapon.color = !pOMember.Here ? Away : (lOPose.WeaponDrawn ? Color.white : new Color(1f, 1f, 1f, 0.45f));
            }

            // The state word beside the weapon's place, level with the face's middle; the name is the card's.
            int liTextLeft = liWeaponLeft + WeaponSlot + ColumnGap;
            string lsState = fState(pOMember, out Color32 lOStateColour);
            bool lbState = !string.IsNullOrEmpty(lsState);

            CoopHud.SetLine(pOBox.State, pOFont, lbState ? new[] { lsState } : null, lOStateColour, liTextLeft, piTop + ((FaceSize - LineHeight) / 2) + 1, false);

            fLog(pOBox, pOMember, lsState);

            if (lbState)
                return liTextLeft - piLeft + CoopHud.MeasureText(pOFont, lsState) + 1;

            return lOWeapon != null ? liWeaponLeft + WeaponSlot - piLeft : FaceSize;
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

            if (pOMember.Speaking)
            {
                pOColour = CoopHud.Green;

                return "speaking";
            }

            if (lOPose.Invisible)
                return "invisible";

            if (lOPose.Poisoned)
            {
                pOColour = CoopHud.Coral;

                return "poisoned";
            }

            return null;
        }

        // The card at the pointer while it is on a face (a test's at the face's middle): the name, then the rest.
        private void fCard(CoopPartyMember pOMember, DataImport pOData, UWFont pOFont, bool pbByPointer, int piFaceLeft)
        {
            CardShown = pOMember != null;

            if (pOMember == null)
            {
                mOCardBack.enabled = false;
                CoopHud.SetLine(mOCardName, pOFont, null, CoopHud.Yellow, 0, 0, false);
                CoopHud.SetLine(mOCard, pOFont, null, CoopHud.White, 0, 0, false);

                return;
            }

            CoopProtocol.Pose lOPose = pOMember.Pose;
            // (A Trilkhai has no class of the game's: the race's name.)
            string lsClass = CoopRaces.IsTrilkhai(pOMember.Look) ? CoopRaces.Name(CoopRaces.Trilkhai)
                : lOPose.CharacterClass <= 7 ? UWCharacterText.TitleCase(UWCharacterText.ClassName(pOData.Strings, lOPose.CharacterClass)) : string.Empty;
            List<string> lsLines = new List<string>
            {
                string.IsNullOrEmpty(lsClass) ? "level " + lOPose.CharacterLevel : UWText.F("hud.sheet.class_level", lsClass, lOPose.CharacterLevel),
                "health " + lOPose.HitPoints + "/" + lOPose.MaxHitPoints + ", mana " + lOPose.Mana + "/" + lOPose.MaxMana,
                lOPose.Weapon == UWCombat.FistObjectId ? "bare-handed"
                    : "in hand: " + UWText.ObjectName(pOData, lOPose.Weapon, false, true, "0x" + lOPose.Weapon.ToString("X2"))
            };

            // The back fits the name, the lines under it, their shadow and a margin (measured on the pictures made).
            CoopHud.SetLine(mOCardName, pOFont, new[] { pOMember.Name }, CoopHud.Yellow, 0, 0, false);
            CoopHud.SetLine(mOCard, pOFont, lsLines, CoopHud.White, 0, 0, false);

            Vector2 lONameSize = ((RectTransform)mOCardName.Image.transform).sizeDelta;
            Vector2 lOLinesSize = ((RectTransform)mOCard.Image.transform).sizeDelta;
            int liNameHeight = Mathf.RoundToInt(lONameSize.y) + 1;
            int liWidth = Mathf.RoundToInt(Mathf.Max(lONameSize.x, lOLinesSize.x)) + 5;
            int liHeight = liNameHeight + Mathf.RoundToInt(lOLinesSize.y) + 5;

            // The pointer's tip in the panel's pixels (the panel is placed and sized before this).
            float lfScale = Mathf.Max(0.01f, Scale);
            Vector2 lOTip = new Vector2(piFaceLeft + (FaceSize / 2), FaceSize / 2);

            if (pbByPointer && RectTransformUtility.ScreenPointToLocalPointInRectangle(mORoot, UWPointer.Position, null, out Vector2 lOLocal))
                lOTip = new Vector2(lOLocal.x, -lOLocal.y);

            // Right of and below the tip; left of it where it would run over the right edge, above it where it would run
            // over the bottom, and never over the left or top edge (the frame's edges in the panel's pixels).
            Vector2 lORoot = mORoot.anchoredPosition;
            float lfLeftEdge = -lORoot.x / lfScale;
            float lfRightEdge = (mOFrame.rect.width - lORoot.x) / lfScale;
            float lfTopEdge = lORoot.y / lfScale;
            float lfBottomEdge = (mOFrame.rect.height + lORoot.y) / lfScale;
            float lfLeft = lOTip.x + (CardFromPointerX / lfScale);
            float lfTop = lOTip.y + (CardFromPointerY / lfScale);

            if (lfLeft + liWidth > lfRightEdge)
                lfLeft = lOTip.x - (2f / lfScale) - liWidth;

            if (lfTop + liHeight > lfBottomEdge)
                lfTop = lOTip.y - (2f / lfScale) - liHeight;

            int liLeft = Mathf.RoundToInt(Mathf.Max(lfLeft, lfLeftEdge));
            int liTop = Mathf.RoundToInt(Mathf.Max(lfTop, lfTopEdge));

            fMove(mOCardName, liLeft + 2, liTop + 2);
            fMove(mOCard, liLeft + 2, liTop + 2 + liNameHeight);
            CoopHud.Place(mOCardBack, liLeft, liTop, liWidth, liHeight);
            mOCardBack.enabled = mOCard.Image.enabled;
        }

        // A line already drawn, moved with its shadow (SetLine puts the shadow a pixel right of and below the text).
        private static void fMove(CoopHud.Line pOLine, int piLeft, int piTop)
        {
            ((RectTransform)pOLine.Image.transform).anchoredPosition = new Vector2(piLeft, -piTop);
            ((RectTransform)pOLine.Back.transform).anchoredPosition = new Vector2(piLeft + 1, -(piTop + 1));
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

        // A face (HEADS.GR, or the file of a chosen portrait), opaque as the conversation shows it.
        private Texture2D fFace(DataImport pOData, byte pySet, int piIndex)
        {
            int liKey = (pySet << 8) | (piIndex & 0xFF);

            if (mOFaces.TryGetValue(liKey, out Texture2D lOFace))
                return lOFace;

            lOFace = CoopPortraits.Picture(pOData, CoopGame.IsUw2, pySet, (byte)piIndex, false);
            mOFaces[liKey] = lOFace;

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
