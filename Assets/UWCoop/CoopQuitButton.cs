using UnityEngine;
using UnityEngine.UI;
using UWDataImport;
using UWDataImport.UWData;

namespace UWCoop
{
    // THE MAIN MENU'S QUIT (per user 2026-12-10: in full screen there is no window to close). The original has no such
    // button and so no picture of one: the word in the game's big font, drawn as the main menu draws its captions, under
    // the four of them. Both games, single player too.
    public sealed class CoopQuitButton
    {
        private const string Word = "Quit";

        private RawImage mOArea;
        private RawImage mOLabel;
        private readonly RawImage[] mOUnder = new RawImage[2];
        private int miTop;

        // The pointer's rectangle (the pad steps onto it too).
        public RawImage Area => mOArea;

        public bool IsOver => UWScreenUi.IsMouseOver(mOArea);

        // The word's top edge in the original's pixels from the screen's top.
        public void Create(RectTransform pOFrame, int piTop)
        {
            miTop = piTop;
            mOArea = UWUiKit.CreateRawImageAt(pOFrame, "Quit", (UWScreenUi.ScreenWidth - 56) / 2, piTop);
            mOArea.rectTransform.sizeDelta = new Vector2(56f, 12f);
            mOArea.color = new Color(1f, 1f, 1f, 0f);

            // What lies under the word first.
            for (int liAt = 0; liAt < mOUnder.Length; liAt++)
            {
                mOUnder[liAt] = UWUiKit.CreateRawImageAt(pOFrame, "Quit shadow", 0, 0);
                mOUnder[liAt].raycastTarget = false;
            }

            mOLabel = UWUiKit.CreateRawImageAt(pOFrame, "Quit word", 0, 0);
            mOLabel.raycastTarget = false;
        }

        public void Show(bool pbShow)
        {
            if (mOArea == null)
                return;

            mOArea.gameObject.SetActive(pbShow);
            mOLabel.gameObject.SetActive(pbShow);

            foreach (RawImage lOUnder in mOUnder)
                lOUnder.gameObject.SetActive(pbShow);
        }

        // As the captions: the first game's with its black shadow, in the save list's two colours (pOLit, pOUnlit); the
        // second game's broad, in its buttons' own.
        public void Draw(DataImport pOData, bool pbSecond, bool pbLit, Color32 pOLit, Color32 pOUnlit)
        {
            UWFont lOFont = pOData != null ? pOData.Fonts.Get(UWFonts.FontType.Big) : null;

            if (mOArea == null || lOFont == null)
                return;

            if (pbSecond)
            {
                const int liPalette = UWClassicLayoutUw2.MainMenu.Palette;
                Color32 lOInk = UWColourVision.Apply(UWScreenUi.GetColour(pOData.Palettes, liPalette,
                    pbLit ? UWClassicLayoutUw2.MainMenu.CaptionLitColour : UWClassicLayoutUw2.MainMenu.CaptionColour));
                Color32 lOEdge = UWColourVision.Apply(UWScreenUi.GetColour(pOData.Palettes, liPalette,
                    pbLit ? UWClassicLayoutUw2.MainMenu.CaptionLitEdge : UWClassicLayoutUw2.MainMenu.CaptionEdge));

                fWrite(mOUnder[0], lOFont, lOEdge, -1, 1);
                fWrite(mOUnder[1], lOFont, lOInk, 1, 0);
                fWrite(mOLabel, lOFont, lOInk, 0, 0);

                return;
            }

            fWrite(mOUnder[0], lOFont, new Color32(0, 0, 0, 255), 1, 1);
            fWrite(mOUnder[1], lOFont, new Color32(0, 0, 0, 255), 2, 2);
            fWrite(mOLabel, lOFont, pbLit ? pOLit : pOUnlit, 0, 0);
        }

        private void fWrite(RawImage pOImage, UWFont pOFont, Color32 pOColour, int piRight, int piDown)
        {
            UWScreenUi.SetText(pOImage, pOFont, Word, pOColour, UWScreenUi.ScreenWidth, true);
            UWScreenUi.Place(pOImage, piRight, miTop + piDown);
        }

        public static void Quit()
        {
            Debug.Log("[Game] Main menu: Quit.");

#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
