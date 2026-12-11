using System;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using UWDataImport.UWData;

namespace UWCoop
{
    // The release's name: under the lettering of both games' title screens, with its credit, in the game's own fonts,
    // and in the title of the game's window.
    public static class CoopTitle
    {
        public const string Release = "Britannia Allies";
        public const string Short = "UW Allies";
        public const string Version = "1.0";
        public const string Credit = Short + " v" + Version + " by prwockle";

        // The rows left free between the title screen's lettering and its first button, per game.
        private const int NameTop = 60, NameTopSecond = 61, CreditTop = 74, CreditTopSecond = 73;

        // The lettering's own colours: the first game's gold, the second's pale steel.
        private static readonly Color32 Gold = new Color32(228, 174, 48, 255);
        private static readonly Color32 Steel = new Color32(190, 190, 222, 255);
        private static readonly Color32 Cream = new Color32(238, 221, 170, 255);
        private static readonly Color32 Pale = new Color32(232, 232, 240, 255);
        private static readonly Color32 Black = new Color32(0, 0, 0, 255);

        public static void Create(RectTransform pOFrame, UWDataImport.DataImport pOData, bool pbSecond)
        {
            if (pOFrame == null || pOData == null || pOData.Fonts == null)
                return;

            UWFont lOName = pOData.Fonts.Get(pbSecond ? UWFonts.FontType.CharacterGeneration : UWFonts.FontType.Big);
            UWFont lOCredit = pOData.Fonts.Get(UWFonts.FontType.Normal);

            fLine(pOFrame, lOName, Release, pbSecond ? Steel : Gold, pbSecond ? NameTopSecond : NameTop);
            fLine(pOFrame, lOCredit, Credit, pbSecond ? Pale : Cream, pbSecond ? CreditTopSecond : CreditTop);
        }

        // Centred, with a black copy a pixel down and right.
        private static void fLine(RectTransform pOFrame, UWFont pOFont, string psText, Color32 pOColour, int piTop)
        {
            if (pOFont == null || !pOFont.IsLoaded)
                return;

            int liWidth = pOFont.MeasureText(psText, 0, UWFontRenderer.CharacterSpacing) + 1;
            int liLeft = (UWScreenUi.ScreenWidth - liWidth) / 2;

            for (int liAt = 1; liAt >= 0; liAt--)
            {
                RawImage lOImage = UWUiKit.CreateRawImageAt(pOFrame, liAt == 1 ? "Release shadow" : "Release line", liLeft + liAt, piTop + liAt);

                lOImage.raycastTarget = false;
                UWScreenUi.SetText(lOImage, pOFont, psText, liAt == 1 ? Black : (Color32)UWColourVision.Apply(pOColour), liWidth, false);
            }
        }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        private delegate bool WindowProc(IntPtr pOWindow, IntPtr pOParameter);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        private static extern bool EnumThreadWindows(uint puiThread, WindowProc pOCall, IntPtr pOParameter);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassNameW(IntPtr pOWindow, StringBuilder pOName, int piMax);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool SetWindowTextW(IntPtr pOWindow, string psText);

        // The player's window is called by the release (the program and its folders keep their names).
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void fNameWindow()
        {
            EnumThreadWindows(GetCurrentThreadId(), fName, IntPtr.Zero);
        }

        [AOT.MonoPInvokeCallback(typeof(WindowProc))]
        private static bool fName(IntPtr pOWindow, IntPtr pOParameter)
        {
            StringBuilder lOClass = new StringBuilder(64);

            GetClassNameW(pOWindow, lOClass, lOClass.Capacity);

            if (lOClass.ToString() == "UnityWndClass")
                SetWindowTextW(pOWindow, Short);

            return true;
        }
#endif
    }
}
