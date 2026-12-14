using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UWDataImport.UWData;

namespace UWCoop
{
    // The inspection card (CoopInspect) on the co-op HUD's classic canvas: a black box over the 3D view with the other player's figure
    // at its own size on the left, and on the right their name in yellow, their class and level, and a line for what they wear, in
    // the game's own font (font5x6p); "Esc: close" under it. Drawn at the classic screen's own pixels like every part of this HUD.
    public sealed class CoopInspectBox
    {
        private const int Pad = 4;
        private const int ColumnGap = 6;
        private const int MinFigureWidth = 40;

        private static readonly Color32 Backing = new Color32(0, 0, 0, 235);
        private static readonly Color32 Border = new Color32(148, 112, 52, 255);
        private static readonly Color32 Dim = new Color32(176, 168, 152, 255);

        private readonly RawImage mOBorder;
        private readonly RawImage mOBack;
        private readonly RawImage mOFigure;
        private readonly CoopHud.Line mOName;
        private readonly CoopHud.Line mOClass;
        private readonly CoopHud.Line mOLines;
        private readonly CoopHud.Line mOHint;
        private readonly List<string> mOOne = new List<string> { string.Empty };

        public bool IsShown { get; private set; }

        public CoopInspectBox(RectTransform pOFrame)
        {
            mOBorder = CoopHud.MakeImage(pOFrame, "InspectBorder");
            mOBack = CoopHud.MakeImage(pOFrame, "InspectBack");
            mOFigure = CoopHud.MakeImage(pOFrame, "InspectFigure");
            mOBorder.texture = Texture2D.whiteTexture;
            mOBack.texture = Texture2D.whiteTexture;
            mOBorder.color = Border;
            mOBack.color = Backing;
            mOName = CoopHud.MakeLine(pOFrame, "InspectName");
            mOClass = CoopHud.MakeLine(pOFrame, "InspectClass");
            mOLines = CoopHud.MakeLine(pOFrame, "InspectLines");
            mOHint = CoopHud.MakeLine(pOFrame, "InspectHint");
        }

        // Over the whole view (its rows from the top: piTop to piTop + piHeight).
        public void Show(UWFont pOFont, CoopInspect.Card pOCard, int piTop, int piHeight)
        {
            int liLineHeight = pOFont.Height > 0 ? pOFont.Height : 6;
            int liLeft = CoopHud.ViewLeft + 2;
            int liWidth = CoopHud.ViewWidth - 4;
            int liFigureWidth = pOCard.Figure != null ? Mathf.Max(MinFigureWidth, pOCard.Figure.width) : 0;
            int liTextLeft = liLeft + Pad + (liFigureWidth > 0 ? liFigureWidth + ColumnGap : 0);
            int liTextWidth = liLeft + liWidth - Pad - liTextLeft;

            CoopHud.Place(mOBorder, liLeft - 1, piTop - 1, liWidth + 2, piHeight + 2);
            CoopHud.Place(mOBack, liLeft, piTop, liWidth, piHeight);
            mOBorder.enabled = true;
            mOBack.enabled = true;

            if (pOCard.Figure != null)
            {
                mOFigure.texture = pOCard.Figure;
                CoopHud.Place(mOFigure, liLeft + Pad + ((liFigureWidth - pOCard.Figure.width) / 2), piTop + Pad, pOCard.Figure.width, pOCard.Figure.height);
                mOFigure.enabled = true;
            }
            else
            {
                mOFigure.enabled = false;
            }

            int liY = piTop + Pad;

            mOOne[0] = fFit(pOFont, pOCard.Title, liTextWidth);
            CoopHud.SetLine(mOName, pOFont, mOOne, CoopHud.Yellow, liTextLeft, liY, false);
            liY += liLineHeight + 1;

            if (pOCard.Class.Length > 0)
            {
                mOOne[0] = fFit(pOFont, pOCard.Class, liTextWidth);
                CoopHud.SetLine(mOClass, pOFont, mOOne, Dim, liTextLeft, liY, false);
                liY += liLineHeight + 1;
            }
            else
            {
                CoopHud.SetLine(mOClass, null, null, CoopHud.White, 0, 0, false);
            }

            liY += 2;

            List<string> lsFitted = new List<string>();

            foreach (string lsLine in pOCard.Lines)
                lsFitted.Add(fFit(pOFont, lsLine, liTextWidth));

            CoopHud.SetLine(mOLines, pOFont, lsFitted, CoopHud.White, liTextLeft, liY, false);

            mOOne[0] = "Esc: close";
            CoopHud.SetLine(mOHint, pOFont, mOOne, Dim, liTextLeft, piTop + piHeight - Pad - liLineHeight, false);
            IsShown = true;
        }

        public void Hide()
        {
            if (!IsShown)
                return;

            IsShown = false;
            mOBorder.enabled = false;
            mOBack.enabled = false;
            mOFigure.enabled = false;
            CoopHud.SetLine(mOName, null, null, CoopHud.White, 0, 0, false);
            CoopHud.SetLine(mOClass, null, null, CoopHud.White, 0, 0, false);
            CoopHud.SetLine(mOLines, null, null, CoopHud.White, 0, 0, false);
            CoopHud.SetLine(mOHint, null, null, CoopHud.White, 0, 0, false);
        }

        // The text cut to the width, with dots where it was cut.
        private static string fFit(UWFont pOFont, string psText, int piWidth)
        {
            if (CoopHud.MeasureText(pOFont, psText) <= piWidth)
                return psText;

            for (int liKeep = psText.Length - 1; liKeep > 1; liKeep--)
            {
                string lsCut = psText.Substring(0, liKeep).TrimEnd() + "...";

                if (CoopHud.MeasureText(pOFont, lsCut) <= piWidth)
                    return lsCut;
            }

            return psText;
        }
    }
}
