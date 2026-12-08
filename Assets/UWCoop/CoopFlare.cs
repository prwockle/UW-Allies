using System.Collections.Generic;
using UnityEngine;
using UWDataImport.UWData;

namespace UWCoop
{
    // Where the caller stands, in the view (DFU Allies' Detect Ally, in the world rather than on the map): for a few
    // seconds after the other player's call is heard (CoopCall), their name and how many squares away stand over their
    // head in the 3D view, through the walls - or at the view's left or right edge, with an arrow, while they stand behind
    // or beside this player. Only on the same level; in the game's own font with the HUD's shadow, on its classic canvas.
    public sealed class CoopFlare
    {
        private readonly RectTransform mOFrame;
        private readonly CoopHud.Line mOLine;
        private readonly List<string> mOOne = new List<string> { string.Empty };

        // What was last drawn, for the log and the tests.
        public int Frames { get; private set; }

        public string LastText { get; private set; } = string.Empty;

        public bool LastInView { get; private set; }

        private bool mbShown;

        public CoopFlare(RectTransform pOFrame)
        {
            mOFrame = pOFrame;
            mOLine = CoopHud.MakeLine(pOFrame, "Flare");
        }

        // The name and distance over pOHead (a world point), or at the view's edge on its side.
        public void Show(UWFont pOFont, string psName, Vector3 pOHead, int piSquares)
        {
            Camera lOCamera = Camera.main;

            if (lOCamera == null || pOFont == null)
            {
                Hide();

                return;
            }

            // The 3D view's corners in the classic screen's pixels (the camera draws only into the view's window).
            Rect lOPixels = lOCamera.pixelRect;

            if (!fToFrame(new Vector2(lOPixels.xMin, lOPixels.yMax), out Vector2 lOTopLeft) || !fToFrame(new Vector2(lOPixels.xMax, lOPixels.yMin), out Vector2 lOBottomRight))
            {
                Hide();

                return;
            }

            int liViewLeft = Mathf.Max(0, Mathf.CeilToInt(lOTopLeft.x));
            int liViewTop = Mathf.Max(0, Mathf.CeilToInt(lOTopLeft.y));
            int liViewRight = Mathf.Min(UWScreenUi.ScreenWidth, Mathf.FloorToInt(lOBottomRight.x));
            int liViewBottom = Mathf.Min(UWScreenUi.ScreenHeight, Mathf.FloorToInt(lOBottomRight.y));
            int liLineHeight = pOFont.Height > 0 ? pOFont.Height : 6;

            Vector3 lOScreen = lOCamera.WorldToScreenPoint(pOHead);
            bool lbInView = lOScreen.z > 0f && lOPixels.Contains(new Vector2(lOScreen.x, lOScreen.y));
            string lsText = psName + ", " + piSquares + (piSquares == 1 ? " square" : " squares");
            int liLeft;
            int liTop;

            if (lbInView && fToFrame(new Vector2(lOScreen.x, lOScreen.y), out Vector2 lOAt))
            {
                int liWidth = CoopHud.MeasureText(pOFont, lsText);

                liLeft = Mathf.RoundToInt(lOAt.x) - (liWidth / 2);
                liTop = Mathf.RoundToInt(lOAt.y) - liLineHeight - 2;
                liLeft = Mathf.Clamp(liLeft, liViewLeft + 1, Mathf.Max(liViewLeft + 1, liViewRight - liWidth - 2));
                liTop = Mathf.Clamp(liTop, liViewTop + 1, Mathf.Max(liViewTop + 1, liViewBottom - liLineHeight - 2));
            }
            else
            {
                // Behind or beside: at the edge on their side, halfway down the view. The camera's own right is +X.
                bool lbRight = lOCamera.transform.InverseTransformPoint(pOHead).x >= 0f;

                lbInView = false;
                lsText = lbRight ? lsText + fArrow(pOFont, '>') : fArrow(pOFont, '<') + lsText;

                int liWidth = CoopHud.MeasureText(pOFont, lsText);

                liLeft = lbRight ? liViewRight - liWidth - 2 : liViewLeft + 1;
                liTop = ((liViewTop + liViewBottom) / 2) - (liLineHeight / 2);
            }

            mOOne[0] = lsText;
            CoopHud.SetLine(mOLine, pOFont, mOOne, CoopHud.Yellow, liLeft, liTop, false);

            if (!mbShown || lbInView != LastInView)
                Debug.Log("[Coop] flare: \"" + lsText + "\" " + (lbInView ? "over them in the view" : "at the view's edge") + " at " + liLeft + "/" + liTop);

            mbShown = true;
            Frames++;
            LastText = lsText;
            LastInView = lbInView;
        }

        public void Hide()
        {
            if (!mbShown)
                return;

            mbShown = false;
            CoopHud.SetLine(mOLine, null, null, default, 0, 0, false);
        }

        public void Destroy()
        {
            CoopHud.ReleaseLine(mOLine);
        }

        // A screen point (Unity's: from the bottom left) in the classic screen's pixels (from the top left).
        private bool fToFrame(Vector2 pOScreen, out Vector2 pOPixel)
        {
            pOPixel = default;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(mOFrame, pOScreen, null, out Vector2 lOLocal))
                return false;

            Rect lORect = mOFrame.rect;

            if (lORect.width <= 0f || lORect.height <= 0f)
                return false;

            pOPixel = new Vector2((lOLocal.x - lORect.xMin) * UWScreenUi.ScreenWidth / lORect.width, (lORect.yMax - lOLocal.y) * UWScreenUi.ScreenHeight / lORect.height);

            return true;
        }

        // The arrow, where the font draws one (its own glyph with ink); a space beside the name.
        private static string fArrow(UWFont pOFont, char pcArrow)
        {
            if (!pOFont.TryGetOwnGlyph(pcArrow, out UWFont.Glyph lOGlyph) || lOGlyph.Width <= 0)
                return string.Empty;

            return pcArrow == '>' ? " >" : "< ";
        }
    }
}
