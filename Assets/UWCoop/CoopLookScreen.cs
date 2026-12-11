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
    // The appearance screen: how the other player sees this one (CoopLook): a creature's pictures, the colours of its parts
    // (Colors: skin, hair, armour and so on, each with sliders for hue, saturation and brightness - CoopColours) and a size.
    // The creation screen opens it too (InCreation, CoopCreationPortrait): without Portrait and Body, which that screen has.
    //
    // Drawn as the game's own character creation is: its book (CHARGEN, palette 3), its buttons (CHRBTNS.GR) and its
    // font (FONTCHAR.SYS) in its ink, on the classic 320x200 screen. The left page shows the figure as the other player
    // will see it, walking and turning, with the colours of its parts and the size; the right page asks, its answers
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

        // The main page's answers in order: Figure, Portrait, Size, Colors, Body, Done, Cancel.
        private const int MainSize = 2;
        private const int MainColours = 3;
        private const int MainBody = 4;

        private enum PageEnum { Main, Figure, Colours, Part, Size }

        // A part's three sliders.
        private const int SliderHue = 0;
        private const int Sliders = 3;
        private const int BarHeight = 7;
        private const int KnobWidth = 3;
        private const int KnobHeight = 11;
        private static readonly string[] SliderNames = { "Hue", "Saturation", "Brightness" };

        private sealed class Slider
        {
            public RawImage Label;
            public RawImage Bar;
            public RawImage Knob;
            public Texture2D Picture;
            public int Left, Top, Width;
        }

        // The creation screen's: its own buttons choose the face and the body (and the mountain folk's figure).
        public bool InCreation;

        // Whose usual figure is shown, where the game does not know yet (the creation screen).
        public bool? Female;

        private bool fFemale => Female ?? CoopGame.IsFemale;

        // Portrait: every face of the game (the character creation's grid).
        private readonly CoopPortraitGrid mOPortraits = new CoopPortraitGrid();

        public CoopPortraitGrid Portraits => mOPortraits;

        // Body: the paperdoll's bodies (CoopBodies) in the same grid.
        private readonly CoopPortraitGrid mOBodies = new CoopPortraitGrid();

        public CoopPortraitGrid Bodies => mOBodies;

        private void fOpenBodies()
        {
            mOBodies.OpenBodies(mOData, mbSecond, mOLook.Body, mOLook, fFemale, pyBody =>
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

        private sealed class Button
        {
            public RawImage Image;
            public RawImage Label;
            public RawImage Swatch;
            public RawImage Focus;
            public Action Chosen;
            public int Row, Column;
        }

        public bool IsOpen { get; private set; }

        // Done: the look to keep (a copy of its own).
        public Action<CoopLook> Kept;

        // The key that opens and keeps it, as the help names it; none in the creation screen.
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
        private readonly RawImage[] mOPartLabels = new RawImage[CoopColours.Parts];
        private readonly RawImage[] mOPartSwatches = new RawImage[CoopColours.Parts];

        // The parts of the figure shown (null: none are tagged), the part and the slider chosen, the slider dragged.
        private CoopColours.Figure mOParts;
        private readonly Slider[] mOSliders = new Slider[Sliders];
        private int miSlider = -1;
        private int miDrag = -1;
        private float mfHeldSince;
        private float mfBuiltAt;
        private Texture2D mOKnob;
        private readonly List<Button> mOButtons = new List<Button>();
        private readonly Dictionary<int, Texture2D> mOImages = new Dictionary<int, Texture2D>();
        private readonly Dictionary<int, Texture2D> mOSwatchTextures = new Dictionary<int, Texture2D>();
        private Texture2D mOBook;
        private List<CoopLook.Choice> mOChoices;
        private string msPeer;

        private CoopLook mOLook;
        private PageEnum mePage;
        private int miPart;
        private int miFigurePage;
        private int miColumns = 2;
        private int miLit = -1;
        private int miRows;
        private Vector2 mOLastPointer;

        // The preview: its own atlas (made here, destroyed here), the frame shown.
        private UWCritterAtlas mOAtlas;
        private bool mbPreviewStale = true;
        private Vector2Int mvShown; // the widest picture shown, and the highest above the feet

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
            msPeer = psPeer;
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
            miDrag = -1;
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

            if (mOKnob != null)
                Object.Destroy(mOKnob);

            mOKnob = null;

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
                else if (mePage == PageEnum.Part)
                    fShowPage(PageEnum.Colours, 0);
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

            if (mePage == PageEnum.Part && fSlidersTakeInput(lOKeyboard, lbMoved))
                return;

            for (int liAt = 0; liAt < mOButtons.Count; liAt++)
            {
                if (UWPointer.HasMouse && UWScreenUi.IsMouseOver(mOButtons[liAt].Image))
                {
                    if (lbMoved)
                    {
                        liLit = liAt;
                        fFocusSlider(-1);
                    }

                    if (UWScreenUi.WasLeftClicked())
                    {
                        fLight(liAt);
                        fChoose(liAt);

                        return;
                    }
                }
            }

            // (While a slider has the arrows, no answer takes them.)
            if (lOKeyboard != null && mOButtons.Count > 0 && miSlider < 0)
            {
                if (mePage == PageEnum.Part && lOKeyboard.upArrowKey.wasPressedThisFrame)
                    fFocusSlider(Sliders - 1);
                else if (lOKeyboard.downArrowKey.wasPressedThisFrame)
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

            if (miSlider < 0)
                fLight(liLit);
        }

        // ------------------------------------------------------------------ the sliders

        private CoopPartColour fColour => mOLook.Colours[miPart];

        // A slider's range and where its knob stands: the hue from 1 (a part as drawn stands at its own), the others from 0.
        private static int fLowest(int piSlider)
        {
            return piSlider == SliderHue ? 1 : 0;
        }

        private static int fHighest(int piSlider)
        {
            return piSlider == SliderHue ? CoopColours.HueSteps : CoopColours.LevelSteps;
        }

        private int fValue(int piSlider)
        {
            CoopPartColour lOColour = fColour;

            if (piSlider != SliderHue)
                return piSlider == 1 ? lOColour.Saturation : lOColour.Brightness;

            if (lOColour.Hue > 0)
                return lOColour.Hue;

            Color.RGBToHSV(mOParts != null ? mOParts.Average[miPart] : (Color32)Color.gray, out float lfHue, out _, out _);

            return 1 + (Mathf.RoundToInt(lfHue * CoopColours.HueSteps) % CoopColours.HueSteps);
        }

        private static CoopPartColour fWith(CoopPartColour pOColour, int piSlider, int piValue)
        {
            byte lyValue = (byte)Mathf.Clamp(piValue, fLowest(piSlider), fHighest(piSlider));

            if (piSlider == SliderHue)
                pOColour.Hue = lyValue;
            else if (piSlider == 1)
                pOColour.Saturation = lyValue;
            else
                pOColour.Brightness = lyValue;

            return pOColour;
        }

        private void fSetSlider(int piSlider, int piValue)
        {
            CoopPartColour lOColour = fWith(fColour, piSlider, piValue);

            if (lOColour.Same(fColour))
                return;

            mOLook.Colours[miPart] = lOColour;
            mbPreviewStale = true;
            fDrawSliders();
            fLeftPage();
        }

        private void fFocusSlider(int piSlider)
        {
            if (mePage != PageEnum.Part || miSlider == piSlider)
                return;

            miSlider = piSlider;

            // The answers' light goes out while a slider has the arrows, and comes back with them.
            int liLit = Mathf.Max(0, miLit);

            miLit = -1;

            if (piSlider < 0)
                fLight(liLit);
            else
            {
                foreach (Button lOButton in mOButtons)
                {
                    if (lOButton.Focus != null)
                        lOButton.Focus.enabled = false;
                    else
                        lOButton.Image.texture = fButtonImage(ButtonImage, false);
                }
            }

            fDrawSliders();
        }

        // The pointer drags a knob; the arrows move between the sliders and set the one they are on. True when the input
        // was a slider's.
        private bool fSlidersTakeInput(Keyboard pOKeyboard, bool pbMoved)
        {
            if (miDrag >= 0)
            {
                if (!UWPointer.HasMouse || !UWPointer.LeftHeld)
                    miDrag = -1;
                else
                    fDragTo(miDrag);

                return true;
            }

            for (int liSlider = 0; liSlider < Sliders && UWPointer.HasMouse; liSlider++)
            {
                if (mOSliders[liSlider] == null)
                    continue;

                // The bar and as far over and under it as the knob stands, and a little more.
                Rect lORect = UWScreenUi.ScreenRectOf(mOSliders[liSlider].Bar);
                float lfMore = lORect.height * 0.7f;

                if (UWPointer.Position.x < lORect.xMin || UWPointer.Position.x > lORect.xMax || UWPointer.Position.y < lORect.yMin - lfMore
                    || UWPointer.Position.y > lORect.yMax + lfMore)
                    continue;

                if (pbMoved)
                    fFocusSlider(liSlider);

                if (!UWScreenUi.WasLeftClicked())
                    return false;

                fFocusSlider(liSlider);
                miDrag = liSlider;
                fDragTo(liSlider);

                return true;
            }

            if (pOKeyboard == null || miSlider < 0)
                return false;

            if (pOKeyboard.upArrowKey.wasPressedThisFrame)
                fFocusSlider(Mathf.Max(0, miSlider - 1));
            else if (pOKeyboard.downArrowKey.wasPressedThisFrame)
                fFocusSlider(miSlider + 1 < Sliders ? miSlider + 1 : -1);
            else
            {
                int liStep = pOKeyboard.rightArrowKey.isPressed ? 1 : pOKeyboard.leftArrowKey.isPressed ? -1 : 0;
                bool lbFirst = pOKeyboard.rightArrowKey.wasPressedThisFrame || pOKeyboard.leftArrowKey.wasPressedThisFrame;

                if (lbFirst)
                    mfHeldSince = Time.unscaledTime;

                // Held: on and on after a moment.
                if (liStep != 0 && (lbFirst || (Time.unscaledTime - mfHeldSince > 0.35f)))
                {
                    if (!lbFirst)
                        mfHeldSince = Time.unscaledTime - 0.31f;

                    fSetSlider(miSlider, fValue(miSlider) + liStep);
                }
            }

            return false;
        }

        private void fDragTo(int piSlider)
        {
            Rect lORect = UWScreenUi.ScreenRectOf(mOSliders[piSlider].Bar);

            if (lORect.width <= 0f)
                return;

            float lfAt = Mathf.Clamp01((UWPointer.Position.x - lORect.xMin) / lORect.width);

            fSetSlider(piSlider, fLowest(piSlider) + Mathf.RoundToInt(lfAt * (fHighest(piSlider) - fLowest(piSlider))));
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

        // Sets a slider of the part page shown, as dragged: the hue in degrees, the others in steps from as drawn.
        public bool Slide(string psSlider, int piValue)
        {
            int liSlider = Array.IndexOf(SliderNames, psSlider);

            if (mePage != PageEnum.Part || liSlider < 0)
                return false;

            fSetSlider(liSlider, liSlider == SliderHue ? 1 + (piValue * CoopColours.HueSteps / 360) : CoopPartColour.Drawn + piValue);

            return true;
        }

        // ------------------------------------------------------------------ the pages

        private void fShowPage(PageEnum pePage, int piLit)
        {
            mePage = pePage;
            fClearButtons();
            miLit = -1;
            miSlider = -1;
            miDrag = -1;
            mOParts = CoopColours.FigureParts(mOData, mbSecond, CoopLook.FigureOf(mOData, mbSecond, mOLook, fFemale));

            switch (pePage)
            {
                case PageEnum.Main:
                    // Figure and Portrait, Size and Colors, Body, Done and Cancel. What the race may not change is left out
                    // (CoopRaces: the Trilkhai's figure, face and body, the goblins' body), and in the creation screen what
                    // it chooses itself; the others close up. piLit names an answer by its place above.
                    miColumns = 2;
                    fQuestion("Your appearance", 4);

                    int liNext = 0;
                    int liLitAt = 0;
                    bool lbDwarf = mOLook.Race == CoopLook.RaceMountainFolk;

                    void lAdd(int piPlace, string psText, Action pOChosen)
                    {
                        if (piPlace == piLit)
                            liLitAt = mOButtons.Count;

                        fAnswer(liNext++, psText, pOChosen);
                    }

                    // (The mountain folk's figure is their Body in the creation screen.)
                    if (CoopRaces.ChoosesFigure(mOLook.Race) && !(InCreation && lbDwarf))
                        lAdd(0, "Figure", () => fShowPage(PageEnum.Figure, fFigureLit()));

                    if (!InCreation && CoopRaces.ChoosesPortrait(mOLook.Race))
                        lAdd(1, "Portrait", fOpenPortraits);

                    lAdd(MainSize, "Size", () => fShowPage(PageEnum.Size, mOLook.Size));

                    if (mOParts != null)
                        lAdd(MainColours, "Colors", () => fShowPage(PageEnum.Colours, 0));

                    // (The mountain folk's paperdoll is their figure: Figure chooses it.)
                    if (!InCreation && !lbDwarf && CoopRaces.ChoosesBody(mOLook.Race))
                        lAdd(MainBody, "Body", fOpenBodies);

                    // (Done and Cancel side by side.)
                    liNext += liNext % 2;
                    lAdd(5, "Done", () => Close(true));
                    lAdd(6, "Cancel", () => Close(false));
                    piLit = liLitAt;
                    break;

                case PageEnum.Figure:
                    fFigurePage();
                    break;

                case PageEnum.Colours:
                    fColoursPage();
                    break;

                case PageEnum.Part:
                    fPartPage();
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

            if (pePage == PageEnum.Part)
            {
                // The arrows start on the first slider.
                miSlider = SliderHue;
                fDrawSliders();
            }
            else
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

        // The figure's parts, each with its colour as a square, in two columns; Reset all and Done under them.
        private void fColoursPage()
        {
            miColumns = 2;
            fQuestion("Which color?", 5);

            int liAt = 0;

            for (int liPart = 0; mOParts != null && liPart < CoopColours.Parts; liPart++)
            {
                if (!mOParts.Has[liPart])
                    continue;

                int liThis = liPart;

                fAnswer(liAt++, mOParts.Name(liPart), () =>
                {
                    miPart = liThis;
                    fShowPage(PageEnum.Part, 0);
                }, fPartSwatch(liPart));
            }

            int liRow = ((liAt + 1) / 2) * 2;

            fAnswer(liRow, "Reset all", () =>
            {
                for (int liPart = 0; liPart < CoopColours.Parts; liPart++)
                    mOLook.Colours[liPart] = CoopPartColour.AsDrawn;

                mbPreviewStale = true;
                fShowPage(PageEnum.Colours, mOButtons.Count - 2);
            });
            fAnswer(liRow + 1, "Done", () => fShowPage(PageEnum.Main, MainColours));
        }

        // A part's three sliders, Reset and Done under them.
        private void fPartPage()
        {
            miColumns = 2;
            fQuestion(mOParts != null ? mOParts.Name(miPart) : CoopColours.PartName(miPart), 6);

            int liPitch = mOFont.Height + BarHeight + 8;
            int liTop = fRowTop(6, 0);

            for (int liSlider = 0; liSlider < Sliders; liSlider++)
            {
                Slider lOSlider = new Slider
                {
                    Left = mOLayout.FirstColumn + 2,
                    Top = liTop + (liSlider * liPitch) + mOFont.Height + 1,
                    Width = mOLayout.SecondColumn + ButtonWidth - mOLayout.FirstColumn - 4
                };

                lOSlider.Label = UWUiKit.CreateRawImageAt(mOFrame, "Slider name", lOSlider.Left, lOSlider.Top - mOFont.Height - 1);
                lOSlider.Bar = UWUiKit.CreateRawImageAt(mOFrame, "Slider", lOSlider.Left, lOSlider.Top);
                lOSlider.Knob = UWUiKit.CreateRawImageAt(mOFrame, "Slider knob", lOSlider.Left, lOSlider.Top - ((KnobHeight - BarHeight) / 2));
                lOSlider.Picture = new Texture2D(lOSlider.Width, BarHeight, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
                lOSlider.Picture.wrapMode = TextureWrapMode.Clamp;
                UWScreenUi.SetTexture(lOSlider.Knob, fKnob());
                mOSliders[liSlider] = lOSlider;
            }

            fAnswer(10, "Reset", () =>
            {
                mOLook.Colours[miPart] = CoopPartColour.AsDrawn;
                mbPreviewStale = true;
                fFocusSlider(-1);
                fDrawSliders();
                fLeftPage();
            });
            fAnswer(11, "Done", () => fShowPage(PageEnum.Colours, fPartPlace(miPart)));
        }

        private int fPartPlace(int piPart)
        {
            int liPlace = 0;

            for (int liPart = 0; mOParts != null && liPart < piPart; liPart++)
            {
                if (mOParts.Has[liPart])
                    liPlace++;
            }

            return liPlace;
        }

        // Each bar shows what the part would be at every place of its slider, the others as they stand.
        private void fDrawSliders()
        {
            if (mePage != PageEnum.Part)
                return;

            CoopPartColour lOColour = fColour;
            Color32 lOAverage = mOParts != null ? mOParts.Average[miPart] : (Color32)Color.gray;
            Color32 lOLight = new Color32(255, 255, 255, 255);
            Color32 lOBlack = new Color32(0, 0, 0, 255);

            for (int liSlider = 0; liSlider < Sliders; liSlider++)
            {
                Slider lOSlider = mOSliders[liSlider];

                if (lOSlider == null)
                    continue;

                Color32[] lOPixels = new Color32[lOSlider.Width * BarHeight];
                int liSteps = fHighest(liSlider) - fLowest(liSlider);

                for (int liX = 0; liX < lOSlider.Width; liX++)
                {
                    int liValue = fLowest(liSlider) + Mathf.RoundToInt(Mathf.Clamp01((liX - 1) / (float)(lOSlider.Width - 3)) * liSteps);
                    Color32 lOShown = CoopColours.Adjust(lOAverage, fWith(lOColour, liSlider, liValue));

                    // The hues bright enough to be told apart, whatever the part's own darkness.
                    if (liSlider == SliderHue)
                    {
                        Color.RGBToHSV(lOShown, out float lfHue, out float lfSaturation, out float lfValue);
                        lOShown = Color.HSVToRGB(lfHue, Mathf.Max(0.55f, lfSaturation), Mathf.Max(0.65f, lfValue));
                    }

                    lOShown = fOnScreen(lOShown);

                    for (int liY = 0; liY < BarHeight; liY++)
                    {
                        bool lbEdge = liX == 0 || liX == lOSlider.Width - 1 || liY == 0 || liY == BarHeight - 1;

                        lOPixels[(liY * lOSlider.Width) + liX] = lbEdge ? (liSlider == miSlider ? lOLight : lOBlack) : lOShown;
                    }
                }

                lOSlider.Picture.SetPixels32(lOPixels);
                lOSlider.Picture.Apply(false, false);
                UWScreenUi.SetTexture(lOSlider.Bar, lOSlider.Picture);

                float lfAt = (fValue(liSlider) - fLowest(liSlider)) / (float)liSteps;

                UWScreenUi.Place(lOSlider.Knob, lOSlider.Left + Mathf.RoundToInt(lfAt * (lOSlider.Width - KnobWidth)),
                    lOSlider.Top - ((KnobHeight - BarHeight) / 2));

                string lsValue = liSlider != SliderHue ? (fValue(liSlider) - CoopPartColour.Drawn).ToString("+0;-0;0")
                    : lOColour.Hue == 0 ? "as drawn" : ((lOColour.Hue - 1) * 360 / CoopColours.HueSteps).ToString();

                UWScreenUi.SetText(lOSlider.Label, mOFont, SliderNames[liSlider] + ": " + lsValue, mOInk, lOSlider.Width, false);
            }
        }

        private Texture2D fKnob()
        {
            if (mOKnob != null)
                return mOKnob;

            Color32[] lOPixels = new Color32[KnobWidth * KnobHeight];

            for (int liY = 0; liY < KnobHeight; liY++)
            {
                for (int liX = 0; liX < KnobWidth; liX++)
                    lOPixels[(liY * KnobWidth) + liX] = liX == 1 && liY > 0 && liY < KnobHeight - 1 ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 255);
            }

            mOKnob = new Texture2D(KnobWidth, KnobHeight, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            mOKnob.SetPixels32(lOPixels);
            mOKnob.Apply(false, false);

            return mOKnob;
        }

        // A colour as the view draws it: the original view's the nearest of the palette.
        private Color32 fOnScreen(Color32 pOColour)
        {
            if (!CoopColours.IsOriginalView)
                return pOColour;

            UWPalette lOPalette = mOData.Palettes.GetPalette(0);
            byte lySlot = CoopLook.NearestSlot(lOPalette, pOColour);

            return new Color32(lOPalette.Red[lySlot], lOPalette.Green[lySlot], lOPalette.Blue[lySlot], 255);
        }

        private Color32? fPartSwatch(int piPart)
        {
            return mOParts == null ? (Color32?)null : fOnScreen(CoopColours.Adjust(mOParts.Average[piPart], mOLook.Colours[piPart]));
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

            // (No name to give in the creation screen, and a long one would not fit.)
            string lsTitle = "As " + msPeer + " sees you";

            if (string.IsNullOrEmpty(msPeer) || fWidth(lsTitle) > lOAt.TitleWidth)
                lsTitle = "How others see you";

            UWScreenUi.SetText(mOTitle, mOFont, lsTitle, mOInk, lOAt.TitleWidth, true);
            UWScreenUi.SetText(mOName, mOFont, lsFigure, mOInk, lOAt.SizeRight - lOAt.NameLeft, false);

            // The figure's parts, each with its colour as a square, one under the other beside the figure.
            int liCount = 0;

            for (int liPart = 0; mOParts != null && liPart < CoopColours.Parts; liPart++)
            {
                if (mOParts.Has[liPart])
                    liCount++;
            }

            int liPitch = liCount > 0 ? Mathf.Min(lOAt.FieldPitch, (lOAt.BoxHeight - 2) / liCount) : lOAt.FieldPitch;
            int liFirst = lOAt.BoxTop + 1 + Mathf.Max(0, (lOAt.BoxHeight - 2 - (liCount * liPitch)) / 2);
            UWFont lOListFont = mOFont.Height < liPitch || mOSmallFont == null || !mOSmallFont.IsLoaded ? mOFont : mOSmallFont;
            int liRow = 0;

            for (int liPart = 0; liPart < CoopColours.Parts; liPart++)
            {
                bool lbShown = mOParts != null && mOParts.Has[liPart];
                int liTop = liFirst + (liRow * liPitch);

                UWScreenUi.SetText(mOPartLabels[liPart], lOListFont, lbShown ? mOParts.Name(liPart) : null, mOInk, lOAt.SizeRight - lOAt.FieldsLeft - 10, false);
                fSetColourSwatch(mOPartSwatches[liPart], lbShown ? fPartSwatch(liPart) : null);

                if (!lbShown)
                    continue;

                UWScreenUi.Place(mOPartSwatches[liPart], lOAt.FieldsLeft, liTop);
                UWScreenUi.Place(mOPartLabels[liPart], lOAt.FieldsLeft + 10, liTop);
                liRow++;
            }

            List<string> lsHelp = new List<string> { "Size: " + CoopLook.SizeNames[mOLook.Size], "", "Enter chooses,", "Escape goes back," };

            if (!string.IsNullOrEmpty(KeyName))
                lsHelp.Add(KeyName + " keeps it.");

            UWScreenUi.SetText(mOHelp, mOFont, lsHelp, mOInk, lOAt.HelpWidth, false);
        }

        private string fFigureName(ushort puId)
        {
            CoopLook.Choice lOChoice = mOChoices.Find(c => c.ObjectId == puId);

            return lOChoice != null ? lOChoice.Name : "Object 0x" + puId.ToString("X2");
        }

        // The figure as the other player will see it: walking, turning one side further every second and a half.
        private void fPreview()
        {
            // (A dragged slider: ten pictures a second are enough.)
            if (mbPreviewStale && (miDrag < 0 || Time.unscaledTime - mfBuiltAt >= 0.1f))
            {
                mbPreviewStale = false;
                mfBuiltAt = Time.unscaledTime;
                fBuildAtlas();
            }

            if (mOAtlas == null || mOAtlas.Texture == null)
            {
                mOFigure.enabled = false;

                return;
            }

            float lfFor = Time.unscaledTime - mfPreviewSince;
            int liView = (4 + Mathf.FloorToInt(lfFor / 1.5f)) % 8;
            int[] liFrames = fShownFrames(liView);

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
            // than the box. (Measured on the walking pictures alone: a death or a swing is far larger, and fitting those
            // drew some figures small - per user 2026-12-10.)
            Vector2Int lOSize = mOAtlas.Sizes[liFrame];
            Vector2Int lOHotspot = mOAtlas.Hotspots[liFrame];
            Layout lOAt = mOLayout;
            // The other game's creature: its pixels as the world draws them against this game's (PixelScale).
            Vector2 lOPixel = PixelScale(mbSecond, mbForeignAtlas);
            float lfAcross = lOPixel.x;
            float lfUp = lOPixel.y;
            float lfScale = CoopLook.SizeFactor(mOLook.Size);

            lfScale = Mathf.Min(lfScale, (lOAt.BoxHeight - 6) / (float)Mathf.Max(1, mvShown.y * lfUp), (lOAt.BoxWidth - 4) / (float)Mathf.Max(1, mvShown.x * lfAcross));

            float lfScaleX = lfScale * lfAcross;
            float lfScaleY = lfScale * lfUp;

            // The usual size at whole screen pixels per picture pixel; Short and Tall at their true fraction, to be seen.
            if (UWPerfectPixels.Active && CoopLook.SizeFactor(mOLook.Size) == 1f)
            {
                lfScaleX = fWholePixels(lfScaleX);
                lfScaleY = fWholePixels(lfScaleY);
            }

            RectTransform lORect = (RectTransform)mOFigure.transform;
            float lfFloor = lOAt.BoxTop + lOAt.BoxHeight - 4;
            float lfMiddle = lOAt.BoxLeft + (lOAt.BoxWidth / 2f);

            mOFigure.texture = mOAtlas.Texture;
            mOFigure.uvRect = mOAtlas.UvRects[liFrame];
            lORect.sizeDelta = new Vector2(lOSize.x * lfScaleX, lOSize.y * lfScaleY);
            // (A picture reaching further to one side than the other is moved in from the box's edge.)
            float lfLeft = Mathf.Clamp(lfMiddle - (lOHotspot.x * lfScaleX), lOAt.BoxLeft + 2,
                Mathf.Max(lOAt.BoxLeft + 2, lOAt.BoxLeft + lOAt.BoxWidth - 2 - (lOSize.x * lfScaleX)));
            lORect.anchoredPosition = new Vector2(Mathf.Round(lfLeft), -Mathf.Round(lfFloor - (lOHotspot.y * lfScaleY)));
            mOFigure.enabled = true;
        }

        // Canvas units per picture pixel that come to a whole number of screen pixels on the classic screen.
        private static float fWholePixels(float pfUnits)
        {
            return Mathf.Max(1f, Mathf.Floor((pfUnits * UWUiFit.Scale) + 0.5f)) / UWUiFit.Scale;
        }

        // The pictures the preview shows from one side: walking, standing where a figure has no walk.
        private int[] fShownFrames(int piView)
        {
            bool lbSecondSlots = mbSecond != mbForeignAtlas;
            int[] liFrames = mOAtlas.GetFramesForSlot(lbSecondSlots ? UWCritterAtlasBuilder.Uw2Slot(1, piView) : UWCritterAnimations.SlotWalkFirstDirection + piView);

            if (liFrames == null || liFrames.Length == 0)
                liFrames = mOAtlas.GetFramesForSlot(lbSecondSlots ? UWCritterAtlasBuilder.Uw2Slot(0, piView) : UWCritterAnimations.SlotIdleFirstDirection + piView);

            return liFrames;
        }

        private void fBuildAtlas()
        {
            fDropAtlas();
            mOAtlas = BuildFigureAtlas(mOData, mbSecond, mOLook, fFemale, true, out mbForeignAtlas, out _);
            mvShown = Vector2Int.zero;

            for (int liView = 0; mOAtlas != null && liView < 8; liView++)
            {
                foreach (int liFrame in fShownFrames(liView) ?? System.Array.Empty<int>())
                {
                    if (liFrame >= 0 && liFrame < mOAtlas.Sizes.Length)
                        mvShown = Vector2Int.Max(mvShown, new Vector2Int(mOAtlas.Sizes[liFrame].x, mOAtlas.Hotspots[liFrame].y));
                }
            }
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
        // the other game's (pbForeign) from its files. pbColours: in the look's colours. Null where there are none;
        // DropFigureAtlas frees it.
        public static UWCritterAtlas BuildFigureAtlas(DataImport pOData, bool pbSecondGame, CoopLook pOLook, bool pbFemale, bool pbColours,
            out bool pbForeign, out int piObjectId)
        {
            pbForeign = false;
            piObjectId = 0;

            if (pOData == null || pOLook == null)
                return null;

            int liObjectId = CoopLook.FigureOf(pOData, pbSecondGame, pOLook, pbFemale);

            piObjectId = liObjectId;
            pbForeign = CoopLook.IsOtherGame(liObjectId);

            return BuildCreatureAtlas(pOData, pbSecondGame, liObjectId, null,
                pbColours ? CoopColours.PaintFor(pOData, pbSecondGame, liObjectId, pOLook.Colours, CoopColours.IsOriginalView) : null);
        }

        // A creature's atlas in the running game's palette (pyRecolour on it and pOPaint over that, null for its own); the other game's
        // (CoopLook.OtherGame) from its files, its colours first onto the nearest of this palette (CoopOtherGame.PortMap).
        public static UWCritterAtlas BuildCreatureAtlas(DataImport pOData, bool pbSecondGame, int piObjectId, byte[] pyRecolour,
            UWCritterPaint pOPaint = null)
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
                        : UWCritterAtlasBuilder.Build(pOData, lOFirst, lOPalette, liAnimation, lOFirst.GetAuxPaletteForObject(liId), FilterMode.Point, 0, lyMap, pOPaint);
                }

                UWCritterArtUw2 lOSecond = CoopOtherGame.SecondArt;
                int liOtherMap = lOSecond != null ? lOSecond.MapOf(liType) : UWCritterArtUw2.NoMap;

                return liOtherMap == UWCritterArtUw2.NoMap ? null
                    : UWCritterAtlasBuilder.BuildUw2(pOData, lOSecond, lOPalette, liOtherMap, lOSecond.DrawPaletteOf(liType, 0), FilterMode.Point, 0, lyMap, pOPaint);
            }

            if (pbSecondGame)
            {
                UWCritterArtUw2 lOArt = pOData.GameData != null ? pOData.GameData.CritterArtUw2 : null;
                int liMap = lOArt != null && lOArt.IsLoaded ? lOArt.MapOf(liType) : UWCritterArtUw2.NoMap;

                if (liMap != UWCritterArtUw2.NoMap)
                    return UWCritterAtlasBuilder.BuildUw2(pOData, liMap, lOArt.DrawPaletteOf(liType, 0), FilterMode.Point, 0, pyRecolour, pOPaint);
            }
            else if (pOData.CritterAnimations != null && pOData.CritterAnimations.IsLoaded)
            {
                int liAnimation = pOData.CritterAnimations.GetAnimationForObject(liId);

                if (liAnimation >= 0)
                    return UWCritterAtlasBuilder.Build(pOData, liAnimation, pOData.CritterAnimations.GetAuxPaletteForObject(liId), FilterMode.Point, 0, pyRecolour, pOPaint);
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
            Button lOButton = new Button { Image = UWUiKit.CreateRawImageAt(mOFrame, "Answer", liLeft, liTop), Chosen = pOChosen,
                Row = piPlace / miColumns, Column = piPlace % miColumns };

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

        // Sideways the next answer; up and down the answer in the next row that stands nearest the lit one's column.
        private int fMove(int piStep)
        {
            if (miLit < 0 || Mathf.Abs(piStep) != miColumns)
            {
                int liNext = miLit + piStep;

                return liNext < 0 ? 0 : liNext >= mOButtons.Count ? mOButtons.Count - 1 : liNext;
            }

            Button lOFrom = mOButtons[miLit];
            int liDown = piStep > 0 ? 1 : -1;
            int liBest = miLit;
            int liBestCost = int.MaxValue;

            for (int liAt = 0; liAt < mOButtons.Count; liAt++)
            {
                int liRows = (mOButtons[liAt].Row - lOFrom.Row) * liDown;

                if (liRows <= 0)
                    continue;

                int liCost = (liRows * 100) + Mathf.Abs(mOButtons[liAt].Column - lOFrom.Column);

                if (liCost < liBestCost)
                {
                    liBestCost = liCost;
                    liBest = liAt;
                }
            }

            return liBest;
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

            for (int liSlider = 0; liSlider < Sliders; liSlider++)
            {
                Slider lOSlider = mOSliders[liSlider];

                if (lOSlider == null)
                    continue;

                if (lOSlider.Label != null)
                {
                    Object.Destroy(lOSlider.Label.gameObject);
                    Object.Destroy(lOSlider.Bar.gameObject);
                    Object.Destroy(lOSlider.Knob.gameObject);
                }

                Object.Destroy(lOSlider.Picture);
                mOSliders[liSlider] = null;
            }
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

            for (int liPart = 0; liPart < CoopColours.Parts; liPart++)
            {
                mOPartSwatches[liPart] = UWUiKit.CreateRawImageAt(mOFrame, "PartSwatch", lOAt.FieldsLeft, lOAt.FieldsTop);
                mOPartLabels[liPart] = UWUiKit.CreateRawImageAt(mOFrame, "Part", lOAt.FieldsLeft + 10, lOAt.FieldsTop);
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

        // A colour as a small square. The squares stay.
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
