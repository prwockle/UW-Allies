using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UWDataImport.UWData;

namespace UWCoop
{
    // The co-op text on screen, in the game's own font (font5x6p, the one of the message scroll) drawn the way the game
    // draws it: UWTextTextures makes the pictures, which sit on a classic 320x200 canvas fitted to the window like the
    // game's own screens. No engine font is used anywhere. Each line has a black copy one pixel down and right for
    // legibility over the picture.
    public sealed class CoopHud
    {
        // Where the lines go, in the classic screen's pixels. The 3D view is about 52..226 across and 20..130 down in the
        // first game, 16..224 across and 17..144 down in the second.
        private static int ViewLeft => CoopGame.IsUw2 ? 16 : 52;
        private static int ViewWidth => CoopGame.IsUw2 ? 208 : 174;
        private static int StatusLeft => ViewLeft + 2;
        private static int StatusTop => CoopGame.IsUw2 ? 19 : 22;
        private static int ChatTop => CoopGame.IsUw2 ? 134 : 124;
        private const int NoticeTop = 52;
        private const int TextWidth = 170;

        private static readonly Color32 Yellow = new Color32(252, 224, 96, 255);
        private static readonly Color32 Coral = new Color32(252, 120, 96, 255);
        private static readonly Color32 White = new Color32(255, 255, 255, 255);
        private static readonly Color32 Shadow = new Color32(0, 0, 0, 255);

        private sealed class Line
        {
            public RawImage Image;
            public RawImage Back;
            public readonly UWTextTextures.Slot Slot = new UWTextTextures.Slot();
            public readonly UWTextTextures.Slot BackSlot = new UWTextTextures.Slot();
        }

        private Canvas mOCanvas;
        private RectTransform mOFrame;
        private Line mOStatus;
        private Line mONotice;
        private Line mOChat;

        // Shows what is given; an empty list hides that line. Call every frame while in the dungeon, or Hide.
        public void Show(UWLevelLoader pOLoader, IReadOnlyList<string> pOStatus, IReadOnlyList<string> pONotice, bool pbNoticeAlarm, string psChat)
        {
            UWFont lOFont = pOLoader != null && pOLoader.UWDataImporter != null ? pOLoader.UWDataImporter.Fonts.Get(UWFonts.FontType.Normal) : null;

            if (lOFont == null || !lOFont.IsLoaded)
            {
                Hide();

                return;
            }

            fEnsure();
            mOCanvas.enabled = true;

            fSet(mOStatus, lOFont, pOStatus, Yellow, StatusLeft, StatusTop, false);
            fSet(mONotice, lOFont, pONotice, pbNoticeAlarm ? Coral : Yellow, ViewLeft + ((ViewWidth - TextWidth) / 2), NoticeTop, true);

            List<string> lsChat = null;

            if (!string.IsNullOrEmpty(psChat))
                lsChat = new List<string> { fTail(lOFont, psChat, TextWidth) };

            fSet(mOChat, lOFont, lsChat, White, StatusLeft, ChatTop, false);
        }

        public void Hide()
        {
            if (mOCanvas != null)
                mOCanvas.enabled = false;
        }

        public void Destroy()
        {
            fRelease(mOStatus);
            fRelease(mONotice);
            fRelease(mOChat);

            if (mOCanvas != null)
                Object.Destroy(mOCanvas.gameObject);

            mOCanvas = null;
        }

        private void fEnsure()
        {
            if (mOCanvas != null)
                return;

            mOCanvas = UWUiKit.CreateClassicCanvas(null, "CoopHud", 900);
            Object.DontDestroyOnLoad(mOCanvas.gameObject);
            mOFrame = UWUiKit.CreateClassicFrame(mOCanvas.transform, "Frame");
            mOStatus = fMakeLine("Status");
            mONotice = fMakeLine("Notice");
            mOChat = fMakeLine("Chat");
        }

        private Line fMakeLine(string psName)
        {
            return new Line { Back = fMakeImage(psName + "Shadow"), Image = fMakeImage(psName) };
        }

        private RawImage fMakeImage(string psName)
        {
            GameObject lOObject = new GameObject(psName, typeof(RectTransform), typeof(RawImage));

            lOObject.transform.SetParent(mOFrame, false);

            RectTransform lORect = (RectTransform)lOObject.transform;

            lORect.anchorMin = new Vector2(0f, 1f);
            lORect.anchorMax = new Vector2(0f, 1f);
            lORect.pivot = new Vector2(0f, 1f);

            RawImage lOImage = lOObject.GetComponent<RawImage>();

            lOImage.raycastTarget = false;
            lOImage.enabled = false;

            return lOImage;
        }

        private static void fSet(Line pOLine, UWFont pOFont, IReadOnlyList<string> pOLines, Color32 pOColour, int piLeft, int piTop, bool pbCentred)
        {
            if (pOLines == null || pOLines.Count == 0)
            {
                pOLine.Image.enabled = false;
                pOLine.Back.enabled = false;
                pOLine.Slot.Release();
                pOLine.BackSlot.Release();

                return;
            }

            int liWidth = 1;

            foreach (string lsLine in pOLines)
                liWidth = Mathf.Max(liWidth, pOFont.MeasureText(lsLine, 0, UWFontRenderer.CharacterSpacing));

            if (pbCentred)
                liWidth = Mathf.Max(liWidth, TextWidth);

            Color32[] lyColour = { pOColour };
            Color32[] lyBack = { Shadow };

            fPicture(pOLine.Image, pOLine.Slot.Set(pOFont, pOLines, liWidth, lyColour, UWTextRaster.ColoursEnum.Codes, pbCentred, FilterMode.Point, false, out bool _),
                piLeft, piTop);
            fPicture(pOLine.Back, pOLine.BackSlot.Set(pOFont, pOLines, liWidth, lyBack, UWTextRaster.ColoursEnum.Codes, pbCentred, FilterMode.Point, false, out bool _),
                piLeft + 1, piTop + 1);
        }

        private static void fPicture(RawImage pOImage, UWTextTextures.Handle pOHandle, int piLeft, int piTop)
        {
            if (pOHandle == null || pOHandle.Texture == null)
            {
                pOImage.enabled = false;

                return;
            }

            pOImage.texture = pOHandle.Texture;
            ((RectTransform)pOImage.transform).sizeDelta = new Vector2(pOHandle.Texture.width, pOHandle.Texture.height);
            ((RectTransform)pOImage.transform).anchoredPosition = new Vector2(piLeft, -piTop);
            pOImage.enabled = true;
        }

        private static void fRelease(Line pOLine)
        {
            if (pOLine == null)
                return;

            pOLine.Slot.Release();
            pOLine.BackSlot.Release();
        }

        // The end of a line that fits the width (what is being typed).
        private static string fTail(UWFont pOFont, string psText, int piWidth)
        {
            string lsShown = psText;

            while (lsShown.Length > 1 && pOFont.MeasureText(lsShown, 0, UWFontRenderer.CharacterSpacing) > piWidth)
                lsShown = lsShown.Substring(1);

            return lsShown;
        }
    }
}
