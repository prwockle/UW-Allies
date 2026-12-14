using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UWDataImport.UWData;

namespace UWCoop
{
    // The co-op text on screen, in the game's own font (font5x6p, the one of the message scroll) drawn the way the game
    // draws it: UWTextTextures makes the pictures, which sit on a classic 320x200 canvas fitted to the window like the
    // game's own screens. No engine font is used anywhere. Each line has a black copy one pixel down and right for
    // legibility over the picture. The party panel (CoopPartyPanel) sits on the same canvas, top left in the view.
    public sealed class CoopHud
    {
        // Where things go, in the classic screen's pixels. The 3D view is about 52..226 across and 20..130 down in the
        // first game, 16..224 across and 17..144 down in the second.
        public static int ViewLeft => CoopGame.IsUw2 ? 16 : 52;
        public static int ViewWidth => CoopGame.IsUw2 ? 208 : 174;
        public static int StatusLeft => ViewLeft + 2;
        public static int StatusTop => CoopGame.IsUw2 ? 19 : 22;
        private static int ChatTop => CoopGame.IsUw2 ? 134 : 124;
        private static int NoticeTop => CoopGame.IsUw2 ? 88 : 80;
        private const int TextWidth = 170;

        public static readonly Color32 Yellow = new Color32(252, 224, 96, 255);
        public static readonly Color32 Coral = new Color32(252, 120, 96, 255);
        public static readonly Color32 Green = new Color32(124, 224, 112, 255);
        public static readonly Color32 White = new Color32(255, 255, 255, 255);
        private static readonly Color32 Shadow = new Color32(0, 0, 0, 255);

        public sealed class Line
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
        private CoopPartyPanel mOParty;
        private CoopAskBox mOAsk;
        private CoopInspectBox mOInspect;
        private CoopMapMark mOMapMark;
        private CoopFlare mOFlare;

        // A question to this player (CoopRest's), null while there is none: the question and its two answers.
        public sealed class Question
        {
            public string Text;
            public string Yes;
            public string No;
        }

        // The answer of the shown question under the pointer: 0 yes, 1 no, -1 none.
        public int AskPointed => mOAsk != null ? mOAsk.Pointed : -1;

        // Shows what is given; an empty list hides that line, an empty party the panel. Call every frame while in the
        // dungeon, or Hide.
        public void Show(UWLevelLoader pOLoader, IReadOnlyList<string> pOStatus, IReadOnlyList<CoopPartyMember> pOParty, IReadOnlyList<string> pONotice,
            bool pbNoticeAlarm, string psChat, Question pOAsk = null, CoopInspect.Card pOInspect = null)
        {
            UWFont lOFont = pOLoader != null && pOLoader.UWDataImporter != null ? pOLoader.UWDataImporter.Fonts.Get(UWFonts.FontType.Normal) : null;

            if (lOFont == null || !lOFont.IsLoaded)
            {
                Hide();

                return;
            }

            fEnsure();
            mOCanvas.enabled = true;

            // Under the panel, the status lines (a hint, the join) - unless the pointer's card lies there.
            int liPanel = mOParty.Show(pOLoader, lOFont, pOParty);

            SetLine(mOStatus, lOFont, mOParty.CardShown ? null : pOStatus, Yellow, StatusLeft, StatusTop + liPanel, false);
            SetLine(mONotice, lOFont, pONotice, pbNoticeAlarm ? Coral : Yellow, ViewLeft + ((ViewWidth - TextWidth) / 2), NoticeTop, true);

            List<string> lsChat = null;

            if (!string.IsNullOrEmpty(psChat))
                lsChat = new List<string> { fTail(lOFont, psChat, TextWidth) };

            SetLine(mOChat, lOFont, lsChat, White, StatusLeft, ChatTop, false);

            // The question over the notice's place, the middle of the view.
            if (pOAsk != null)
                mOAsk.Show(lOFont, pOAsk.Text, pOAsk.Yes, pOAsk.No, NoticeTop);
            else
                mOAsk.Hide();

            // The inspection card over the whole view (CoopInspect).
            if (pOInspect != null)
            {
                int liTop = (CoopGame.IsUw2 ? UWClassicLayoutUw2.Frame.ViewWindowTop : UWClassicLayout.Frame.ViewWindowTop) + 2;
                int liHeight = (CoopGame.IsUw2 ? UWClassicLayoutUw2.Frame.ViewWindowHeight : UWClassicLayout.Frame.ViewWindowHeight) - 4;

                mOInspect.Show(lOFont, pOInspect, liTop, liHeight);
            }
            else
            {
                mOInspect.Hide();
            }
        }

        // The other player's mark on the open map (CoopMapMark), or none with a null name. Call after Show, each frame.
        public void ShowMapMark(UWLevelLoader pOLoader, string psName, float pfX, float pfZ, int piLevelIndex)
        {
            UWFont lOFont = pOLoader != null && pOLoader.UWDataImporter != null ? pOLoader.UWDataImporter.Fonts.Get(UWFonts.FontType.Small) : null;

            if (mOMapMark == null)
                return;

            if (psName == null || lOFont == null || !lOFont.IsLoaded || mOCanvas == null || !mOCanvas.enabled)
            {
                mOMapMark.Hide();

                return;
            }

            mOMapMark.Show(pOLoader, lOFont, psName, pfX, pfZ, piLevelIndex);
        }

        // The caller's name and distance in the 3D view (CoopFlare), or none with a null name. Call after Show, each frame.
        public void ShowFlare(UWLevelLoader pOLoader, string psName, Vector3 pOHead, int piSquares)
        {
            UWFont lOFont = pOLoader != null && pOLoader.UWDataImporter != null ? pOLoader.UWDataImporter.Fonts.Get(UWFonts.FontType.Normal) : null;

            if (mOFlare == null)
                return;

            if (psName == null || lOFont == null || !lOFont.IsLoaded || mOCanvas == null || !mOCanvas.enabled)
            {
                mOFlare.Hide();

                return;
            }

            mOFlare.Show(lOFont, psName, pOHead, piSquares);
        }

        public CoopFlare Flare => mOFlare;

        // The square the other player's map mark stands on, -1 while none is drawn (for the tests).
        public int MapMarkTileX => mOMapMark != null ? mOMapMark.ShownTileX : -1;

        public int MapMarkTileY => mOMapMark != null ? mOMapMark.ShownTileY : -1;

        public void Hide()
        {
            if (mOCanvas != null)
                mOCanvas.enabled = false;

            if (mOAsk != null)
                mOAsk.Hide();

            if (mOMapMark != null)
                mOMapMark.Hide();

            if (mOFlare != null)
                mOFlare.Hide();
        }

        public void Destroy()
        {
            ReleaseLine(mOStatus);
            ReleaseLine(mONotice);
            ReleaseLine(mOChat);

            if (mOParty != null)
                mOParty.Destroy();

            if (mOAsk != null)
                mOAsk.Destroy();

            if (mOMapMark != null)
                mOMapMark.Destroy();

            if (mOFlare != null)
                mOFlare.Destroy();

            if (mOCanvas != null)
                Object.Destroy(mOCanvas.gameObject);

            mOCanvas = null;
            mOParty = null;
            mOAsk = null;
            mOMapMark = null;
            mOFlare = null;
        }

        private void fEnsure()
        {
            if (mOCanvas != null)
                return;

            mOCanvas = UWUiKit.CreateClassicCanvas(null, "CoopHud", 900);
            Object.DontDestroyOnLoad(mOCanvas.gameObject);
            mOFrame = UWUiKit.CreateClassicFrame(mOCanvas.transform, "Frame");
            mOStatus = MakeLine(mOFrame, "Status");
            mONotice = MakeLine(mOFrame, "Notice");
            mOChat = MakeLine(mOFrame, "Chat");
            mOParty = new CoopPartyPanel(mOFrame);
            mOAsk = new CoopAskBox(mOFrame);
            mOInspect = new CoopInspectBox(mOFrame);
            mOMapMark = new CoopMapMark(mOFrame);
            mOFlare = new CoopFlare(mOFrame);
        }

        public static Line MakeLine(RectTransform pOFrame, string psName)
        {
            return new Line { Back = MakeImage(pOFrame, psName + "Shadow"), Image = MakeImage(pOFrame, psName) };
        }

        // A picture placed by its top left corner in the classic screen's pixels (Place).
        public static RawImage MakeImage(RectTransform pOFrame, string psName)
        {
            GameObject lOObject = new GameObject(psName, typeof(RectTransform), typeof(RawImage));

            lOObject.transform.SetParent(pOFrame, false);

            RectTransform lORect = (RectTransform)lOObject.transform;

            lORect.anchorMin = new Vector2(0f, 1f);
            lORect.anchorMax = new Vector2(0f, 1f);
            lORect.pivot = new Vector2(0f, 1f);

            RawImage lOImage = lOObject.GetComponent<RawImage>();

            lOImage.raycastTarget = false;
            lOImage.enabled = false;

            return lOImage;
        }

        public static void Place(RawImage pOImage, int piLeft, int piTop, int piWidth, int piHeight)
        {
            ((RectTransform)pOImage.transform).sizeDelta = new Vector2(piWidth, piHeight);
            ((RectTransform)pOImage.transform).anchoredPosition = new Vector2(piLeft, -piTop);
        }

        // pbShadow false leaves the black copy out (ink on the map's parchment, as the game writes its own notes).
        public static void SetLine(Line pOLine, UWFont pOFont, IReadOnlyList<string> pOLines, Color32 pOColour, int piLeft, int piTop, bool pbCentred,
            bool pbShadow = true)
        {
            if (pOLines == null || pOLines.Count == 0 || pOFont == null)
            {
                pOLine.Image.enabled = false;
                pOLine.Back.enabled = false;
                ReleaseLine(pOLine);

                return;
            }

            int liWidth = 1;

            foreach (string lsLine in pOLines)
                liWidth = Mathf.Max(liWidth, MeasureText(pOFont, lsLine));

            if (pbCentred)
                liWidth = Mathf.Max(liWidth, TextWidth);

            Color32[] lyColour = { pOColour };
            Color32[] lyBack = { Shadow };

            fPicture(pOLine.Image, pOLine.Slot.Set(pOFont, pOLines, liWidth, lyColour, UWTextRaster.ColoursEnum.Codes, pbCentred, FilterMode.Point, false, out bool _),
                piLeft, piTop);
            if (!pbShadow)
            {
                pOLine.Back.enabled = false;
                pOLine.BackSlot.Release();

                return;
            }

            fPicture(pOLine.Back, pOLine.BackSlot.Set(pOFont, pOLines, liWidth, lyBack, UWTextRaster.ColoursEnum.Codes, pbCentred, FilterMode.Point, false, out bool _),
                piLeft + 1, piTop + 1);
        }

        public static int MeasureText(UWFont pOFont, string psText)
        {
            return pOFont.MeasureText(psText, 0, UWFontRenderer.CharacterSpacing);
        }

        private static void fPicture(RawImage pOImage, UWTextTextures.Handle pOHandle, int piLeft, int piTop)
        {
            if (pOHandle == null || pOHandle.Texture == null)
            {
                pOImage.enabled = false;

                return;
            }

            pOImage.texture = pOHandle.Texture;
            Place(pOImage, piLeft, piTop, pOHandle.Texture.width, pOHandle.Texture.height);
            pOImage.enabled = true;
        }

        public static void ReleaseLine(Line pOLine)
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

            while (lsShown.Length > 1 && MeasureText(pOFont, lsShown) > piWidth)
                lsShown = lsShown.Substring(1);

            return lsShown;
        }
    }
}
