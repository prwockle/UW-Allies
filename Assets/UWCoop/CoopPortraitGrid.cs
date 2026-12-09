using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnderworldRevisited.Build;
using UWDataImport;
using UWDataImport.Presentation;
using UWDataImport.UWData;
using Object = UnityEngine.Object;

namespace UWCoop
{
    // Every face of the game as a portrait for the player (per user 2026-12-08: "a portrait equivalent to the appearance
    // menu", a Portrait button that opens "a big scrollable grid"). A face is a file and a picture in it:
    //   player   HEADS.GR    the ten faces of the character creation (five a sex)
    //   named    CHARHEAD.GR the characters with a face of their own (first game 28, second game 81 distinct pictures)
    //   generic  GENHEAD.GR, second game GHED.GR: the faces of creature kinds (first game 29, second game 16 distinct)
    //   mountain the first game's GENHEAD.GR mountainmen (CoopMountainFolk.FaceIndexes), right after the player's in both
    //            games: in the second game the only way to them (read from the first game's files, doubled to its
    //            size; per user 2026-12-08 "The dwarf portrait isn't in the list"), in the first game GENHEAD's own
    // A picture met before is left out (the files repeat a face for kin creatures), as is a picture of one colour.
    // The chosen face goes where the game draws the player's own (the conversation, UWConversationLayout.Chosen...) and
    // into the party panel, the other player's too (CoopLook.PortraitSet/PortraitIndex).
    public static class CoopPortraits
    {
        public const byte SetNone = 0;     // the body's own face, as the game draws it
        public const byte SetPlayer = 1;
        public const byte SetNamed = 2;
        public const byte SetGeneric = 3;
        public const byte SetMountain = 4; // the first game's GENHEAD index; the last set

        public struct Face
        {
            public byte Set;
            public byte Index;
        }

        // The game's own file of a set; the mountain folk's is the first game's GENHEAD.GR (in the second game not among
        // its own files: CoopMountainFolk.Face reads it).
        public static UWTexture.TextureTypes TypeOf(byte pySet, bool pbSecondGame)
        {
            return pySet == SetNamed ? UWTexture.TextureTypes.CHARHEAD
                : pySet == SetGeneric ? (pbSecondGame ? UWTexture.TextureTypes.GHED : UWTexture.TextureTypes.GENHEAD)
                : pySet == SetMountain ? UWTexture.TextureTypes.GENHEAD
                : UWTexture.TextureTypes.HEADS;
        }

        // In the game's own files (UWConversationLayout.ChosenPortrait... can draw it): all but the second game's mountain folk.
        public static bool InOwnFiles(byte pySet, bool pbSecondGame)
        {
            return pySet != SetNone && !(pySet == SetMountain && pbSecondGame);
        }

        public static string SetName(byte pySet)
        {
            return pySet == SetPlayer ? "player" : pySet == SetNamed ? "named" : pySet == SetGeneric ? "generic"
                : pySet == SetMountain ? "mountain folk" : "the body's";
        }

        public static List<Face> All(DataImport pOData, bool pbSecondGame)
        {
            List<Face> lOFaces = new List<Face>();
            HashSet<ulong> lOSeen = new HashSet<ulong>();

            if (pOData == null || pOData.Textures == null)
                return lOFaces;

            foreach (byte lySet in new[] { SetPlayer, SetMountain, SetNamed, SetGeneric })
            {
                // The mountain folk's faces, in the second game from the first game's files (none without them).
                if (lySet == SetMountain && pbSecondGame)
                {
                    foreach (byte lyIndex in CoopMountainFolk.FaceIndexes)
                    {
                        if (CoopMountainFolk.HasFirstGameFace(lyIndex))
                            lOFaces.Add(new Face { Set = SetMountain, Index = lyIndex });
                    }

                    continue;
                }

                UWTexture.TextureTypes leType = TypeOf(lySet, pbSecondGame);

                // (The first game's mountain folk: only theirs from GENHEAD, which the generic set then skips as seen.)
                int liCount = lySet == SetMountain ? CoopMountainFolk.FaceIndexes.Length : 256;

                for (int liAt = 0; liAt < liCount; liAt++)
                {
                    int liIndex = lySet == SetMountain ? CoopMountainFolk.FaceIndexes[liAt] : liAt;
                    UWTexture lOPicture = pOData.Textures.Find(leType, liIndex);

                    if (lOPicture == null)
                    {
                        if (lySet == SetMountain)
                            continue;

                        break;
                    }

                    if (lOPicture.IsEmptyEntry || lOPicture.PaletteIndices == null || lOPicture.Width <= 0 || lOPicture.Height <= 0
                        || fOneColour(lOPicture.PaletteIndices) || !lOSeen.Add(fHash(lOPicture)))
                        continue;

                    lOFaces.Add(new Face { Set = lySet, Index = (byte)liIndex });
                }
            }

            return lOFaces;
        }

        // The face opaque, as the conversation draws it; null where the picture is missing. pbHalf: every second pixel
        // of every second row (the second game's faces are 64x70; the party panel's are small).
        public static Texture2D Picture(DataImport pOData, bool pbSecondGame, byte pySet, byte pyIndex, bool pbHalf)
        {
            if (pySet == SetMountain && pbSecondGame)
                return CoopMountainFolk.Face(pOData, true, pbHalf, pyIndex);

            UWTexture lOPicture = pOData != null && pOData.Textures != null ? pOData.Textures.Find(TypeOf(pySet, pbSecondGame), pyIndex) : null;

            if (lOPicture == null || lOPicture.IsEmptyEntry || lOPicture.PaletteIndices == null || lOPicture.Width <= 0 || lOPicture.Height <= 0)
                return null;

            byte[] lyRgba = UWUploadPixels.FromTextureWhole(lOPicture, UWColourVision.Filter, false);
            int liWidth = lOPicture.Width;
            int liHeight = lOPicture.Height;

            if (pbHalf)
            {
                int liHalfWidth = liWidth / 2;
                int liHalfHeight = liHeight / 2;
                byte[] lyHalf = new byte[liHalfWidth * liHalfHeight * UWUploadPixels.BytesPerPixel];

                for (int liY = 0; liY < liHalfHeight; liY++)
                {
                    for (int liX = 0; liX < liHalfWidth; liX++)
                    {
                        int liFrom = (((liY * 2) * liWidth) + (liX * 2)) * UWUploadPixels.BytesPerPixel;
                        int liTo = ((liY * liHalfWidth) + liX) * UWUploadPixels.BytesPerPixel;

                        Array.Copy(lyRgba, liFrom, lyHalf, liTo, UWUploadPixels.BytesPerPixel);
                    }
                }

                lyRgba = lyHalf;
                liWidth = liHalfWidth;
                liHeight = liHalfHeight;
            }

            return UWTextureFactory.Upload(lyRgba, liWidth, liHeight, FilterMode.Point, TextureWrapMode.Clamp,
                "Coop portrait " + pySet + " " + pyIndex + (pbHalf ? " half" : ""));
        }

        private static bool fOneColour(byte[] pyIndices)
        {
            for (int liAt = 1; liAt < pyIndices.Length; liAt++)
            {
                if (pyIndices[liAt] != pyIndices[0])
                    return false;
            }

            return true;
        }

        // A face's size as Picture draws it whole (zero where it is missing).
        public static Vector2Int SizeOf(DataImport pOData, bool pbSecondGame, Face pOFace)
        {
            if (pOFace.Set == SetMountain && pbSecondGame)
                return new Vector2Int(CoopMountainFolk.SecondFaceWidth, CoopMountainFolk.SecondFaceHeight);

            UWTexture lOPicture = pOData != null && pOData.Textures != null ? pOData.Textures.Find(TypeOf(pOFace.Set, pbSecondGame), pOFace.Index) : null;

            return lOPicture != null && !lOPicture.IsEmptyEntry ? new Vector2Int(lOPicture.Width, lOPicture.Height) : Vector2Int.zero;
        }

        // A frame stretched by its edges to another size (nine pieces: the corners as they are, the edges and the middle
        // repeated) - the creation's 35x35 frames around the second game's 64x70 faces, which they were not made for.
        public static Texture2D Stretch(Texture2D pOSource, int piWidth, int piHeight, int piBorder, string psName)
        {
            if (pOSource == null || piWidth <= 0 || piHeight <= 0)
                return null;

            int liWidth = pOSource.width;
            int liHeight = pOSource.height;
            Color32[] lyFrom = pOSource.GetPixels32();
            Color32[] lyTo = new Color32[piWidth * piHeight];

            for (int liY = 0; liY < piHeight; liY++)
            {
                int liFromRow = fStretchedAt(liY, piHeight, liHeight, piBorder) * liWidth;

                for (int liX = 0; liX < piWidth; liX++)
                    lyTo[(liY * piWidth) + liX] = lyFrom[liFromRow + fStretchedAt(liX, piWidth, liWidth, piBorder)];
            }

            Texture2D lOTexture = new Texture2D(piWidth, piHeight, TextureFormat.RGBA32, false)
            {
                name = psName,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            lOTexture.SetPixels32(lyTo);
            lOTexture.Apply();

            return lOTexture;
        }

        private static int fStretchedAt(int piAt, int piTo, int piFrom, int piBorder)
        {
            int liBorder = Mathf.Min(piBorder, piFrom / 2);

            if (piAt < liBorder)
                return piAt;

            if (piAt >= piTo - liBorder)
                return piFrom - (piTo - piAt);

            return liBorder + ((piAt - liBorder) % Mathf.Max(1, piFrom - (2 * liBorder)));
        }

        private static ulong fHash(UWTexture pOPicture)
        {
            ulong luHash = 14695981039346656037UL ^ (ulong)((pOPicture.Width << 16) | pOPicture.Height);

            foreach (byte lyIndex in pOPicture.PaletteIndices)
                luHash = (luHash ^ lyIndex) * 1099511628211UL;

            return luHash;
        }
    }

    // The grid: over whatever opened it (the character creation, the appearance screen), the screen darkened, the
    // faces in the creation's own frames (CHRBTNS.GR 3; under the pointer the first game lays its focus frame 5 over
    // it, the second swaps in its lit frame 4), a bar at the right that shows and moves the rows in sight. Every face at
    // its own size, never shrunk (per user 2026-12-08: shrunk "resulting in some really crunched pixel art ... exact size
    // even if it makes the grid scroll for longer"): the first game's 34x34 faces eight a row, four rows in sight; the
    // second game's 64x70 four a row, two rows in sight, in the frame stretched by its edges. The wheel, the bar, the
    // arrows, Page Up/Down move it; a click or Enter chooses a face, Usual goes back to the body's own face, Back or Escape
    // leaves without a change. Drawn on the classic 320x200 screen in the creation's font and ink.
    public sealed class CoopPortraitGrid
    {
        private const int SortingOrder = UWUiSorting.CharacterCreation + 2;

        // The layout, from the biggest face (fLayOut): the creation's own 35x35 frame where the faces fit it.
        private const int SmallFrame = 35;
        private const int FrameBorder = 3;
        private const int MaxColumns = 8;
        private const int MaxRowsInSight = 4;
        private const int GridTop = 17;
        private const int BarWidth = 5;
        private const int BarGap = 3;
        private int miColumns = MaxColumns;
        private int miRowsInSight = MaxRowsInSight;
        private int miFrameWidth = SmallFrame;
        private int miFrameHeight = SmallFrame;
        private int miPitchX = SmallFrame + 1;
        private int miPitchY = SmallFrame + 1;
        private int miGridLeft = 11;
        private int BarLeft => miGridLeft + (miColumns * miPitchX) + BarGap;
        private int BarHeight => (miRowsInSight * miPitchY) - 1;
        private int ButtonsTop => GridTop + (miRowsInSight * miPitchY) + 8;
        private const int ButtonWidth = 67;
        private const int ButtonHeight = 16;
        private const int FrameImage = 3;
        private const int FrameFocusImage = 5;   // first game: over the frame
        private const int FrameLitImage = 4;     // second game: in place of the frame
        private const int ButtonImage = 0;
        private const int ButtonFocusImage = 2;
        private const int ButtonLitImage = 1;
        private const string ModalReason = "co-op portraits";

        private sealed class Cell
        {
            public RawImage Frame;
            public RawImage Face;
            public RawImage Focus;
        }

        private sealed class Button
        {
            public RawImage Image;
            public RawImage Focus;
            public string Text;
            public Action Chosen;
        }

        public bool IsOpen { get; private set; }

        private DataImport mOData;
        private bool mbSecond;
        private UWFont mOFont;
        private Color32 mOInk;
        private Canvas mOCanvas;
        private RectTransform mOFrame;
        private RawImage mOTitle, mOBar, mOThumb;
        private readonly List<Cell> mOCells = new List<Cell>();
        private readonly List<Button> mOButtons = new List<Button>();
        private readonly Dictionary<int, Texture2D> mOPictures = new Dictionary<int, Texture2D>();
        private readonly Dictionary<int, Texture2D> mOFaces = new Dictionary<int, Texture2D>();
        private List<CoopPortraits.Face> mOList = new List<CoopPortraits.Face>();
        private Action<byte, byte> mOChosen;
        private int miTopRow;
        private int miLit = -1;          // a face, or -1 - ButtonAt for a button
        private bool mbDragging;
        private Vector2 mOLastPointer;

        public int FaceCount => mOList.Count;
        public int TopRow => miTopRow;
        public int Rows => (mOList.Count + miColumns - 1) / miColumns;

        // The bodies instead of the faces (OpenBodies): their pictures from CoopBodies, the figure's in the look's colours.
        private bool mbBodies;
        private CoopLook mOBodyLook;
        private bool mbBodyFemale;
        private string msTitle = "Choose a portrait";
        private string msShownTitle;

        // pyAtSet/pyAtIndex: the face chosen now (lit and in sight); pOChosen: the choice (SetNone for Usual).
        public void Open(DataImport pOData, bool pbSecondGame, byte pyAtSet, byte pyAtIndex, Action<byte, byte> pOChosen)
        {
            if (IsOpen || pOData == null)
                return;

            mbBodies = false;
            msTitle = "Choose a portrait";
            fOpen(pOData, pbSecondGame, pyAtSet, pyAtIndex, pOChosen);
        }

        // The paperdoll's bodies (CoopBodies, per user 2026-12-08 "a body button that lets you pick from all the paperdoll
        // options"): pyAtBody the one chosen now, pOLook / pbFemale the figure's look; pOChosen the choice (CoopBodies.Usual
        // for Usual).
        public void OpenBodies(DataImport pOData, bool pbSecondGame, byte pyAtBody, CoopLook pOLook, bool pbFemale, Action<byte> pOChosen)
        {
            if (IsOpen || pOData == null)
                return;

            // The figure's picture follows the look: built again.
            int liFigureKey = (CoopBodies.GridSet << 8) | CoopBodies.Figure;

            if (mOFaces.TryGetValue(liFigureKey, out Texture2D lOOld))
            {
                Object.Destroy(lOOld);
                mOFaces.Remove(liFigureKey);
            }

            mbBodies = true;
            mOBodyLook = pOLook != null ? pOLook.Copy() : new CoopLook();
            mbBodyFemale = pbFemale;
            msTitle = "Choose a body";
            fOpen(pOData, pbSecondGame, pyAtBody == CoopBodies.Usual ? CoopPortraits.SetNone : CoopBodies.GridSet, pyAtBody,
                (pySet, pyIndex) => pOChosen(pySet == CoopPortraits.SetNone ? CoopBodies.Usual : pyIndex));
        }

        private void fOpen(DataImport pOData, bool pbSecondGame, byte pyAtSet, byte pyAtIndex, Action<byte, byte> pOChosen)
        {

            UWFont lOFont = pOData.Fonts != null ? pOData.Fonts.Get(UWFonts.FontType.CharacterGeneration) : null;

            if (lOFont == null || !lOFont.IsLoaded)
            {
                Debug.LogWarning("[Coop] portraits: the character creation's font is not loaded");

                return;
            }

            if (mOData != pOData || mbSecond != pbSecondGame)
                Destroy();

            mOData = pOData;
            mbSecond = pbSecondGame;
            mOFont = lOFont;
            mOInk = UWScreenUi.GetColour(pOData.Palettes, 3, pbSecondGame ? 0xC4 : 0x49);
            mOChosen = pOChosen;
            mOList = mbBodies ? CoopBodies.All() : CoopPortraits.All(pOData, pbSecondGame);

            // A layout for these faces: the cells built for another are built again.
            if (fLayOut())
                Destroy();

            fEnsureCanvas();

            if (mOCanvas == null)
                return;

            if (msShownTitle != msTitle)
            {
                UWScreenUi.SetText(mOTitle, mOFont, msTitle, mOInk, UWScreenUi.ScreenWidth, true);
                msShownTitle = msTitle;
            }

            mOCanvas.gameObject.SetActive(true);
            IsOpen = true;
            mbDragging = false;

            UWControlScheme lOControls = UWControlScheme.Shared;

            if (lOControls != null)
                lOControls.HoldUiModal(ModalReason);

            UWPointer.IsShown = true;

            int liAt = mOList.FindIndex(pOFace => pOFace.Set == pyAtSet && pOFace.Index == pyAtIndex);

            miLit = -1;
            miTopRow = 0;
            fShowRows(liAt >= 0 ? (liAt / miColumns) - 1 : 0);
            fLight(Mathf.Max(0, liAt));

            if (mbBodies)
            {
                Debug.Log("[Coop] bodies open: " + mOList.Count + " bodies, " + Rows + " rows, the one chosen now: "
                    + CoopBodies.Name(pyAtSet == CoopPortraits.SetNone ? CoopBodies.Usual : pyAtIndex));

                return;
            }

            int liPlayer = 0, liNamed = 0, liGeneric = 0;

            foreach (CoopPortraits.Face lOFace in mOList)
            {
                if (lOFace.Set == CoopPortraits.SetPlayer)
                    liPlayer++;
                else if (lOFace.Set == CoopPortraits.SetNamed)
                    liNamed++;
                else
                    liGeneric++;
            }

            Debug.Log("[Coop] portraits open: " + mOList.Count + " faces (" + liPlayer + " player, " + liNamed + " named, " + liGeneric
                + " generic), " + Rows + " rows, the one chosen now: " + CoopPortraits.SetName(pyAtSet) + (pyAtSet != CoopPortraits.SetNone ? " " + pyAtIndex : ""));
        }

        public void Close()
        {
            if (!IsOpen)
                return;

            IsOpen = false;

            if (mOCanvas != null)
                mOCanvas.gameObject.SetActive(false);

            UWControlScheme lOControls = UWControlScheme.Shared;

            if (lOControls != null)
                lOControls.ReleaseUiModal(ModalReason);
        }

        public void Destroy()
        {
            Close();

            foreach (Texture2D lOTexture in mOPictures.Values)
                Object.Destroy(lOTexture);

            foreach (Texture2D lOTexture in mOFaces.Values)
                Object.Destroy(lOTexture);

            if (mOCanvas != null)
                Object.Destroy(mOCanvas.gameObject);

            mOPictures.Clear();
            mOFaces.Clear();
            mOCells.Clear();
            mOButtons.Clear();
            mOCanvas = null;
        }

        // Once a frame while open: true (the input was the grid's).
        public bool Tick()
        {
            if (!IsOpen)
                return false;

            if (UWBack.Takes(UWBackOwner.CharacterCreation))
            {
                Debug.Log("[Coop] " + (mbBodies ? "bodies" : "portraits") + " closed: nothing chosen");
                Close();

                return true;
            }

            bool lbMoved = UWPointer.HasMouse && (UWPointer.Position - mOLastPointer).sqrMagnitude > 0.5f;

            if (UWPointer.HasMouse)
                mOLastPointer = UWPointer.Position;

            // The bar: a press on it, and while held, puts the rows in sight where the pointer is.
            if (UWPointer.HasMouse && UWScreenUi.WasLeftClicked() && fOnBar())
                mbDragging = true;

            if (mbDragging)
            {
                if (!UWPointer.AnyHeld)
                    mbDragging = false;
                else
                    fShowRows(Mathf.RoundToInt((fPointerRow() * Rows / (float)BarHeight) - (miRowsInSight / 2f)));

                return true;
            }

            float lfWheel = UWPointer.Scroll.y;

            if (Mathf.Abs(lfWheel) > 0.01f)
                fShowRows(miTopRow + (lfWheel > 0f ? -1 : 1));

            for (int liAt = 0; liAt < mOCells.Count; liAt++)
            {
                int liFace = ((miTopRow + (liAt / miColumns)) * miColumns) + (liAt % miColumns);

                if (liFace >= mOList.Count || !UWScreenUi.IsMouseOver(mOCells[liAt].Frame))
                    continue;

                if (lbMoved)
                    fLight(liFace);

                if (UWScreenUi.WasLeftClicked())
                {
                    fChoose(liFace);

                    return true;
                }
            }

            for (int liAt = 0; liAt < mOButtons.Count; liAt++)
            {
                if (!UWScreenUi.IsMouseOver(mOButtons[liAt].Image))
                    continue;

                if (lbMoved)
                    fLight(fButtonAt(liAt));

                if (UWScreenUi.WasLeftClicked())
                {
                    mOButtons[liAt].Chosen();

                    return true;
                }
            }

            Keyboard lOKeys = Keyboard.current;

            if (lOKeys != null)
            {
                int liLit = miLit;

                if (lOKeys.rightArrowKey.wasPressedThisFrame)
                    liLit = fStep(1);
                else if (lOKeys.leftArrowKey.wasPressedThisFrame)
                    liLit = fStep(-1);
                else if (lOKeys.downArrowKey.wasPressedThisFrame)
                    liLit = fStep(miColumns);
                else if (lOKeys.upArrowKey.wasPressedThisFrame)
                    liLit = fStep(-miColumns);
                else if (lOKeys.pageDownKey.wasPressedThisFrame)
                    liLit = fStep(miColumns * miRowsInSight);
                else if (lOKeys.pageUpKey.wasPressedThisFrame)
                    liLit = fStep(-miColumns * miRowsInSight);
                else if (UWTextEntry.EnterPressed && miLit != -1)
                {
                    if (miLit >= 0)
                        fChoose(miLit);
                    else
                        mOButtons[fButtonIndex(miLit)].Chosen();

                    return true;
                }

                if (liLit != miLit)
                {
                    fLight(liLit);

                    if (liLit >= 0)
                    {
                        int liRow = liLit / miColumns;

                        if (liRow < miTopRow)
                            fShowRows(liRow);
                        else if (liRow >= miTopRow + miRowsInSight)
                            fShowRows(liRow - miRowsInSight + 1);
                    }
                }
            }

            return true;
        }

        // ------------------------------------------------------------------ for the tests

        public List<string> Describe()
        {
            List<string> lsFaces = new List<string>();

            foreach (CoopPortraits.Face lOFace in mOList)
                lsFaces.Add(fName(lOFace));

            return lsFaces;
        }

        public void ScrollTo(int piRow)
        {
            fShowRows(piRow);
        }

        // Lights the face as the pointer would (scrolled into sight); Choose takes it.
        public void LightFace(int piFace)
        {
            if (piFace < 0 || piFace >= mOList.Count)
                return;

            fShowRows(Mathf.Clamp(miTopRow, (piFace / miColumns) - miRowsInSight + 1, piFace / miColumns));
            fLight(piFace);
        }

        public void ChooseLit()
        {
            if (miLit >= 0)
                fChoose(miLit);
        }

        // ------------------------------------------------------------------ inside

        private void fChoose(int piFace)
        {
            CoopPortraits.Face lOFace = mOList[piFace];

            Debug.Log("[Coop] " + (mbBodies ? "bodies" : "portraits") + " closed: chose " + fName(lOFace) + " (" + (mbBodies ? "body " : "face ") + (piFace + 1) + " of " + mOList.Count + ")");
            Close();

            if (mOChosen != null)
                mOChosen(lOFace.Set, lOFace.Index);
        }

        private static string fName(CoopPortraits.Face pOFace)
        {
            return pOFace.Set == CoopBodies.GridSet ? "body " + CoopBodies.Name(pOFace.Index) : CoopPortraits.SetName(pOFace.Set) + " " + pOFace.Index;
        }

        private void fUsual()
        {
            Debug.Log(mbBodies ? "[Coop] bodies closed: the usual body" : "[Coop] portraits closed: the body's own face");
            Close();

            if (mOChosen != null)
                mOChosen(CoopPortraits.SetNone, 0);
        }

        // Buttons are lit as -2, -3, ...
        private static int fButtonAt(int piButton) => -2 - piButton;

        private static int fButtonIndex(int piLit) => -2 - piLit;

        // The arrows: among the faces; down from the last row to the buttons, up from the buttons to the last face, left
        // and right between the buttons.
        private int fStep(int piStep)
        {
            if (miLit == -1)
                return mOList.Count > 0 ? 0 : fButtonAt(0);

            if (miLit <= -2)
            {
                int liButton = fButtonIndex(miLit);

                if (piStep == 1 || piStep == -1)
                    return fButtonAt(Mathf.Clamp(liButton + piStep, 0, mOButtons.Count - 1));

                return piStep < 0 && mOList.Count > 0 ? mOList.Count - 1 : miLit;
            }

            int liTo = miLit + piStep;

            if (liTo >= mOList.Count)
                return piStep >= miColumns && miLit / miColumns == (mOList.Count - 1) / miColumns ? fButtonAt(0) : mOList.Count - 1;

            return Mathf.Max(0, liTo);
        }

        private void fShowRows(int piTopRow)
        {
            miTopRow = Mathf.Clamp(piTopRow, 0, Mathf.Max(0, Rows - miRowsInSight));

            for (int liAt = 0; liAt < mOCells.Count; liAt++)
            {
                Cell lOCell = mOCells[liAt];
                int liFace = ((miTopRow + (liAt / miColumns)) * miColumns) + (liAt % miColumns);
                bool lbShown = liFace < mOList.Count;

                lOCell.Frame.gameObject.SetActive(lbShown);

                if (!lbShown)
                    continue;

                Texture2D lOFace = fFace(mOList[liFace]);

                UWScreenUi.SetTexture(lOCell.Face, lOFace);

                if (lOFace != null)
                    UWScreenUi.Place(lOCell.Face, (miFrameWidth - lOFace.width + 1) / 2, (miFrameHeight - lOFace.height + 1) / 2);
            }

            // The thumb: the rows in sight's share of the bar, where they are.
            int liRows = Mathf.Max(1, Rows);
            int liThumb = Mathf.Max(4, Mathf.RoundToInt(BarHeight * Mathf.Min(1f, miRowsInSight / (float)liRows)));
            int liThumbTop = liRows <= miRowsInSight ? 0 : Mathf.RoundToInt((BarHeight - liThumb) * (miTopRow / (float)(liRows - miRowsInSight)));

            UWScreenUi.Place(mOThumb, BarLeft, GridTop + liThumbTop);
            ((RectTransform)mOThumb.transform).sizeDelta = new Vector2(BarWidth, liThumb);
            fLight(miLit, true);
        }

        private void fLight(int piLit, bool pbAgain = false)
        {
            if (piLit == miLit && !pbAgain)
                return;

            miLit = piLit;

            for (int liAt = 0; liAt < mOCells.Count; liAt++)
            {
                int liFace = ((miTopRow + (liAt / miColumns)) * miColumns) + (liAt % miColumns);
                bool lbLit = liFace == miLit;
                Cell lOCell = mOCells[liAt];

                if (lOCell.Focus != null)
                    lOCell.Focus.enabled = lbLit;
                else
                    lOCell.Frame.texture = fFramePicture(lbLit ? FrameLitImage : FrameImage, false);
            }

            for (int liAt = 0; liAt < mOButtons.Count; liAt++)
            {
                bool lbLit = fButtonAt(liAt) == miLit;

                if (mOButtons[liAt].Focus != null)
                    mOButtons[liAt].Focus.enabled = lbLit;
                else
                    mOButtons[liAt].Image.texture = fPicture(lbLit ? ButtonLitImage : ButtonImage, false);
            }
        }

        private bool fOnBar()
        {
            return UWScreenUi.IsMouseOver(mOBar) || UWScreenUi.IsMouseOver(mOThumb);
        }

        // The pointer's row on the bar, 0 at its top.
        private float fPointerRow()
        {
            RectTransform lOBar = (RectTransform)mOBar.transform;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(lOBar, UWPointer.Position, null, out Vector2 lOLocal))
                return 0f;

            return Mathf.Clamp(lOBar.rect.yMax - lOLocal.y, 0f, BarHeight);
        }

        private Texture2D fFace(CoopPortraits.Face pOFace)
        {
            int liKey = (pOFace.Set << 8) | pOFace.Index;

            if (!mOFaces.TryGetValue(liKey, out Texture2D lOTexture))
            {
                lOTexture = pOFace.Set == CoopBodies.GridSet ? CoopBodies.GridPicture(mOData, mbSecond, pOFace.Index, mOBodyLook, mbBodyFemale)
                    : CoopPortraits.Picture(mOData, mbSecond, pOFace.Set, pOFace.Index, false);
                mOFaces[liKey] = lOTexture;
            }

            return lOTexture;
        }

        // The layout for the list's biggest face: the creation's 35x35 frame and the first game's eight by four where the
        // faces fit it; else a frame FrameBorder bigger all round and as many columns and rows as the screen holds.
        // True when it changed (the cells are built again).
        private bool fLayOut()
        {
            int liWidest = 0, liTallest = 0;

            foreach (CoopPortraits.Face lOFace in mOList)
            {
                Texture2D lOBody = lOFace.Set == CoopBodies.GridSet ? fFace(lOFace) : null;
                Vector2Int lOSize = lOFace.Set == CoopBodies.GridSet ? (lOBody != null ? new Vector2Int(lOBody.width, lOBody.height) : Vector2Int.zero)
                    : CoopPortraits.SizeOf(mOData, mbSecond, lOFace);

                liWidest = Mathf.Max(liWidest, lOSize.x);
                liTallest = Mathf.Max(liTallest, lOSize.y);
            }

            bool lbSmall = liWidest < SmallFrame && liTallest < SmallFrame;
            int liFrameWidth = lbSmall ? SmallFrame : liWidest + (2 * FrameBorder) - 2;
            int liFrameHeight = lbSmall ? SmallFrame : liTallest + (2 * FrameBorder) - 2;
            int liGap = lbSmall ? 1 : 2;
            int liPitchX = liFrameWidth + liGap;
            int liPitchY = liFrameHeight + liGap;
            int liColumns = Mathf.Clamp((UWScreenUi.ScreenWidth - 16 - BarGap - BarWidth + liGap) / liPitchX, 1, MaxColumns);
            int liRows = Mathf.Clamp((UWScreenUi.ScreenHeight - GridTop - ButtonHeight - 12) / liPitchY, 1, MaxRowsInSight);

            if (liFrameWidth == miFrameWidth && liFrameHeight == miFrameHeight && liColumns == miColumns && liRows == miRowsInSight)
                return false;

            miFrameWidth = liFrameWidth;
            miFrameHeight = liFrameHeight;
            miPitchX = liPitchX;
            miPitchY = liPitchY;
            miColumns = liColumns;
            miRowsInSight = liRows;
            miGridLeft = (UWScreenUi.ScreenWidth - ((liColumns * liPitchX) - liGap + BarGap + BarWidth)) / 2;

            return true;
        }

        // A frame picture at the layout's frame size (stretched by its edges where that is not the creation's 35x35).
        private Texture2D fFramePicture(int piIndex, bool pbZeroTransparent)
        {
            Texture2D lOPlain = fPicture(piIndex, pbZeroTransparent);

            if (lOPlain == null || (lOPlain.width == miFrameWidth && lOPlain.height == miFrameHeight))
                return lOPlain;

            int liKey = 1000 + (piIndex * 2) + (pbZeroTransparent ? 1 : 0);

            if (!mOPictures.TryGetValue(liKey, out Texture2D lOTexture) || lOTexture == null || lOTexture.width != miFrameWidth || lOTexture.height != miFrameHeight)
            {
                if (lOTexture != null)
                    Object.Destroy(lOTexture);

                lOTexture = CoopPortraits.Stretch(lOPlain, miFrameWidth, miFrameHeight, FrameBorder, "Coop portraits frame " + piIndex);
                mOPictures[liKey] = lOTexture;
            }

            return lOTexture;
        }

        private void fEnsureCanvas()
        {
            if (mOCanvas != null)
                return;

            // The screen's canvas brings its own black backdrop: the grid stands alone, as the game's screens do.
            mOCanvas = UWScreenUi.CreateCanvas(null, "Coop Portraits", SortingOrder, out mOFrame);
            Object.DontDestroyOnLoad(mOCanvas.gameObject);

            mOTitle = UWUiKit.CreateRawImageAt(mOFrame, "Title", 0, 4);
            UWScreenUi.SetText(mOTitle, mOFont, msTitle, mOInk, UWScreenUi.ScreenWidth, true);
            msShownTitle = msTitle;

            for (int liAt = 0; liAt < miColumns * miRowsInSight; liAt++)
            {
                Cell lOCell = new Cell
                {
                    Frame = UWUiKit.CreateRawImageAt(mOFrame, "Frame", miGridLeft + ((liAt % miColumns) * miPitchX), GridTop + ((liAt / miColumns) * miPitchY))
                };

                UWScreenUi.SetTexture(lOCell.Frame, fFramePicture(FrameImage, false));
                lOCell.Face = UWUiKit.CreateRawImageAt((RectTransform)lOCell.Frame.transform, "Face", 0, 0);

                if (!mbSecond)
                {
                    lOCell.Focus = UWUiKit.CreateRawImageAt((RectTransform)lOCell.Frame.transform, "Focus", 0, 0);
                    UWScreenUi.SetTexture(lOCell.Focus, fFramePicture(FrameFocusImage, true));
                    lOCell.Focus.enabled = false;
                }

                mOCells.Add(lOCell);
            }

            // The bar: a dim track in the ink, the thumb in the ink.
            mOBar = UWUiKit.CreateRawImageAt(mOFrame, "Bar", BarLeft, GridTop);
            mOBar.texture = Texture2D.whiteTexture;
            mOBar.color = new Color32(mOInk.r, mOInk.g, mOInk.b, 70);
            mOBar.enabled = true;
            ((RectTransform)mOBar.transform).sizeDelta = new Vector2(BarWidth, BarHeight);

            mOThumb = UWUiKit.CreateRawImageAt(mOFrame, "Thumb", BarLeft, GridTop);
            mOThumb.texture = Texture2D.whiteTexture;
            mOThumb.color = mOInk;
            mOThumb.enabled = true;

            int liMiddle = UWScreenUi.ScreenWidth / 2;

            fButton("Usual", liMiddle - ButtonWidth - 4, fUsual);
            fButton("Back", liMiddle + 4, () =>
            {
                Debug.Log("[Coop] " + (mbBodies ? "bodies" : "portraits") + " closed: nothing chosen");
                Close();
            });
        }

        private void fButton(string psText, int piLeft, Action pOChosen)
        {
            Button lOButton = new Button { Image = UWUiKit.CreateRawImageAt(mOFrame, "Button", piLeft, ButtonsTop), Text = psText, Chosen = pOChosen };

            UWScreenUi.SetTexture(lOButton.Image, fPicture(ButtonImage, false));

            RawImage lOLabel = UWUiKit.CreateRawImageAt((RectTransform)lOButton.Image.transform, psText, 0, (ButtonHeight - mOFont.Height) / 2);

            UWScreenUi.SetText(lOLabel, mOFont, psText, mOInk, ButtonWidth, true);

            if (!mbSecond)
            {
                lOButton.Focus = UWUiKit.CreateRawImageAt((RectTransform)lOButton.Image.transform, "Focus", 0, 0);
                UWScreenUi.SetTexture(lOButton.Focus, fPicture(ButtonFocusImage, true));
                lOButton.Focus.enabled = false;
            }

            mOButtons.Add(lOButton);
        }

        // The creation's pictures as the creation builds them (CoopLookScreen.fPicture: the second game's opaque, its
        // index 0 the outline).
        private Texture2D fPicture(int piIndex, bool pbZeroTransparent)
        {
            int liKey = (piIndex * 2) + (pbZeroTransparent ? 1 : 0);

            if (mOPictures.TryGetValue(liKey, out Texture2D lOTexture))
                return lOTexture;

            if (!mbSecond)
                lOTexture = UWScreenUi.BuildTexture(mOData.Textures, UWTexture.TextureTypes.CHRBTNS, piIndex, FilterMode.Point, pbZeroTransparent);
            else
            {
                UWTexture lOPicture = mOData.Textures.Find(UWTexture.TextureTypes.CHRBTNS, piIndex);

                if (lOPicture != null && lOPicture.PaletteIndices != null && lOPicture.Width > 0 && lOPicture.Height > 0)
                {
                    byte[] lyRgba = UWUploadPixels.FromTexture(lOPicture, UWColourVision.Filter);

                    for (int liAt = 3; liAt < lyRgba.Length; liAt += UWUploadPixels.BytesPerPixel)
                        lyRgba[liAt] = 255;

                    lOTexture = UWTextureFactory.Upload(lyRgba, lOPicture.Width, lOPicture.Height, FilterMode.Point, TextureWrapMode.Clamp, "Coop portraits CHRBTNS " + piIndex);
                }
            }

            mOPictures[liKey] = lOTexture;

            return lOTexture;
        }
    }
}
