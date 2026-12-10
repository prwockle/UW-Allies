using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UWDataImport;
using UWDataImport.UWData;
using Object = UnityEngine.Object;

namespace UWCoop
{
    // The character creation's own buttons of co-op, in the book's button picture and the creation's font:
    //   Portrait (per user 2026-12-08: "the portrait selection screen says 'Portrait' as a button, then when you click
    //            that it opens a big scrollable grid with face choices on it"): where the original's five faces were (they
    //            are hidden, per user 2026-12-08: "Those default portraits no longer serve any purpose"), with the face
    //            chosen in the grid (CoopPortraitGrid) above it in the creation's frame, at the face's own size. The chosen face is kept with the character's look
    //            (CoopLook, by name) when the character is made, and from then on drawn where the game draws the player's
    //            face and in the other player's party panel. Nothing chosen: the body's face, as the original.
    //   Body     under it (per user 2026-12-08: "a body button that lets you pick from all the paperdoll options"): the
    //            body grid (CoopBodies), the choice shown on the left page at once and kept with the look.
    //   Looks    (per user 2026-12-10: "Can we add the "looks" menu to the chargen screen as well? So they can spawn with
    //            the figure they want"): the appearance screen (CoopLookScreen) - figure, colours, size - without its Portrait
    //            and Body, which stand here. The mountain folk choose their figure with Body.
    //   Done     (per user 2026-12-08: "After you pick a portrait from the grid, there's no button to click that
    //            confirms"; 2026-12-10: "can we make each 'screen' have a done button to keep things consistent?") at the
    //            right page's lower left on every page: a click or the keys light an answer, Done takes it. The manual
    //            dealing keeps its own Done among its answers. On the portrait page it goes on as a click on one of the
    //            five faces did, with the one CreationChoice names.
    //   Back     at the right page's foot on every page but the first (per user 2026-12-08: "Add a 'Back' button to the
    //            character generation screen"): one page back (UWCharacterGeneration.GoBack), as Escape now does.
    //
    // Both games' creation screens (UWCharacterCreationScreen, ...Uw2) call: Reset when the creation starts again,
    // ShowButton / HideButton with the portrait question, ShowBack on every page, BackTakesInput first thing in their
    // Update (the name's page too), TakesInput next, Keep at Yes.
    public static class CoopCreationPortrait
    {
        private const int ButtonWidth = 67;
        private const int ButtonHeight = 16;
        private const int ButtonStep = 20;
        private const int SmallFrame = 35;
        private const int FrameBorder = 3;
        private const int BackWidth = 38;

        private sealed class BookButton
        {
            public RawImage Image;
            public RawImage Focus;
            public Texture2D Plain;
            public Texture2D Lit;
            public Action Chosen;
            public RawImage Label;
            public string Text;
            public UWFont Font;
            public Color32 Ink;
        }

        // The answer lit for Done: its words in the book's gold, as the frame the game draws is faint.
        public static readonly Color32 PickedInk = new Color32(238, 204, 118, 255);

        // Co-op: a click lights an answer and Done takes it - everywhere but the manual dealing, whose plus and minus act at once.
        public static bool PicksThenDone(UWCharacterGeneration pOGeneration)
        {
            return UWCharacterGeneration.CoopPageBack && pOGeneration.CurrentStage != UWCharacterGeneration.Stage.Attributes;
        }

        private static readonly CoopPortraitGrid msGrid = new CoopPortraitGrid();
        private static readonly CoopPortraitGrid msBodyGrid = new CoopPortraitGrid();
        private static byte msyBody;
        private static bool msbFemale;

        // The look chosen in the creation: the figure (and the race it was chosen for), the parts' colours and the size.
        private static readonly CoopLookScreen msLooks = new CoopLookScreen { InCreation = true, KeyName = null };
        private static ushort msuFigure;
        private static int msiFigureRace;
        private static byte msySize = CoopLook.SizeAverage;
        private static readonly CoopPartColour[] msColours = new CoopLook().Colours;
        private static Action msOBodyChanged;
        private static Texture2D msOLeftFigure;
        private static string msLeftFigureKey;
        private static byte msySet;
        private static byte msyIndex;
        private static DataImport msOData;
        private static bool msbSecond;
        private static RawImage msOPreview, msOPreviewFace;
        private static Texture2D msOPreviewTexture, msOBigFrame;
        private static int msiRace;
        private static readonly List<BookButton> msOButtons = new List<BookButton>();
        private static BookButton msOBack;
        private static BookButton msODone;
        private static int msiWarningPick;
        private static Texture2D msOBackPlain, msOBackLit, msOBackPlainFrom, msOBackLitFrom;

        public static CoopPortraitGrid Grid => msGrid;
        public static CoopPortraitGrid BodyGrid => msBodyGrid;
        public static byte ChosenBody => msyBody;
        public static CoopLookScreen Looks => msLooks;

        public static byte ChosenSet => msySet;
        public static byte ChosenIndex => msyIndex;

        // For the tests: the buttons shown now.
        public static bool BackShown => msOBack != null;
        public static bool DoneShown => msODone != null;
        public static int WarningPick => msiWarningPick;
        public static int ButtonsShown => msOButtons.Count;

        public static void Reset()
        {
            msySet = CoopPortraits.SetNone;
            msyIndex = 0;
            msGrid.Close();
            msyBody = CoopBodies.Usual;
            msBodyGrid.Close();
            msLooks.Close(false);
            msuFigure = 0;
            msiFigureRace = 0;
            msySize = CoopLook.SizeAverage;

            for (int liPart = 0; liPart < msColours.Length; liPart++)
                msColours[liPart] = CoopPartColour.AsDrawn;

            fShowPreview();
        }

        // pOFrame: the creation's 320x200 frame; the Portrait button at piLeft/piTop, the chosen face above it, Done
        // below. pOLitOrFocus: the first game's focus frame laid over a button (pbFocusOver), the second game's lit
        // button in its place. piRace: the creation's race (the mountain folk's usual face is the mountainman's, shown
        // above the button). pODone: what Done does (the screen's choice of the lit face).
        public static void ShowButton(RectTransform pOFrame, DataImport pOData, bool pbSecondGame, int piLeft, int piTop,
            Texture2D pOPlain, Texture2D pOLitOrFocus, bool pbFocusOver, Texture2D pOPortraitFrame, UWFont pOFont, Color32 pOInk, int piRace,
            bool pbFemale, Action pODone, Action pOBodyChanged)
        {
            HideButton();

            if (pOFrame == null || pOData == null || pOPlain == null || pOFont == null)
                return;

            msiRace = piRace;
            msbFemale = pbFemale;
            msOBodyChanged = pOBodyChanged;

            if (msOData != pOData || msbSecond != pbSecondGame)
            {
                msGrid.Destroy();
                msBodyGrid.Destroy();
                msLooks.Destroy();
                fDrop(ref msOLeftFigure);
                msLeftFigureKey = null;

                if (msOBigFrame != null)
                    Object.Destroy(msOBigFrame);

                msOBigFrame = null;
            }

            msOData = pOData;
            msbSecond = pbSecondGame;

            // The buttons the race has: the Trilkhai choose neither face nor body, the goblins no body (CoopRaces).
            int liPlace = 0;

            if (CoopRaces.ChoosesPortrait((byte)piRace))
                msOButtons.Add(fButton(pOFrame, "Portrait", piLeft, piTop + (liPlace++ * ButtonStep), pOPlain, pOLitOrFocus, pbFocusOver, pOFont, pOInk, Open));

            if (CoopRaces.ChoosesBody((byte)piRace))
                msOButtons.Add(fButton(pOFrame, "Body", piLeft, piTop + (liPlace++ * ButtonStep), pOPlain, pOLitOrFocus, pbFocusOver, pOFont, pOInk, OpenBodies));

            msOButtons.Add(fButton(pOFrame, "Looks", piLeft, piTop + (liPlace++ * ButtonStep), pOPlain, pOLitOrFocus, pbFocusOver, pOFont, pOInk, OpenLooks));

            if (pODone != null)
                msOButtons.Add(fButton(pOFrame, "Done", piLeft, piTop + (liPlace * ButtonStep), pOPlain, pOLitOrFocus, pbFocusOver, pOFont, pOInk, pODone));

            // The chosen face at its own size, in the creation's frame (stretched by its edges round the second game's
            // 64x70), centred above the Portrait button.
            Texture2D lOFrame = pOPortraitFrame;

            if (pbSecondGame && pOPortraitFrame != null)
            {
                if (msOBigFrame == null)
                    msOBigFrame = CoopPortraits.Stretch(pOPortraitFrame, CoopMountainFolk.SecondFaceWidth + (2 * FrameBorder) - 2,
                        CoopMountainFolk.SecondFaceHeight + (2 * FrameBorder) - 2, FrameBorder, "Coop portrait chosen frame");

                lOFrame = msOBigFrame;
            }

            int liFrameWidth = lOFrame != null ? lOFrame.width : SmallFrame;
            int liFrameHeight = lOFrame != null ? lOFrame.height : SmallFrame;

            msOPreview = UWUiKit.CreateRawImageAt(pOFrame, "Coop Portrait Chosen", piLeft + ((ButtonWidth - liFrameWidth) / 2), Mathf.Max(2, piTop - liFrameHeight - 4));
            UWScreenUi.SetTexture(msOPreview, lOFrame);
            msOPreviewFace = UWUiKit.CreateRawImageAt((RectTransform)msOPreview.transform, "Face", 0, 0);
            fShowPreview();
        }

        // ------------------------------------------------------------------ the race's warning

        // THE WARNING (UWCharacterGeneration.Stage.RaceWarning; per user 2026-12-08: "Pop up a warning that says ... Play as a
        // Goblin? YES/NO"): the text wrapped in the creation's font into the right page's column (piLeft, piWidth, from piTop),
        // Yes and No under it in the book's buttons. pFWidth: the width of a line in the screen's font. pOAnswer: 0 Yes, 1 No
        // (Y and Enter, N and Escape answer too). It goes with the page (HideButton).
        private static readonly List<BookButton> msOWarning = new List<BookButton>();
        private static readonly List<RawImage> msOWarningLines = new List<RawImage>();
        private static Action<int> msOWarningAnswer;

        public static bool WarningShown => msOWarning.Count > 0;
        public static int WarningLines => msOWarningLines.Count;

        public static void ShowWarning(RectTransform pOFrame, string psText, int piLeft, int piTop, int piWidth, Func<string, int> pFWidth,
            Texture2D pOPlain, Texture2D pOLitOrFocus, bool pbFocusOver, UWFont pOFont, Color32 pOInk, Action<int> pOAnswer)
        {
            HideWarning();

            if (pOFrame == null || pOPlain == null || pOFont == null || pFWidth == null || string.IsNullOrEmpty(psText))
                return;

            msOWarningAnswer = pOAnswer;
            msiWarningPick = 0;

            // The words onto lines no wider than the column.
            List<string> lsLines = new List<string>();
            string lsLine = string.Empty;

            foreach (string lsWord in psText.Split(' '))
            {
                string lsTry = lsLine.Length == 0 ? lsWord : lsLine + " " + lsWord;

                if (lsLine.Length > 0 && pFWidth(lsTry) > piWidth)
                {
                    lsLines.Add(lsLine);
                    lsLine = lsWord;
                }
                else
                    lsLine = lsTry;
            }

            if (lsLine.Length > 0)
                lsLines.Add(lsLine);

            int liY = piTop;

            foreach (string lsText in lsLines)
            {
                RawImage lOLabel = UWUiKit.CreateRawImageAt(pOFrame, "Coop warning", piLeft, liY);

                UWScreenUi.SetText(lOLabel, pOFont, lsText, pOInk, pFWidth(lsText) + 1, false);
                msOWarningLines.Add(lOLabel);
                liY += pOFont.Height + 1;
            }

            int liLeft = piLeft + ((piWidth - pOPlain.width) / 2);

            liY += 8;
            msOWarning.Add(fButton(pOFrame, WarningAnswer(0), liLeft, liY, pOPlain, pOLitOrFocus, pbFocusOver, pOFont, pOInk, () => fWarningPicked(0)));
            msOWarning.Add(fButton(pOFrame, WarningAnswer(1), liLeft, liY + ButtonStep, pOPlain, pOLitOrFocus, pbFocusOver, pOFont, pOInk, () => fWarningPicked(1)));
            fWarningPicked(0);
        }

        private static void fWarningPicked(int piAnswer)
        {
            msiWarningPick = piAnswer;

            for (int liAt = 0; liAt < msOWarning.Count; liAt++)
                fInk(msOWarning[liAt], liAt == piAnswer ? PickedInk : msOWarning[liAt].Ink);
        }

        private static void fInk(BookButton pOButton, Color32 pOColour)
        {
            if (pOButton.Label != null)
                UWScreenUi.SetText(pOButton.Label, pOButton.Font, pOButton.Text, pOColour, pOButton.Plain.width, true);
        }

        private static string WarningAnswer(int piAnswer)
        {
            return UWCharacterGeneration.CoopRaceWarningAnswers != null && piAnswer < UWCharacterGeneration.CoopRaceWarningAnswers.Length
                ? UWCharacterGeneration.CoopRaceWarningAnswers[piAnswer] : (piAnswer == 0 ? "Yes" : "No");
        }

        private static void fWarningAnswered(int piAnswer)
        {
            Action<int> lOAnswer = msOWarningAnswer;

            if (lOAnswer != null)
                lOAnswer(piAnswer);
        }

        public static void HideWarning()
        {
            foreach (BookButton lOButton in msOWarning)
            {
                if (lOButton.Image != null)
                    Object.Destroy(lOButton.Image.gameObject);
            }

            foreach (RawImage lOLine in msOWarningLines)
            {
                if (lOLine != null)
                    Object.Destroy(lOLine.gameObject);
            }

            msOWarning.Clear();
            msOWarningLines.Clear();
            msOWarningAnswer = null;
        }

        // The answer's keys and buttons while the warning stands (TakesInput).
        private static void fWarningTick()
        {
            Keyboard lOKeys = Keyboard.current;

            if (lOKeys != null)
            {
                if (lOKeys.upArrowKey.wasPressedThisFrame || lOKeys.downArrowKey.wasPressedThisFrame)
                {
                    fWarningPicked(1 - msiWarningPick);

                    return;
                }

                if (lOKeys.enterKey.wasPressedThisFrame || lOKeys.numpadEnterKey.wasPressedThisFrame)
                {
                    fWarningAnswered(msiWarningPick);

                    return;
                }

                if (lOKeys.yKey.wasPressedThisFrame)
                {
                    fWarningAnswered(0);

                    return;
                }

                if (lOKeys.nKey.wasPressedThisFrame || lOKeys.escapeKey.wasPressedThisFrame)
                {
                    fWarningAnswered(1);

                    return;
                }
            }

            foreach (BookButton lOButton in msOWarning.ToArray())
            {
                if (fClicked(lOButton))
                    return;
            }
        }

        public static void HideButton()
        {
            HideWarning();

            foreach (BookButton lOButton in msOButtons)
            {
                if (lOButton.Image != null)
                    Object.Destroy(lOButton.Image.gameObject);
            }

            msOButtons.Clear();

            if (msOPreview != null)
                Object.Destroy(msOPreview.gameObject);

            msOPreview = null;
            msOPreviewFace = null;
        }

        // Back, its right and bottom edges at piRight/piBottom: the book's button shortened to BackWidth by its edges, as
        // the corner of the right page is free of answers in both games only that wide (the second game's eight classes
        // reach row 189 in the middle column). Null pOBack: none, as on the first page and while the book shows "awakens".
        public static void ShowBack(RectTransform pOFrame, int piRight, int piBottom, Texture2D pOPlain, Texture2D pOLitOrFocus, bool pbFocusOver,
            UWFont pOFont, Color32 pOInk, Action pOBack)
        {
            HideBack();

            if (pOFrame == null || pOPlain == null || pOFont == null || pOBack == null)
                return;

            fShorten(pOPlain, pOLitOrFocus);

            msOBack = fButton(pOFrame, "Back", piRight - BackWidth, piBottom - msOBackPlain.height, msOBackPlain, msOBackLit, pbFocusOver, pOFont, pOInk, pOBack);
        }

        private static void fDrop(ref Texture2D pOTexture)
        {
            if (pOTexture != null)
                Object.Destroy(pOTexture);

            pOTexture = null;
        }

        public static void HideBack()
        {
            if (msOBack != null && msOBack.Image != null)
                Object.Destroy(msOBack.Image.gameObject);

            msOBack = null;
        }

        // First thing in the creation's Update, the name's page too: true when Back was clicked (and went back).
        public static bool BackTakesInput()
        {
            if (msGrid.IsOpen || msBodyGrid.IsOpen || msLooks.IsOpen || msOBack == null)
                return false;

            return fClicked(msOBack);
        }

        // For the test: Done as clicked, and a warning's answer lit as clicked.
        public static bool PressDone()
        {
            if (msODone == null || msODone.Chosen == null)
                return false;

            msODone.Chosen();

            return true;
        }

        public static void PickWarning(int piAnswer)
        {
            if (piAnswer >= 0 && piAnswer < msOWarning.Count)
                fWarningPicked(piAnswer);
        }

        // Done, its left and bottom edges at piLeft/piBottom, in Back's shape. Null pODone: none.
        public static void ShowDone(RectTransform pOFrame, int piLeft, int piBottom, Texture2D pOPlain, Texture2D pOLitOrFocus, bool pbFocusOver,
            UWFont pOFont, Color32 pOInk, Action pODone)
        {
            HideDone();

            if (pOFrame == null || pOPlain == null || pOFont == null || pODone == null)
                return;

            fShorten(pOPlain, pOLitOrFocus);
            msODone = fButton(pOFrame, "Done", piLeft, piBottom - msOBackPlain.height, msOBackPlain, msOBackLit, pbFocusOver, pOFont, pOInk, pODone);
        }

        public static void HideDone()
        {
            if (msODone != null && msODone.Image != null)
                Object.Destroy(msODone.Image.gameObject);

            msODone = null;
        }

        // Next after Back: true when Done was clicked.
        public static bool DoneTakesInput()
        {
            if (msGrid.IsOpen || msBodyGrid.IsOpen || msLooks.IsOpen || msODone == null)
                return false;

            return fClicked(msODone);
        }

        // The gamepad's d-pad steps onto these too, after the answers.
        public static void AddPadRects(List<Rect> pORects)
        {
            foreach (BookButton lOButton in msOButtons)
                fAddRect(pORects, lOButton);

            foreach (BookButton lOButton in msOWarning)
                fAddRect(pORects, lOButton);

            fAddRect(pORects, msODone);
            fAddRect(pORects, msOBack);
        }

        private static void fAddRect(List<Rect> pORects, BookButton pOButton)
        {
            if (pOButton == null || pOButton.Image == null)
                return;

            Rect lORect = UWScreenUi.ScreenRectOf(pOButton.Image);

            if (lORect.width > 0f)
                pORects.Add(lORect);
        }

        // The book's button shortened to BackWidth by its edges, made once per pair of pictures.
        private static void fShorten(Texture2D pOPlain, Texture2D pOLitOrFocus)
        {
            if (msOBackPlainFrom == pOPlain && msOBackLitFrom == pOLitOrFocus && msOBackPlain != null)
                return;

            fDrop(ref msOBackPlain);
            fDrop(ref msOBackLit);
            msOBackPlain = CoopPortraits.Stretch(pOPlain, BackWidth, pOPlain.height, FrameBorder, "Coop creation Back");
            msOBackLit = pOLitOrFocus != null ? CoopPortraits.Stretch(pOLitOrFocus, BackWidth, pOLitOrFocus.height, FrameBorder, "Coop creation Back lit") : null;
            msOBackPlainFrom = pOPlain;
            msOBackLitFrom = pOLitOrFocus;
        }

        // Next in the creation's Update: true when the input was this one's - a grid is open, or a button was clicked.
        public static bool TakesInput()
        {
            if (WarningShown)
            {
                fWarningTick();

                return true;
            }

            if (msGrid.IsOpen)
            {
                msGrid.Tick();

                return true;
            }

            if (msBodyGrid.IsOpen)
            {
                msBodyGrid.Tick();

                return true;
            }

            if (msLooks.IsOpen)
            {
                msLooks.Tick(false);

                return true;
            }

            // (A button may close the page and with it the list.)
            foreach (BookButton lOButton in msOButtons.ToArray())
            {
                if (fClicked(lOButton))
                    return true;
            }

            return false;
        }

        // The grid, at the face chosen now (also the test's way in).
        public static void Open()
        {
            if (msOData == null)
                return;

            msGrid.Open(msOData, msbSecond, msySet, msyIndex, fCreationLook(msiRace).Race, (pySet, pyIndex) =>
            {
                msySet = pySet;
                msyIndex = pyIndex;
                fShowPreview();

                // (A face of the five may name the usual body: CreationChoice.)
                if (msOBodyChanged != null)
                    msOBodyChanged();
            });
        }

        // The body grid, at the body chosen now (also the test's way in); the figure's look the creation's race.
        public static void OpenBodies()
        {
            if (msOData == null)
                return;

            msBodyGrid.OpenBodies(msOData, msbSecond, fBody(msiRace), fCreationLook(msiRace), msbFemale, pyBody =>
            {
                // (The mountain folk's choice is their figure: a number past the bodies, or Usual for the usual one.)
                if (fCreationLook(msiRace).Race == CoopLook.RaceMountainFolk)
                {
                    msuFigure = CoopBodies.DwarfFigure(msOData, msbSecond, pyBody);
                    msiFigureRace = msiRace;
                    msyBody = CoopBodies.Usual;
                }
                else
                    msyBody = pyBody;

                if (msOBodyChanged != null)
                    msOBodyChanged();
            });
        }

        // The appearance screen at the figure, colours and size chosen so far (also the test's way in); its Done keeps them
        // for the character.
        public static void OpenLooks()
        {
            if (msOData == null)
                return;

            CoopLook lOLook = fCreationLook(msiRace);

            lOLook.PortraitSet = msySet;
            lOLook.PortraitIndex = msyIndex;
            msLooks.Female = msbFemale;
            msLooks.Kept = pOKept =>
            {
                msuFigure = pOKept.ObjectId;
                msiFigureRace = msiRace;
                msySize = pOKept.Size;

                for (int liPart = 0; liPart < msColours.Length; liPart++)
                    msColours[liPart] = pOKept.Colours[liPart];

                if (msOBodyChanged != null)
                    msOBodyChanged();
            };
            msLooks.Open(msOData, msbSecond, lOLook, null);
        }

        // The figure chosen for this race; another race's does not stay.
        private static ushort fFigure(int piRace)
        {
            return msiFigureRace == piRace ? msuFigure : (ushort)0;
        }

        // The body chosen; the mountain folk have none to choose.
        private static byte fBody(int piRace)
        {
            return piRace == CoopLook.RaceMountainFolk ? CoopBodies.Usual : msyBody;
        }

        // Which of the creation's five faces Done chooses - the faces themselves are hidden, and the one chosen is the
        // save's own body and face where nothing else is: the chosen body's where it is one of the five of this sex,
        // else the chosen face's where it is one of the five, else the first.
        public static int CreationChoice(bool pbFemale)
        {
            int liCount = UWCharacterGeneration.PortraitCount;
            int liPicture = CoopBodies.PictureOf(fBody(msiRace));

            // (The other game's body stands over this game's of its number.)
            if (liPicture < 0)
                liPicture = CoopBodies.OtherPictureOf(fBody(msiRace));

            if (liPicture >= 0 && CoopBodies.IsFemalePicture(liPicture) == pbFemale)
                return liPicture % liCount;

            if (msySet == CoopPortraits.SetPlayer && msyIndex / liCount == (pbFemale ? 1 : 0))
                return msyIndex % liCount;

            return 0;
        }

        // The left page's body: the creation's own picture pOPicture(piFirst + the BODIES.GR picture chosen) - the
        // creation keeps its ten bodies in that order, the men's first - or the figure's picture in a box of pOUsual's
        // size, its feet at the body's; pOUsual where nothing is chosen. piRace, pbFemale: the creation's now.
        public static Texture2D LeftPageBody(DataImport pOData, bool pbSecondGame, int piRace, bool pbFemale, Func<int, Texture2D> pOPicture, int piFirst,
            Texture2D pOUsual)
        {
            byte lyBody = fBody(piRace);
            int liPicture = CoopBodies.PictureOf(lyBody);

            if (liPicture >= 0 && pOPicture != null)
                return pOPicture(piFirst + liPicture) ?? pOUsual;

            CoopLook lOLook = fCreationLook(piRace);
            int liOther = CoopBodies.OtherPictureOf(lyBody);

            if ((liOther < 0 && !CoopBodies.WantsFigure(lOLook)) || pOUsual == null || pOData == null)
                return pOUsual;

            string lsKey = lyBody + "/" + piRace + "/" + pbFemale + "/" + pbSecondGame + "/" + pOUsual.width + "x" + pOUsual.height + "/"
                + lOLook.ObjectId + "/" + lOLook.ColourKey();

            if (msLeftFigureKey != lsKey)
            {
                fDrop(ref msOLeftFigure);
                msOLeftFigure = liOther >= 0 ? CoopBodies.NewOtherBodyTexture(lyBody, pOUsual.width, pOUsual.height)
                    : CoopBodies.NewFigureTexture(pOData, pbSecondGame, lOLook, pbFemale, pOUsual.width, pOUsual.height);
                msLeftFigureKey = lsKey;
            }

            return msOLeftFigure ?? pOUsual;
        }

        private static CoopLook fCreationLook(int piRace)
        {
            byte lyRace = piRace >= CoopLook.RaceHuman && piRace <= CoopLook.RaceTrilkhai ? (byte)piRace : CoopLook.RaceHuman;
            CoopLook lOLook = new CoopLook { Race = lyRace, Body = fBody(piRace), ObjectId = fFigure(piRace), Size = msySize };

            for (int liPart = 0; liPart < msColours.Length; liPart++)
                lOLook.Colours[liPart] = msColours[liPart];

            return lOLook;
        }

        // Yes at the end of the creation: the chosen face, body, figure, colours, size and the race kept with the character's
        // look. A look kept before under the same name loses what the new character did not choose.
        public static void Keep(string psName, int piRace)
        {
            if (string.IsNullOrEmpty(psName))
                return;

            CoopLook lOKept = CoopLook.Load(psName);
            CoopLook lOLook = fCreationLook(piRace);

            // The race's own figure, face and body where it has no choice (the Trilkhai's figure and face, the goblins' and
            // Trilkhai's paperdoll).
            if (!CoopRaces.ChoosesFigure(lOLook.Race))
                lOLook.ObjectId = 0;

            if (!CoopRaces.ChoosesBody(lOLook.Race))
                lOLook.Body = CoopBodies.Usual;

            if (CoopRaces.ChoosesPortrait(lOLook.Race) && msySet != CoopPortraits.SetNone)
            {
                lOLook.PortraitSet = msySet;
                lOLook.PortraitIndex = msyIndex;
            }

            if (lOLook.Same(lOKept))
                return;

            CoopLook.Save(psName, lOLook);
            Debug.Log("[Coop] portraits: " + psName + " keeps " + lOLook.Describe());
        }

        // ------------------------------------------------------------------ inside

        private static BookButton fButton(RectTransform pOFrame, string psText, int piLeft, int piTop, Texture2D pOPlain, Texture2D pOLitOrFocus,
            bool pbFocusOver, UWFont pOFont, Color32 pOInk, Action pOChosen)
        {
            BookButton lOButton = new BookButton
            {
                Image = UWUiKit.CreateRawImageAt(pOFrame, "Coop " + psText, piLeft, piTop),
                Plain = pOPlain,
                Lit = pbFocusOver ? null : pOLitOrFocus,
                Chosen = pOChosen
            };

            UWScreenUi.SetTexture(lOButton.Image, pOPlain);

            RawImage lOLabel = UWUiKit.CreateRawImageAt((RectTransform)lOButton.Image.transform, psText, 0, (ButtonHeight - pOFont.Height) / 2);

            lOButton.Label = lOLabel;
            lOButton.Text = psText;
            lOButton.Font = pOFont;
            lOButton.Ink = pOInk;

            UWScreenUi.SetText(lOLabel, pOFont, psText, pOInk, pOPlain.width, true);

            if (pbFocusOver && pOLitOrFocus != null)
            {
                lOButton.Focus = UWUiKit.CreateRawImageAt((RectTransform)lOButton.Image.transform, "Focus", 0, 0);
                UWScreenUi.SetTexture(lOButton.Focus, pOLitOrFocus);
                lOButton.Focus.enabled = false;
            }

            return lOButton;
        }

        // Lit under the pointer; a click runs it.
        private static bool fClicked(BookButton pOButton)
        {
            if (pOButton.Image == null || !pOButton.Image.gameObject.activeInHierarchy)
                return false;

            bool lbOver = UWScreenUi.IsMouseOver(pOButton.Image);

            if (pOButton.Focus != null)
                pOButton.Focus.enabled = lbOver;
            else if (pOButton.Lit != null)
                pOButton.Image.texture = lbOver ? pOButton.Lit : pOButton.Plain;

            if (!lbOver || !UWScreenUi.WasLeftClicked())
                return false;

            pOButton.Chosen();

            return true;
        }

        private static void fShowPreview()
        {
            if (msOPreviewTexture != null)
                Object.Destroy(msOPreviewTexture);

            msOPreviewTexture = null;

            if (msOPreview == null)
                return;

            // The chosen face, else the race's usual one (the mountain folk's mountainman: CoopPortraits.UsualFace).
            CoopPortraits.Face lOFace = CoopPortraits.FaceOf(new CoopLook { Race = fCreationLook(msiRace).Race, PortraitSet = msySet, PortraitIndex = msyIndex }, msbSecond);

            if (lOFace.Set != CoopPortraits.SetNone && msOData != null)
                msOPreviewTexture = CoopPortraits.Picture(msOData, msbSecond, lOFace.Set, lOFace.Index, false);

            // No face chosen: no frame either (the body's face is the one the five buttons show).
            msOPreview.enabled = msOPreviewTexture != null;
            UWScreenUi.SetTexture(msOPreviewFace, msOPreviewTexture);

            if (msOPreviewTexture != null)
            {
                Vector2 lOFrame = ((RectTransform)msOPreview.transform).sizeDelta;

                UWScreenUi.Place(msOPreviewFace, ((int)lOFrame.x - msOPreviewTexture.width + 1) / 2, ((int)lOFrame.y - msOPreviewTexture.height + 1) / 2);
            }
        }
    }
}
