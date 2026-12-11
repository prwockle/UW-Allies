using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UWDataImport.UWData;

/// <summary>
/// THE GAME FONT MENUS MOD (per user 2026-12-08: "change the port's menu UI to use the UW font that's used throughout the
/// game - it's jarring to open the port menu to adjust things and the font is like 100x the resolution of the in-game
/// font"). Not part of the co-op; it needs nothing of it.
///
/// The port draws its own windows - the setup bar and its windows, the game menu, the layout editor's window, the help
/// window, the main menu's lines - in Liberation Sans or Lexend Exa (UWUiKit texts that keep their font), and the modern
/// interface's font choice (UWUiFonts) leaves them out on purpose. Here they take the game's own FONT5X6P as UWUiFonts
/// builds it from the player's FONT*.SYS: pixel for pixel, its capitals about as high as the port font's, in whole screen
/// pixels. Every text whose characters the game's font has; a text with one it lacks (another alphabet) keeps the port's
/// font. The windows measure their texts in the font they are drawn in (UWKitRows asks Drawn), so the boxes fit.
///
/// Until the game's data is loaded (the very first setup screen) the port's font stays. -port-menu-font on the command
/// line keeps the port's font everywhere.
///
/// THE GAME'S FONT EVERYWHERE (per user 2026-12-08: "make sure the chat box also uses the UW font - retro fonts are very
/// important to me and to this project"): the port's two switches to its high-resolution font are held to the game's own
/// while the mod is on - the classic texts' (the key F and the Interface window's "modern font", UWTextLabel.UseModernFont:
/// the message scroll, where the chat goes, was drawn in Lexend Exa) and the modern interface's font (UWUiFonts.Face). The
/// key F does nothing then and the two rows leave the Interface window. A language whose letters the game's font lacks
/// (UWTextLabel.FollowLanguage) still switches the classic texts to the port's font, as it would.
/// </summary>
public static class UWGameFontMenus
{
    private sealed class Entry
    {
        public Text Text;

        /// <summary>The font the port gave the text, what it shows where the game's font cannot.</summary>
        public Font Port;
    }

    private static readonly List<Entry> msTexts = new List<Entry>();

    private static bool mbHooked;

    private static int miStampFrame = -1;

    private static Font msLastProbe;

    private static bool? mbEnabled;

    /// <summary>Changes when the game's font comes or is built anew (another game): measures taken before are stale.</summary>
    public static int Stamp { get; private set; }

    public static bool Enabled
    {
        get
        {
            if (mbEnabled == null)
                mbEnabled = Array.IndexOf(Environment.GetCommandLineArgs(), "-port-menu-font") < 0;

            return mbEnabled.Value;
        }
    }

    /// <summary>A text of the port's own windows (UWUiKit.CreateText, a style that keeps its font).</summary>
    public static void Register(Text pOText)
    {
        if (pOText == null || !Enabled)
            return;

        if (!mbHooked)
        {
            Canvas.willRenderCanvases += fApply;
            mbHooked = true;
        }

        msTexts.Add(new Entry { Text = pOText, Port = pOText.font });
        UWFontPixels.Add(pOText); // Co-op:
    }

    /// <summary>The font a text of the port's windows is drawn in: the game's at this size where it has every character,
    /// else the port's.</summary>
    public static Font Drawn(Font pOPort, string psText, bool pbRichText, int piFontSize)
    {
        if (!Enabled)
            return pOPort;

        fRefreshStamp();

        Font lOFont = UWUiFonts.OriginalFor(psText, pbRichText, piFontSize, fData());

        return lOFont != null ? lOFont : pOPort;
    }

    private static UWDataImport.DataImport fData()
    {
        UWLevelLoader lOLoader = UWScene.LevelLoader;

        return lOLoader != null ? lOLoader.UWDataImporter : null;
    }

    private static void fRefreshStamp()
    {
        if (miStampFrame == Time.frameCount)
            return;

        miStampFrame = Time.frameCount;

        Font lOProbe = UWUiFonts.OriginalFor(" ", false, 15, fData());

        if (lOProbe == msLastProbe)
            return;

        msLastProbe = lOProbe;
        Stamp++;
        Debug.Log("[GameFontMenus] " + (lOProbe != null ? "the port's windows in the game's font" : "the game's font is not loaded, the port's font stays"));
    }

    /// <summary>The port's texts drawn last frame in the game's font and in the port's (for the log and the tests).</summary>
    public static int GameFontTexts { get; private set; }

    public static int PortFontTexts { get; private set; }

    private static void fApply()
    {
        int liGame = 0, liPort = 0;

        for (int liAt = msTexts.Count - 1; liAt >= 0; liAt--)
        {
            Entry lOEntry = msTexts[liAt];
            Text lOText = lOEntry.Text;

            if (lOText == null)
            {
                msTexts.RemoveAt(liAt);
                continue;
            }

            // A window may set its text's font itself: that is the port's from then on.
            if (lOText.font != null && !UWUiFonts.IsOriginal(lOText.font))
                lOEntry.Port = lOText.font;

            if (!lOText.isActiveAndEnabled)
                continue;

            Font lOWanted = Drawn(lOEntry.Port, lOText.text, lOText.supportRichText, lOText.fontSize);

            if (lOWanted != null && lOText.font != lOWanted)
                lOText.font = lOWanted;

            if (string.IsNullOrEmpty(lOText.text))
                continue;

            if (UWUiFonts.IsOriginal(lOText.font))
                liGame++;
            else
                liPort++;
        }

        GameFontTexts = liGame;
        PortFontTexts = liPort;
    }
}
