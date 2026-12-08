using UnityEngine;
using UnityEngine.UI;
using UWDataImport;
using UWDataImport.UWData;
using Object = UnityEngine.Object;

namespace UWCoop
{
    // The character creation's Portrait button (per user 2026-12-08: "the portrait selection screen says 'Portrait' as a
    // button, then when you click that it opens a big scrollable grid with face choices on it"). Beside the original's
    // five faces - which still choose the body, as in the original - stands the book's button "Portrait", above it the
    // face chosen in the grid (CoopPortraitGrid) in the creation's frame. The chosen face is kept with the character's
    // look (CoopLook, by name) when the character is made, and from then on drawn where the game draws the player's
    // face and in the other player's party panel. Nothing chosen: the body's face, as the original.
    //
    // Both games' creation screens (UWCharacterCreationScreen, ...Uw2) call: Reset when the creation starts again,
    // ShowButton / HideButton with the portrait question, TakesInput first thing in their Update, Keep at Yes.
    public static class CoopCreationPortrait
    {
        private const int ButtonWidth = 67;
        private const int ButtonHeight = 16;
        private const int FrameSize = 35;

        private static readonly CoopPortraitGrid msGrid = new CoopPortraitGrid();
        private static byte msySet;
        private static byte msyIndex;
        private static DataImport msOData;
        private static bool msbSecond;
        private static RawImage msOButton, msOFocus, msOPreview, msOPreviewFace;
        private static Texture2D msOPlain, msOLit, msOPreviewTexture;
        private static int msiRace;

        public static CoopPortraitGrid Grid => msGrid;

        public static byte ChosenSet => msySet;
        public static byte ChosenIndex => msyIndex;

        public static void Reset()
        {
            msySet = CoopPortraits.SetNone;
            msyIndex = 0;
            msGrid.Close();
            fShowPreview();
        }

        // pOFrame: the creation's 320x200 frame; the button at piLeft/piTop, the chosen face above it. pOLitOrFocus: the
        // first game's focus frame laid over the button (pbFocusOver), the second game's lit button in its place.
        // piRace: the creation's race (the mountain folk's usual face is the mountainman's, shown above the button).
        public static void ShowButton(RectTransform pOFrame, DataImport pOData, bool pbSecondGame, int piLeft, int piTop,
            Texture2D pOPlain, Texture2D pOLitOrFocus, bool pbFocusOver, Texture2D pOPortraitFrame, UWFont pOFont, Color32 pOInk, int piRace)
        {
            HideButton();

            if (pOFrame == null || pOData == null || pOPlain == null || pOFont == null)
                return;

            msiRace = piRace;

            if (msOData != pOData || msbSecond != pbSecondGame)
                msGrid.Destroy();

            msOData = pOData;
            msbSecond = pbSecondGame;
            msOPlain = pOPlain;
            msOLit = pbFocusOver ? null : pOLitOrFocus;

            msOButton = UWUiKit.CreateRawImageAt(pOFrame, "Coop Portrait", piLeft, piTop);
            UWScreenUi.SetTexture(msOButton, pOPlain);

            RawImage lOLabel = UWUiKit.CreateRawImageAt((RectTransform)msOButton.transform, "Portrait", 0, (ButtonHeight - pOFont.Height) / 2);

            UWScreenUi.SetText(lOLabel, pOFont, "Portrait", pOInk, ButtonWidth, true);

            if (pbFocusOver && pOLitOrFocus != null)
            {
                msOFocus = UWUiKit.CreateRawImageAt((RectTransform)msOButton.transform, "Focus", 0, 0);
                UWScreenUi.SetTexture(msOFocus, pOLitOrFocus);
                msOFocus.enabled = false;
            }

            // The chosen face, in the creation's frame, centred above the button.
            msOPreview = UWUiKit.CreateRawImageAt(pOFrame, "Coop Portrait Chosen", piLeft + ((ButtonWidth - FrameSize) / 2), piTop - FrameSize - 4);
            UWScreenUi.SetTexture(msOPreview, pOPortraitFrame);
            msOPreviewFace = UWUiKit.CreateRawImageAt((RectTransform)msOPreview.transform, "Face", 0, 0);
            fShowPreview();
        }

        public static void HideButton()
        {
            if (msOButton != null)
                Object.Destroy(msOButton.gameObject);

            if (msOPreview != null)
                Object.Destroy(msOPreview.gameObject);

            msOButton = null;
            msOFocus = null;
            msOPreview = null;
            msOPreviewFace = null;
        }

        // First thing in the creation's Update: true when the input was this one's - the grid is open, or the button
        // was clicked (which opens the grid).
        public static bool TakesInput()
        {
            if (msGrid.IsOpen)
            {
                msGrid.Tick();

                return true;
            }

            if (msOButton == null || !msOButton.gameObject.activeInHierarchy)
                return false;

            bool lbOver = UWScreenUi.IsMouseOver(msOButton);

            if (msOFocus != null)
                msOFocus.enabled = lbOver;
            else if (msOLit != null)
                msOButton.texture = lbOver ? msOLit : msOPlain;

            if (!lbOver || !UWScreenUi.WasLeftClicked())
                return false;

            Open();

            return true;
        }

        // The grid, at the face chosen now (also the test's way in).
        public static void Open()
        {
            if (msOData == null)
                return;

            msGrid.Open(msOData, msbSecond, msySet, msyIndex, (pySet, pyIndex) =>
            {
                msySet = pySet;
                msyIndex = pyIndex;
                fShowPreview();
            });
        }

        // Yes at the end of the creation: the chosen face and the race kept with the character's look. A look kept before
        // under the same name loses an old choice the new character did not make.
        public static void Keep(string psName, int piRace)
        {
            if (string.IsNullOrEmpty(psName))
                return;

            CoopLook lOLook = CoopLook.Load(psName);
            byte lyRace = piRace == CoopLook.RaceMountainFolk ? CoopLook.RaceMountainFolk : CoopLook.RaceHuman;

            if (lOLook.Race == lyRace && lOLook.PortraitSet == msySet && (msySet == CoopPortraits.SetNone || lOLook.PortraitIndex == msyIndex))
                return;

            lOLook.PortraitSet = msySet;
            lOLook.PortraitIndex = msyIndex;
            lOLook.Race = lyRace;
            CoopLook.Save(psName, lOLook);
            Debug.Log("[Coop] portraits: " + psName + " keeps " + CoopPortraits.SetName(msySet) + (msySet != CoopPortraits.SetNone ? " " + msyIndex : "")
                + ", race " + CoopMountainFolk.RaceName(lyRace));
        }

        private static void fShowPreview()
        {
            if (msOPreviewTexture != null)
                Object.Destroy(msOPreviewTexture);

            msOPreviewTexture = null;

            if (msOPreview == null)
                return;

            if (msySet != CoopPortraits.SetNone && msOData != null)
            {
                UWTexture lOSource = msOData.Textures != null ? msOData.Textures.Find(CoopPortraits.TypeOf(msySet, msbSecond), msyIndex) : null;
                bool lbHalf = lOSource != null && (lOSource.Width > FrameSize || lOSource.Height > FrameSize);

                msOPreviewTexture = CoopPortraits.Picture(msOData, msbSecond, msySet, msyIndex, lbHalf);
            }
            else if (msiRace == CoopLook.RaceMountainFolk && msOData != null)
            {
                // The mountain folk's usual face (at the frame's size in the second game).
                msOPreviewTexture = CoopMountainFolk.Face(msOData, msbSecond, msbSecond);
            }

            // No face chosen: no frame either (the body's face is the one the five buttons show).
            msOPreview.enabled = msOPreviewTexture != null;
            UWScreenUi.SetTexture(msOPreviewFace, msOPreviewTexture);

            if (msOPreviewTexture != null)
                UWScreenUi.Place(msOPreviewFace, (FrameSize - msOPreviewTexture.width + 1) / 2, (FrameSize - msOPreviewTexture.height + 1) / 2);
        }
    }
}
