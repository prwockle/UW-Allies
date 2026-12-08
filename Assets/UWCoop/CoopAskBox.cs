using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UWDataImport.UWData;

namespace UWCoop
{
    // A question to this player with two answers, as DFU Allies' prompt window ("Host wants to sleep." Sleep / Not yet):
    // a black box in the middle of the 3D view on the co-op HUD's classic canvas, the question in yellow, the answers as two
    // buttons in the game's own font (font5x6p) - the one under the pointer in yellow. CoopRest reads the keys and clicks.
    public sealed class CoopAskBox
    {
        private const int Pad = 4;
        private const int ButtonGap = 8;
        private const int ButtonPadX = 3;
        private const int ButtonPadY = 2;

        private static readonly Color32 Backing = new Color32(0, 0, 0, 220);
        private static readonly Color32 Border = new Color32(148, 112, 52, 255);
        private static readonly Color32 ButtonFill = new Color32(56, 44, 28, 255);

        private readonly RawImage mOBorder;
        private readonly RawImage mOBack;
        private readonly CoopHud.Line mOQuestion;
        private readonly RawImage[] mOButtons = new RawImage[2];
        private readonly CoopHud.Line[] mOLabels = new CoopHud.Line[2];
        private readonly List<string> mOOne = new List<string> { string.Empty };

        public bool IsShown { get; private set; }

        public CoopAskBox(RectTransform pOFrame)
        {
            mOBorder = fFilled(pOFrame, "AskBorder", Border);
            mOBack = fFilled(pOFrame, "AskBack", Backing);
            mOQuestion = CoopHud.MakeLine(pOFrame, "AskQuestion");

            for (int liAt = 0; liAt < 2; liAt++)
            {
                mOButtons[liAt] = fFilled(pOFrame, "AskButton" + liAt, ButtonFill);
                mOLabels[liAt] = CoopHud.MakeLine(pOFrame, "AskLabel" + liAt);
            }
        }

        // The answer under the pointer: 0 the first, 1 the second, -1 none.
        public int Pointed
        {
            get
            {
                if (!IsShown || !UWPointer.HasMouse)
                    return -1;

                for (int liAt = 0; liAt < 2; liAt++)
                {
                    if (UWScreenUi.IsMouseOver(mOButtons[liAt]))
                        return liAt;
                }

                return -1;
            }
        }

        // Centred in the view around piMiddle (classic pixels from the top).
        public void Show(UWFont pOFont, string psQuestion, string psYes, string psNo, int piMiddle)
        {
            string[] lsLabels = { psYes, psNo };
            int[] liLabelWidth = { CoopHud.MeasureText(pOFont, psYes), CoopHud.MeasureText(pOFont, psNo) };
            int liButtonsWidth = liLabelWidth[0] + liLabelWidth[1] + (4 * ButtonPadX) + ButtonGap;
            int liQuestionWidth = CoopHud.MeasureText(pOFont, psQuestion);
            int liLineHeight = pOFont.Height > 0 ? pOFont.Height : 6;
            int liButtonHeight = liLineHeight + (2 * ButtonPadY);
            int liWidth = Mathf.Max(liButtonsWidth, liQuestionWidth) + (2 * Pad);
            int liHeight = Pad + liLineHeight + Pad + liButtonHeight + Pad;
            int liLeft = CoopHud.ViewLeft + ((CoopHud.ViewWidth - liWidth) / 2);
            int liTop = piMiddle - (liHeight / 2);
            int liPointed = Pointed;

            CoopHud.Place(mOBorder, liLeft - 1, liTop - 1, liWidth + 2, liHeight + 2);
            CoopHud.Place(mOBack, liLeft, liTop, liWidth, liHeight);
            mOBorder.enabled = true;
            mOBack.enabled = true;

            mOOne[0] = psQuestion;
            CoopHud.SetLine(mOQuestion, pOFont, mOOne, CoopHud.Yellow, liLeft + ((liWidth - liQuestionWidth) / 2), liTop + Pad, false);

            int liX = liLeft + ((liWidth - liButtonsWidth) / 2);
            int liY = liTop + Pad + liLineHeight + Pad;

            for (int liAt = 0; liAt < 2; liAt++)
            {
                int liButtonWidth = liLabelWidth[liAt] + (2 * ButtonPadX);

                CoopHud.Place(mOButtons[liAt], liX, liY, liButtonWidth, liButtonHeight);
                mOButtons[liAt].enabled = true;
                mOOne[0] = lsLabels[liAt];
                CoopHud.SetLine(mOLabels[liAt], pOFont, mOOne, liPointed == liAt ? CoopHud.Yellow : CoopHud.White, liX + ButtonPadX, liY + ButtonPadY, false);
                liX += liButtonWidth + ButtonGap;
            }

            IsShown = true;
        }

        public void Hide()
        {
            if (!IsShown)
                return;

            IsShown = false;
            mOBorder.enabled = false;
            mOBack.enabled = false;
            CoopHud.SetLine(mOQuestion, null, null, CoopHud.White, 0, 0, false);

            for (int liAt = 0; liAt < 2; liAt++)
            {
                mOButtons[liAt].enabled = false;
                CoopHud.SetLine(mOLabels[liAt], null, null, CoopHud.White, 0, 0, false);
            }
        }

        public void Destroy()
        {
            CoopHud.ReleaseLine(mOQuestion);

            foreach (CoopHud.Line lOLabel in mOLabels)
                CoopHud.ReleaseLine(lOLabel);
        }

        private static RawImage fFilled(RectTransform pOFrame, string psName, Color32 pOColour)
        {
            RawImage lOImage = CoopHud.MakeImage(pOFrame, psName);

            lOImage.texture = Texture2D.whiteTexture;
            lOImage.color = pOColour;

            return lOImage;
        }
    }
}
