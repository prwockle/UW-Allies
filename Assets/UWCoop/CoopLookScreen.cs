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
    // The appearance screen: how the other player sees this one (CoopLook), as DFU Allies' appearance menu does it -
    // a creature's pictures, four colour fields each turned towards a colour at a brightness, and a size.
    //
    // Drawn as the game's own character creation is: its book (CHARGEN, palette 3), its buttons (CHRBTNS.GR) and its
    // font (FONTCHAR.SYS) in its ink, on the classic 320x200 screen. The left page shows the figure as the other player
    // will see it, walking and turning, with the colours of each field and the size; the right page asks, its answers
    // the book's buttons in two columns. Arrows and Enter or the pointer choose; Escape goes back a page and, on the
    // first, leaves without keeping anything; Done (or the look key) keeps the look.
    public sealed class CoopLookScreen
    {
        // Above the game's screens and the character creation (96), below the setup bar's windows and the pointer.
        private const int SortingOrder = UWUiSorting.CharacterCreation + 1;

        private const int ButtonImage = 0;
        private const int ButtonFocusImage = 2;   // first game: a frame laid over the lit button
        private const int ButtonLitImage = 1;     // second game: the lit button instead
        private const int ButtonWidth = 67;
        private const int ButtonHeight = 16;
        private const float RowPitch = 17.5f;
        private const int RowCentre = 100;
        private const int FigureRows = 7;

        // The main page's answers in order: Figure, Portrait, Size, the four fields, Body, Done, Cancel.
        private const int MainSize = 2;
        private const int MainFirstField = 3;
        private const int MainBody = 7;

        private enum PageEnum { Main, Figure, Field, Size }

        // Portrait: every face of the game (the character creation's grid).
        private readonly CoopPortraitGrid mOPortraits = new CoopPortraitGrid();

        public CoopPortraitGrid Portraits => mOPortraits;

        // Body: the paperdoll's bodies (CoopBodies) in the same grid.
        private readonly CoopPortraitGrid mOBodies = new CoopPortraitGrid();

        public CoopPortraitGrid Bodies => mOBodies;

        private void fOpenBodies()
        {
            mOBodies.OpenBodies(mOData, mbSecond, mOLook.Body, mOLook, CoopGame.IsFemale, pyBody =>
            {
                mOLook.Body = pyBody;
                fShowPage(PageEnum.Main, MainBody);
            });
        }

        private void fOpenPortraits()
        {
            mOPortraits.Open(mOData, mbSecond, mOLook.PortraitSet, mOLook.PortraitIndex, mOLook.Race, (pySet, pyIndex) =>
            {
                mOLook.PortraitSet = pySet;
                mOLook.PortraitIndex = pyIndex;
                fShowPage(PageEnum.Main, 1);
            });
        }

        // Where things go on the book, per game (the first game's boxes measured on CHARGEN.BYT; the second game's
        // from its CHARGEN.C, uw2 UWClassicLayoutUw2.Chargen).
        private sealed class Layout
        {
            public int TextIndex;
            public int TitleLeft, TitleWidth, TitleTop;
            public int NameLeft, NameTop, SizeRight;
            public int BoxLeft, BoxTop, BoxWidth, BoxHeight;
            public int FieldsLeft, FieldsTop, FieldPitch;
            public int HelpLeft, HelpTop, HelpWidth;
            public int FirstColumn, SecondColumn;
        }

        private static readonly Layout Uw1 = new Layout
        {
            TextIndex = 0x49,
            TitleLeft = 12, TitleWidth = 136, TitleTop = 9,
            NameLeft = 18, NameTop = 22, SizeRight = 143,
            BoxLeft = 12, BoxTop = 41, BoxWidth = 64, BoxHeight = 77,
            FieldsLeft = 86, FieldsTop = 47, FieldPitch = 17,
            HelpLeft = 18, HelpTop = 132, HelpWidth = 126,
            FirstColumn = 175, SecondColumn = 250
        };

        private static readonly Layout Uw2 = new Layout
        {
            TextIndex = 0xC4,
            TitleLeft = 17, TitleWidth = 126, TitleTop = 7,
            NameLeft = 17, NameTop = 19, SizeRight = 143,
            BoxLeft = 15, BoxTop = 34, BoxWidth = 65, BoxHeight = 94,
            FieldsLeft = 88, FieldsTop = 44, FieldPitch = 20,
            HelpLeft = 22, HelpTop = 136, HelpWidth = 118,
            FirstColumn = 168, SecondColumn = 243
        };

        private static readonly string[] SwatchNames =
            { "None", "Red", "Orange", "Yellow", "Green", "Teal", "Sky", "Blue", "Purple", "Pink", "Tan", "White" };

        private sealed class Button
        {
            public RawImage Image;
            public RawImage Label;
            public RawImage Swatch;
            public RawImage Focus;
            public Action Chosen;
        }

        public bool IsOpen { get; private set; }

        // Done: the look to keep (a copy of its own).
        public Action<CoopLook> Kept;

        // The key that opens and keeps it, as the help names it.
        public string KeyName = "L";

        private DataImport mOData;
        private bool mbSecond;
        private Layout mOLayout;
        private UWFont mOFont;
        private Color32 mOInk;
        private Canvas mOCanvas;
        private RectTransform mOFrame;
        private RawImage mOTitle, mOName, mOHelp, mOQuestion, mOFigure;

        // The game's message font, for an answer too wide for the button in the creation's font (long creature names).
        private UWFont mOSmallFont;
        private readonly RawImage[] mOFieldLabels = new RawImage[CoopLook.FieldCount];
        private readonly RawImage[] mOFieldSwatches = new RawImage[CoopLook.FieldCount];
        private readonly List<Button> mOButtons = new List<Button>();
        private readonly Dictionary<int, Texture2D> mOImages = new Dictionary<int, Texture2D>();
        private readonly Dictionary<int, Texture2D> mOSwatchTextures = new Dictionary<int, Texture2D>();
        private Texture2D mOBook;
        private List<CoopLook.Choice> mOChoices;
        private string msPeer;

        private CoopLook mOLook;
        private PageEnum mePage;
        private int miField;
        private int miFigurePage;
        private int miColumns = 2;
        private int miLit = -1;
        private int miRows;
        private Vector2 mOLastPointer;

        // The preview: its own atlas (made here, destroyed here), the frame shown.
        private UWCritterAtlas mOAtlas;
        private bool mbPreviewStale = true;

        // The atlas is the other game's creature (its slots and pixels are that game's: CoopOtherGame).
        private bool mbForeignAtlas;
        private float mfPreviewSince;

        public void Open(DataImport pOData, bool pbSecondGame, CoopLook pOLook, string psPeer)
        {
            if (IsOpen || pOData == null)
                return;

            UWFont lOFont = pOData.Fonts != null ? pOData.Fonts.Get(UWFonts.FontType.CharacterGeneration) : null;

            if (lOFont == null || !lOFont.IsLoaded)
            {
                Debug.LogWarning("[Coop] appearance screen: the character creation's font is not loaded");

                return;
            }

            // Another game since the last time: nothing made for the old one is any use.
            if (mOData != pOData || mbSecond != pbSecondGame)
                Destroy();

            mOData = pOData;
            mbSecond = pbSecondGame;
            mOLayout = pbSecondGame ? Uw2 : Uw1;
            mOFont = lOFont;
            mOSmallFont = pOData.Fonts.Get(UWFonts.FontType.Normal);
            mOInk =UWScreenUi.GetColour(pOData.Palettes, 3, mOLayout.TextIndex);
            mOLook = pOLook != null ? pOLook.Copy() : new CoopLook();
            msPeer = string.IsNullOrEmpty(psPeer) ? "the other player" : psPeer;
            mOChoices = CoopLook.Choices(pOData, pbSecondGame, mOLook.Race);

            fEnsureCanvas();

            if (mOCanvas == null)
                return;

            mOCanvas.gameObject.SetActive(true);
            IsOpen = true;
            mbPreviewStale = true;
            mfPreviewSince = Time.unscaledTime;

            UWControlScheme lOControls = UWControlScheme.Shared;

            if (lOControls != null)
                lOControls.HoldUiModal(ModalReason);

            UWPointer.IsShown = true;
            fShowPage(PageEnum.Main, 0);
            Debug.Log("[Coop] appearance screen open: " + mOLook.Describe() + ", " + mOChoices.Count + " figures to choose from ("
                + mOChoices.FindAll(c => CoopLook.IsOtherGame(c.ObjectId)).Count + " of the other game); hidden from "
                + CoopMountainFolk.RaceName(mOLook.Race) + ": " + string.Join(", ", CoopLook.Hidden(pOData, pbSecondGame, mOLook.Race)));
        }

        public void Close(bool pbKeep)
        {
            if (!IsOpen)
                return;

            IsOpen = false;
            mOPortraits.Close();
            mOBodies.Close();

            if (mOCanvas != null)
                mOCanvas.gameObject.SetActive(false);

            UWControlScheme lOControls = UWControlScheme.Shared;

            if (lOControls != null)
                lOControls.ReleaseUiModal(ModalReason);

            fDropAtlas();
            Debug.Log("[Coop] appearance screen closed: " + (pbKeep ? "kept " + mOLook.Describe() : "nothing kept"));

            if (pbKeep && Kept != null)
                Kept(mOLook.Copy());
        }

        private const string ModalReason = "co-op appearance";

        public void Destroy()
        {
            Close(false);
            mOPortraits.Destroy();
            mOBodies.Destroy();
            fClearButtons();
            fDropAtlas();

            foreach (Texture2D lOTexture in mOImages.Values)
                Object.Destroy(lOTexture);

            foreach (Texture2D lOTexture in mOSwatchTextures.Values)
                Object.Destroy(lOTexture);

            if (mOBook != null)
                Object.Destroy(mOBook);

            if (mOCanvas != null)
                Object.Destroy(mOCanvas.gameObject);

            mOImages.Clear();
            mOSwatchTextures.Clear();
            mOBook = null;
            mOCanvas = null;
        }

        // Once a frame while open: the keys, the pointer and the walking figure. pbLookKey: the key that opened it.
        public void Tick(bool pbLookKey)
        {
            if (!IsOpen)
                return;

            fPreview();

            // The portrait grid over this screen takes the input while it is open.
            if (mOPortraits.IsOpen)
            {
                mOPortraits.Tick();

                return;
            }

            if (mOBodies.IsOpen)
            {
                mOBodies.Tick();

                return;
            }

            if (pbLookKey)
            {
                Close(true);

                return;
            }

            if (UWBack.Takes(UWBackOwner.CharacterCreation))
            {
                if (mePage == PageEnum.Main)
                    Close(false);
                else
                    fShowPage(PageEnum.Main, 0);

                return;
            }

            Keyboard lOKeyboard = Keyboard.current;
            int liLit = miLit;

            // The pointer lights what it moves onto (a pointer at rest leaves the arrows' light alone) and chooses what
            // it clicks.
            bool lbMoved = UWPointer.HasMouse && (UWPointer.Position - mOLastPointer).sqrMagnitude > 0.5f;

            if (UWPointer.HasMouse)
                mOLastPointer = UWPointer.Position;

            for (int liAt = 0; liAt < mOButtons.Count; liAt++)
            {
                if (UWPointer.HasMouse && UWScreenUi.IsMouseOver(mOButtons[liAt].Image))
                {
                    if (lbMoved)
                        liLit = liAt;

                    if (UWScreenUi.WasLeftClicked())
                    {
                        fLight(liAt);
                        fChoose(liAt);

                        return;
                    }
                }
            }

            if (lOKeyboard != null && mOButtons.Count > 0)
            {
                if (lOKeyboard.downArrowKey.wasPressedThisFrame)
                    liLit = fMove(miColumns);
                else if (lOKeyboard.upArrowKey.wasPressedThisFrame)
                    liLit = fMove(-miColumns);
                else if (lOKeyboard.rightArrowKey.wasPressedThisFrame)
                    liLit = fMove(1);
                else if (lOKeyboard.leftArrowKey.wasPressedThisFrame)
                    liLit = fMove(-1);
                else if ((lOKeyboard.enterKey.wasPressedThisFrame || lOKeyboard.numpadEnterKey.wasPressedThisFrame) && miLit >= 0)
                {
                    fChoose(miLit);

                    return;
                }
            }

            fLight(liLit);
        }

        // ------------------------------------------------------------------ for the tests

        // The answers of the page shown, as written on the buttons.
        public List<string> Answers()
        {
            List<string> lsAnswers = new List<string>();

            foreach (Button lOButton in mOButtons)
                lsAnswers.Add(lOButton.Label != null ? lOButton.Label.name : string.Empty);

            return lsAnswers;
        }

        // Chooses the answer with this text on the page shown, as a click would; false when there is none.
        public bool Press(string psAnswer)
        {
            for (int liAt = 0; liAt < mOButtons.Count; liAt++)
            {
                if (mOButtons[liAt].Label != null && string.Equals(mOButtons[liAt].Label.name, psAnswer, StringComparison.OrdinalIgnoreCase))
                {
                    fLight(liAt);
                    fChoose(liAt);

                    return true;
                }
            }

            return false;
        }

        // ------------------------------------------------------------------ the pages

        private void fShowPage(PageEnum pePage, int piLit)
        {
            mePage = pePage;
            fClearButtons();
            miLit = -1;

            switch (pePage)
            {
                case PageEnum.Main:
                    // Figure and Portrait, Size and the four colour fields, Body beside the last, Done and Cancel in the last row.
                    // What the race may not change is left out (CoopRaces: the Trilkhai's figure, face and body, the goblins'
                    // body, the paperdoll their figure's front), the others closing up; piLit names an answer by its place
                    // above.
                    miColumns = 2;
                    fQuestion("Your appearance", 5);

                    int liNext = 0;
                    int liLitAt = 0;

                    void lAdd(int piPlace, string psText, Action pOChosen, Color32? pOSwatch = null)
                    {
                        if (piPlace == piLit)
                            liLitAt = liNext;

                        fAnswer(liNext++, psText, pOChosen, pOSwatch);
                    }

                    if (CoopRaces.ChoosesFigure(mOLook.Race))
                        lAdd(0, "Figure", () => fShowPage(PageEnum.Figure, fFigureLit()));

                    if (CoopRaces.ChoosesPortrait(mOLook.Race))
                        lAdd(1, "Portrait", fOpenPortraits);

                    lAdd(MainSize, "Size", () => fShowPage(PageEnum.Size, mOLook.Size));

                    for (int liField = 0; liField < CoopLook.FieldCount; liField++)
                    {
                        int liThis = liField;

                        lAdd(MainFirstField + liField, CoopLook.FieldNames[liField], () =>
                        {
                            miField = liThis;
                            fShowPage(PageEnum.Field, fSwatchOf(mOLook.Tints[liThis]));
                        }, fTintSwatch(mOLook.Tints[liField]));
                    }

                    if (CoopRaces.ChoosesBody(mOLook.Race))
                        lAdd(MainBody, "Body", fOpenBodies);

                    lAdd(8, "Done", () => Close(true));
                    lAdd(9, "Cancel", () => Close(false));
                    piLit = liLitAt;
                    break;

                case PageEnum.Figure:
                    fFigurePage();
                    break;

                case PageEnum.Field:
                    fFieldPage();
                    break;

                case PageEnum.Size:
                    miColumns = 1;
                    fQuestion("How tall?", 4);

                    for (int liSize = 0; liSize < CoopLook.SizeNames.Length; liSize++)
                    {
                        byte lySize = (byte)liSize;

                        fAnswer(liSize, CoopLook.SizeNames[liSize], () =>
                        {
                            mOLook.Size = lySize;
                            mbPreviewStale = true;
                            fShowPage(PageEnum.Main, MainSize);
                        });
                    }

                    fAnswer(CoopLook.SizeNames.Length, "Back", () => fShowPage(PageEnum.Main, MainSize));
                    break;
            }

            fLeftPage();
            fLight(Mathf.Clamp(piLit, 0, Mathf.Max(0, mOButtons.Count - 1)));
        }

        // Fourteen figures a page, the usual one first; More turns the page. A figure chosen shows on the left page at
        // once and the list stays (per user 2026-12-08: "make it so the figure list doesn't go away to show the other
        // buttons behind it until you're 'Done' so you can click-click-click through the figures more easily").
        private void fFigurePage()
        {
            miColumns = 2;

            int liCount = mOChoices.Count + 1;
            int liPerPage = FigureRows * 2;
            int liPages = Mathf.Max(1, (liCount + liPerPage - 1) / liPerPage);

            miFigurePage = Mathf.Clamp(miFigurePage, 0, liPages - 1);
            fQuestion(liPages > 1 ? "Which figure? (" + (miFigurePage + 1) + " of " + liPages + ")" : "Which figure?", FigureRows + 1);

            int liSlot = 0;

            for (int liAt = miFigurePage * liPerPage; liAt < liCount && liSlot < liPerPage; liAt++, liSlot++)
            {
                ushort luId = liAt == 0 ? (ushort)0 : mOChoices[liAt - 1].ObjectId;
                string lsName = liAt == 0 ? "Usual" : mOChoices[liAt - 1].Name;

                int liThis = liSlot;

                fAnswer(liSlot, lsName, () =>
                {
                    mOLook.ObjectId = luId;
                    mbPreviewStale = true;
                    mfPreviewSince = Time.unscaledTime;
                    fShowPage(PageEnum.Figure, liThis);
                });
            }

            liSlot = FigureRows * 2;

            if (liPages > 1)
            {
                fAnswer(liSlot, "More", () =>
                {
                    miFigurePage = (miFigurePage + 1) % liPages;
                    fShowPage(PageEnum.Figure, 0);
                });
            }

            fAnswer(liSlot + 1, "Done", () => fShowPage(PageEnum.Main, 0));
        }

        private int fFigureLit()
        {
            int liAt = mOLook.ObjectId == 0 ? 0 : mOChoices.FindIndex(c => c.ObjectId == mOLook.ObjectId) + 1;

            miFigurePage = Mathf.Max(0, liAt) / (FigureRows * 2);

            return Mathf.Max(0, liAt) % (FigureRows * 2);
        }

        // The colours in two columns, then brighter and darker, then back.
        private void fFieldPage()
        {
            miColumns = 2;

            Color32 lOTint = mOLook.Tints[miField];

            fQuestion(CoopLook.FieldNames[miField] + (lOTint.a != 0 ? ", brightness " + CoopLook.BrightnessOf(lOTint) : ""), 8);

            for (int liSwatch = 0; liSwatch < CoopLook.Swatches.Length; liSwatch++)
            {
                Color32 lOSwatch = CoopLook.Swatches[liSwatch];
                int liThis = liSwatch;

                fAnswer(liSwatch, SwatchNames[liSwatch], () =>
                {
                    Color32 lOOld = mOLook.Tints[miField];

                    mOLook.Tints[miField] = lOSwatch.a == 0 ? CoopLook.None : CoopLook.WithBrightness(lOSwatch, CoopLook.BrightnessOf(lOOld));
                    mbPreviewStale = true;
                    fShowPage(PageEnum.Field, liThis);
                }, fTintSwatch(lOSwatch.a == 0 ? CoopLook.None : CoopLook.WithBrightness(lOSwatch, CoopLook.BrightnessDefault)));
            }

            int liRow = CoopLook.Swatches.Length;

            fAnswer(liRow, "Brighter", () => fBrightness(CoopLook.BrightnessStep, liRow));
            fAnswer(liRow + 1, "Darker", () => fBrightness(-CoopLook.BrightnessStep, liRow + 1));
            fAnswer(liRow + 2, "Back", () => fShowPage(PageEnum.Main, MainFirstField + miField));
        }

        private void fBrightness(int piStep, int piLit)
        {
            Color32 lOTint = mOLook.Tints[miField];

            if (lOTint.a != 0)
            {
                mOLook.Tints[miField] = CoopLook.WithBrightness(lOTint, CoopLook.BrightnessOf(lOTint) + piStep);
                mbPreviewStale = true;
            }

            fShowPage(PageEnum.Field, piLit);
        }

        private int fSwatchOf(Color32 pOTint)
        {
            for (int liAt = 1; liAt < CoopLook.Swatches.Length; liAt++)
            {
                Color32 lOSwatch = CoopLook.Swatches[liAt];

                if (pOTint.a != 0 && lOSwatch.r == pOTint.r && lOSwatch.g == pOTint.g && lOSwatch.b == pOTint.b)
                    return liAt;
            }

            return 0;
        }

        private void fChoose(int piAt)
        {
            if (piAt < 0 || piAt >= mOButtons.Count)
                return;

            Action lOChosen = mOButtons[piAt].Chosen;

            if (lOChosen != null)
                lOChosen();
        }

        // ------------------------------------------------------------------ the left page

        private void fLeftPage()
        {
            Layout lOAt = mOLayout;
            string lsFigure = mOLook.ObjectId == 0 ? "Usual figure" : fFigureName(mOLook.ObjectId);

            UWScreenUi.SetText(mOTitle, mOFont, "As " + msPeer + " sees you", mOInk, lOAt.TitleWidth, true);
            UWScreenUi.SetText(mOName, mOFont, lsFigure, mOInk, lOAt.SizeRight - lOAt.NameLeft, false);

            // Each field's colour as its square (at its brightness); the brightness in numbers is on the field's page.
            for (int liField = 0; liField < CoopLook.FieldCount; liField++)
            {
                UWScreenUi.SetText(mOFieldLabels[liField], mOFont, CoopLook.FieldNames[liField], mOInk, lOAt.SizeRight - lOAt.FieldsLeft - 10, false);
                fSetTintSwatch(mOFieldSwatches[liField], mOLook.Tints[liField]);
            }

            UWScreenUi.SetText(mOHelp, mOFont, new List<string> { "Size: " + CoopLook.SizeNames[mOLook.Size], "", "Enter chooses,", "Escape goes back,", KeyName + " keeps it." },
                mOInk, lOAt.HelpWidth, false);
        }

        private string fFigureName(ushort puId)
        {
            CoopLook.Choice lOChoice = mOChoices.Find(c => c.ObjectId == puId);

            return lOChoice != null ? lOChoice.Name : "Object 0x" + puId.ToString("X2");
        }

        // The figure as the other player will see it: walking, turning one side further every second and a half.
        private void fPreview()
        {
            if (mbPreviewStale)
            {
                mbPreviewStale = false;
                fBuildAtlas();
            }

            if (mOAtlas == null || mOAtlas.Texture == null)
            {
                mOFigure.enabled = false;

                return;
            }

            float lfFor = Time.unscaledTime - mfPreviewSince;
            int liView = (4 + Mathf.FloorToInt(lfFor / 1.5f)) % 8;
            bool lbSecondSlots = mbSecond != mbForeignAtlas;
            int liSlot = lbSecondSlots ? UWCritterAtlasBuilder.Uw2Slot(1, liView) : UWCritterAnimations.SlotWalkFirstDirection + liView;
            int[] liFrames = mOAtlas.GetFramesForSlot(liSlot);

            if (liFrames == null || liFrames.Length == 0)
            {
                liSlot = lbSecondSlots ? UWCritterAtlasBuilder.Uw2Slot(0, liView) : UWCritterAnimations.SlotIdleFirstDirection + liView;
                liFrames = mOAtlas.GetFramesForSlot(liSlot);
            }

            if (liFrames == null || liFrames.Length == 0)
            {
                mOFigure.enabled = false;

                return;
            }

            int liFrame = liFrames[Mathf.FloorToInt(lfFor * 8f) % liFrames.Length];

            if (liFrame < 0 || liFrame >= mOAtlas.UvRects.Length || mOAtlas.Sizes[liFrame].x <= 0)
            {
                mOFigure.enabled = false;

                return;
            }

            // Its feet on the box's floor, its middle in the box's middle; at the chosen size, never wider or taller
            // than the box.
            Vector2Int lOSize = mOAtlas.Sizes[liFrame];
            Vector2Int lOHotspot = mOAtlas.Hotspots[liFrame];
            Layout lOAt = mOLayout;
            // The other game's creature: its pixels as the world draws them against this game's (PixelScale).
            Vector2 lOPixel = PixelScale(mbSecond, mbForeignAtlas);
            float lfAcross = lOPixel.x;
            float lfUp = lOPixel.y;
            float lfScale = CoopLook.SizeFactor(mOLook.Size);

            lfScale = Mathf.Min(lfScale, (lOAt.BoxHeight - 6) / (float)Mathf.Max(1, mOAtlas.MaxSize.y * lfUp), (lOAt.BoxWidth - 4) / (float)Mathf.Max(1, mOAtlas.MaxSize.x * lfAcross));

            float lfScaleX = lfScale * lfAcross;
            float lfScaleY = lfScale * lfUp;
            RectTransform lORect = (RectTransform)mOFigure.transform;
            float lfFloor = lOAt.BoxTop + lOAt.BoxHeight - 4;
            float lfMiddle = lOAt.BoxLeft + (lOAt.BoxWidth / 2f);

            mOFigure.texture = mOAtlas.Texture;
            mOFigure.uvRect = mOAtlas.UvRects[liFrame];
            lORect.sizeDelta = new Vector2(lOSize.x * lfScaleX, lOSize.y * lfScaleY);
            lORect.anchoredPosition = new Vector2(Mathf.Round(lfMiddle - (lOHotspot.x * lfScaleX)), -Mathf.Round(lfFloor - (lOHotspot.y * lfScaleY)));
            mOFigure.enabled = true;
        }

        private void fBuildAtlas()
        {
            fDropAtlas();
            mOAtlas = BuildFigureAtlas(mOData, mbSecond, mOLook, CoopGame.IsFemale, true, out mbForeignAtlas, out _);
        }

        // How the preview draws an atlas pixel across and up: the running game's creatures one to one; the other game's
        // as the world draws them against this game's - the first game's 4:5, the second's square at 3/4, each game's
        // creatures at their size against its own man (CoopOtherGame.Scale).
        public static Vector2 PixelScale(bool pbSecondGame, bool pbOtherGame)
        {
            if (!pbOtherGame)
                return Vector2.one;

            bool lbSecondArt = !pbSecondGame;
            float lfScale = CoopOtherGame.Scale;
            float lfUnitsAcross = (lbSecondArt ? UWCritterArtUw2.CreaturePixelScale : 1f) * lfScale;
            float lfUnitsUp = (lbSecondArt ? UWCritterArtUw2.CreaturePixelScale : UWSpriteScale.PixelHeight) * lfScale;

            return pbSecondGame
                ? new Vector2(lfUnitsAcross / UWCritterArtUw2.CreaturePixelScale, lfUnitsUp / UWCritterArtUw2.CreaturePixelScale)
                : new Vector2(lfUnitsAcross, lfUnitsUp / UWSpriteScale.PixelHeight);
        }

        // The look's figure's pictures (this screen's preview, CoopEye's measure, CoopBodies' figure): CoopLook.FigureOf,
        // the other game's (pbForeign) from its files. pbTints: in the look's colours. Null where there are none;
        // DropFigureAtlas frees it.
        public static UWCritterAtlas BuildFigureAtlas(DataImport pOData, bool pbSecondGame, CoopLook pOLook, bool pbFemale, bool pbTints,
            out bool pbForeign, out int piObjectId)
        {
            pbForeign = false;
            piObjectId = 0;

            if (pOData == null || pOLook == null)
                return null;

            int liObjectId = CoopLook.FigureOf(pOData, pbSecondGame, pOLook, pbFemale);

            piObjectId = liObjectId;
            pbForeign = CoopLook.IsOtherGame(liObjectId);

            return BuildCreatureAtlas(pOData, pbSecondGame, liObjectId, pbTints ? CoopLook.Recolour(pOData.Palettes.GetPalette(0), pOLook.Tints) : null);
        }

        // A creature's atlas in the running game's palette (pyRecolour on it, null for its own colours); the other game's
        // (CoopLook.OtherGame) from its files, its colours first onto the nearest of this palette (CoopOtherGame.PortMap).
        public static UWCritterAtlas BuildCreatureAtlas(DataImport pOData, bool pbSecondGame, int piObjectId, byte[] pyRecolour)
        {
            if (pOData == null)
                return null;

            int liId = piObjectId & 0xFF;
            int liType = liId - UWCritterAnimations.NpcFirstObjectId;
            UWPalette lOPalette = pOData.Palettes.GetPalette(0);

            if (CoopLook.IsOtherGame(piObjectId))
            {
                byte[] lyPort = CoopOtherGame.PortMap(lOPalette);

                if (lyPort == null)
                    return null;

                byte[] lyMap = CoopOtherGame.Then(lyPort, pyRecolour) ?? lyPort;

                if (pbSecondGame)
                {
                    UWCritterAnimations lOFirst = CoopOtherGame.FirstArt;
                    int liAnimation = lOFirst != null ? lOFirst.GetAnimationForObject(liId) : -1;

                    return liAnimation < 0 ? null
                        : UWCritterAtlasBuilder.Build(pOData, lOFirst, lOPalette, liAnimation, lOFirst.GetAuxPaletteForObject(liId), FilterMode.Point, 0, lyMap);
                }

                UWCritterArtUw2 lOSecond = CoopOtherGame.SecondArt;
                int liOtherMap = lOSecond != null ? lOSecond.MapOf(liType) : UWCritterArtUw2.NoMap;

                return liOtherMap == UWCritterArtUw2.NoMap ? null
                    : UWCritterAtlasBuilder.BuildUw2(pOData, lOSecond, lOPalette, liOtherMap, lOSecond.DrawPaletteOf(liType, 0), FilterMode.Point, 0, lyMap);
            }

            if (pbSecondGame)
            {
                UWCritterArtUw2 lOArt = pOData.GameData != null ? pOData.GameData.CritterArtUw2 : null;
                int liMap = lOArt != null && lOArt.IsLoaded ? lOArt.MapOf(liType) : UWCritterArtUw2.NoMap;

                if (liMap != UWCritterArtUw2.NoMap)
                    return UWCritterAtlasBuilder.BuildUw2(pOData, liMap, lOArt.DrawPaletteOf(liType, 0), FilterMode.Point, 0, pyRecolour);
            }
            else if (pOData.CritterAnimations != null && pOData.CritterAnimations.IsLoaded)
            {
                int liAnimation = pOData.CritterAnimations.GetAnimationForObject(liId);

                if (liAnimation >= 0)
                    return UWCritterAtlasBuilder.Build(pOData, liAnimation, pOData.CritterAnimations.GetAuxPaletteForObject(liId), FilterMode.Point, 0, pyRecolour);
            }

            return null;
        }

        public static void DropFigureAtlas(UWCritterAtlas pOAtlas)
        {
            if (pOAtlas == null)
                return;

            if (pOAtlas.Texture != null)
                Object.Destroy(pOAtlas.Texture);

            if (pOAtlas.IndexTexture != null)
                Object.Destroy(pOAtlas.IndexTexture);
        }

        private void fDropAtlas()
        {
            if (mOAtlas == null)
                return;

            DropFigureAtlas(mOAtlas);
            mOAtlas = null;

            if (mOFigure != null)
            {
                mOFigure.texture = null;
                mOFigure.enabled = false;
            }
        }

        // ------------------------------------------------------------------ the right page

        private void fQuestion(string psText, int piRows)
        {
            UWScreenUi.SetText(mOQuestion, mOFont, psText, mOInk, (ButtonWidth * 2) + 8, true);
            UWScreenUi.Place(mOQuestion, mOLayout.FirstColumn, fRowTop(piRows, -1) + ((ButtonHeight - mOFont.Height) / 2));
            miRows = piRows;
        }

        // The book's button at this place (left to right, top to bottom), its text on it.
        private void fAnswer(int piPlace, string psText, Action pOChosen, Color32? pOSwatch = null)
        {
            int liLeft = miColumns == 1 ? (mOLayout.FirstColumn + mOLayout.SecondColumn) / 2 : piPlace % 2 == 0 ? mOLayout.FirstColumn : mOLayout.SecondColumn;
            int liTop = fRowTop(miRows, piPlace / miColumns);
            Button lOButton = new Button { Image = UWUiKit.CreateRawImageAt(mOFrame, "Answer", liLeft, liTop), Chosen = pOChosen };

            UWScreenUi.SetTexture(lOButton.Image, fButtonImage(ButtonImage, false));

            int liTextLeft = 0;
            int liTextWidth = ButtonWidth;

            if (pOSwatch.HasValue)
            {
                lOButton.Swatch = UWUiKit.CreateRawImageAt((RectTransform)lOButton.Image.transform, "Swatch", 4, (ButtonHeight - 7) / 2);
                fSetColourSwatch(lOButton.Swatch, pOSwatch);
                liTextLeft = 11;
                liTextWidth = ButtonWidth - 13;
            }

            UWFont lOFont = fWidth(psText) <= liTextWidth - 2 || mOSmallFont == null || !mOSmallFont.IsLoaded ? mOFont : mOSmallFont;

            lOButton.Label = UWUiKit.CreateRawImageAt((RectTransform)lOButton.Image.transform, psText, liTextLeft, (ButtonHeight - lOFont.Height) / 2);
            UWScreenUi.SetText(lOButton.Label, lOFont, psText, mOInk, liTextWidth, true);

            if (!mbSecond)
            {
                lOButton.Focus = UWUiKit.CreateRawImageAt((RectTransform)lOButton.Image.transform, "Focus", 0, 0);
                UWScreenUi.SetTexture(lOButton.Focus, fButtonImage(ButtonFocusImage, true));
                lOButton.Focus.enabled = false;
            }

            mOButtons.Add(lOButton);
        }

        private static int fRowTop(int piRows, int piRow)
        {
            return Mathf.RoundToInt(RowCentre - (((piRows / 2) - piRow) * RowPitch));
        }

        private int fMove(int piStep)
        {
            int liLit = miLit + piStep;

            return liLit < 0 ? 0 : liLit >= mOButtons.Count ? mOButtons.Count - 1 : liLit;
        }

        // The lit answer: the first game lays its focus frame over it, the second swaps in its lit button.
        private void fLight(int piAt)
        {
            if (piAt < 0 || piAt >= mOButtons.Count || piAt == miLit)
                return;

            miLit = piAt;

            for (int liAt = 0; liAt < mOButtons.Count; liAt++)
            {
                Button lOButton = mOButtons[liAt];

                if (lOButton.Focus != null)
                    lOButton.Focus.enabled = liAt == miLit;
                else
                    lOButton.Image.texture = fButtonImage(liAt == miLit ? ButtonLitImage : ButtonImage, false);
            }
        }

        private void fClearButtons()
        {
            foreach (Button lOButton in mOButtons)
            {
                if (lOButton.Image != null)
                    Object.Destroy(lOButton.Image.gameObject);
            }

            mOButtons.Clear();
        }

        // ------------------------------------------------------------------ pictures

        private void fEnsureCanvas()
        {
            if (mOCanvas != null)
                return;

            mOBook = fPicture(UWTexture.TextureTypes.CHARGEN, 0, false);

            if (mOBook == null)
            {
                Debug.LogWarning("[Coop] appearance screen: the character creation's book picture is not there");

                return;
            }

            mOCanvas = UWScreenUi.CreateCanvas(null, "Coop Appearance", SortingOrder, out mOFrame);
            Object.DontDestroyOnLoad(mOCanvas.gameObject);

            RawImage lOBook = UWUiKit.CreateRawImageAt(mOFrame, "Book", 0, 0);

            UWScreenUi.SetTexture(lOBook, mOBook);

            Layout lOAt = mOLayout;

            mOFigure = UWUiKit.CreateRawImageAt(mOFrame, "Figure", lOAt.BoxLeft, lOAt.BoxTop);
            mOFigure.enabled = false;
            mOTitle = UWUiKit.CreateRawImageAt(mOFrame, "Title", lOAt.TitleLeft, lOAt.TitleTop);
            mOName = UWUiKit.CreateRawImageAt(mOFrame, "Name", lOAt.NameLeft, lOAt.NameTop);

            for (int liField = 0; liField < CoopLook.FieldCount; liField++)
            {
                int liTop = lOAt.FieldsTop + (liField * lOAt.FieldPitch);

                mOFieldSwatches[liField] = UWUiKit.CreateRawImageAt(mOFrame, "FieldSwatch", lOAt.FieldsLeft, liTop);
                mOFieldLabels[liField] = UWUiKit.CreateRawImageAt(mOFrame, "Field", lOAt.FieldsLeft + 10, liTop);
            }

            mOHelp = UWUiKit.CreateRawImageAt(mOFrame, "Help", lOAt.HelpLeft, lOAt.HelpTop);
            mOQuestion = UWUiKit.CreateRawImageAt(mOFrame, "Question", lOAt.FirstColumn, 0);
        }

        private Texture2D fButtonImage(int piIndex, bool pbZeroTransparent)
        {
            int liKey = (piIndex * 2) + (pbZeroTransparent ? 1 : 0);

            if (!mOImages.TryGetValue(liKey, out Texture2D lOTexture))
            {
                lOTexture = fPicture(UWTexture.TextureTypes.CHRBTNS, piIndex, pbZeroTransparent);
                mOImages[liKey] = lOTexture;
            }

            return lOTexture;
        }

        // The first game's pictures as its character creation builds them; the second game's opaque as its creation
        // builds them (UWCharacterCreationScreenUw2.fBuild: index 0 is the buttons' black outline there, not a hole).
        private Texture2D fPicture(UWTexture.TextureTypes peType, int piIndex, bool pbZeroTransparent)
        {
            if (!mbSecond)
                return UWScreenUi.BuildTexture(mOData.Textures, peType, piIndex, FilterMode.Point, pbZeroTransparent);

            UWTexture lOPicture;

            try
            {
                lOPicture = mOData.Textures != null ? mOData.Textures.GetTextureByType(peType, piIndex) : null;
            }
            catch (ArgumentOutOfRangeException)
            {
                lOPicture = null;
            }

            if (lOPicture == null || lOPicture.PaletteIndices == null || lOPicture.Width <= 0 || lOPicture.Height <= 0)
                return null;

            byte[] lyRgba = UWUploadPixels.FromTexture(lOPicture, UWColourVision.Filter);
            byte[] lyIndices = lOPicture.PaletteIndices;
            int liWidth = lOPicture.Width;
            int liHeight = lOPicture.Height;

            for (int liRow = 0; liRow < liHeight; liRow++)
            {
                for (int liColumn = 0; liColumn < liWidth; liColumn++)
                {
                    int liIndex = (liRow * liWidth) + liColumn;
                    bool lbClear = pbZeroTransparent && liIndex < lyIndices.Length && lyIndices[liIndex] == 0;

                    lyRgba[((((liHeight - 1 - liRow) * liWidth) + liColumn) * UWUploadPixels.BytesPerPixel) + 3] = lbClear ? (byte)0 : (byte)255;
                }
            }

            return UWTextureFactory.Upload(lyRgba, liWidth, liHeight, FilterMode.Point, TextureWrapMode.Clamp, "Coop appearance " + peType + " " + piIndex);
        }

        // A tint's colour as a small square, the nearest colour of the game's palette at its brightness; none for no
        // tint. The squares stay.
        private Color32? fTintSwatch(Color32 pOTint)
        {
            return pOTint.a == 0 ? (Color32?)null : CoopLook.OnPalette(mOData.Palettes.GetPalette(0), pOTint);
        }

        private void fSetTintSwatch(RawImage pOImage, Color32 pOTint)
        {
            fSetColourSwatch(pOImage, fTintSwatch(pOTint));
        }

        private void fSetColourSwatch(RawImage pOImage, Color32? pOColour)
        {
            if (pOImage == null)
                return;

            if (!pOColour.HasValue)
            {
                pOImage.enabled = false;

                return;
            }

            Color32 lOColour = pOColour.Value;
            int liKey = (lOColour.r << 16) | (lOColour.g << 8) | lOColour.b;

            if (!mOSwatchTextures.TryGetValue(liKey, out Texture2D lOTexture))
            {
                // A black edge around the colour, as the game frames its pictures.
                byte[] lyRgba = new byte[7 * 7 * UWUploadPixels.BytesPerPixel];

                for (int liY = 0; liY < 7; liY++)
                {
                    for (int liX = 0; liX < 7; liX++)
                    {
                        bool lbEdge = liX == 0 || liY == 0 || liX == 6 || liY == 6;
                        int liAt = ((liY * 7) + liX) * UWUploadPixels.BytesPerPixel;

                        lyRgba[liAt] = lbEdge ? (byte)0 : lOColour.r;
                        lyRgba[liAt + 1] = lbEdge ? (byte)0 : lOColour.g;
                        lyRgba[liAt + 2] = lbEdge ? (byte)0 : lOColour.b;
                        lyRgba[liAt + 3] = 255;
                    }
                }

                lOTexture = UWTextureFactory.Upload(lyRgba, 7, 7, FilterMode.Point, TextureWrapMode.Clamp, "Coop swatch");
                mOSwatchTextures[liKey] = lOTexture;
            }

            UWScreenUi.SetTexture(pOImage, lOTexture);
        }

        private int fWidth(string psText)
        {
            return mOFont != null && !string.IsNullOrEmpty(psText) ? mOFont.MeasureText(psText, 0, UWFontRenderer.CharacterSpacing) : 0;
        }
    }
}
