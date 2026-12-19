using System;
using UnityEngine;
using UWCoop;
using UWDataImport.UWData;
using Kind = UWSetupRow.KindEnum;

/// <summary>
/// Co-op: THE NETWORK WINDOW of the bar (per user 2026-12-19: the status text the co-op drew over the view all the time hindered
/// the play, so it moved into a window of its own, opened from the bar that shows over the escape menu and the classic options
/// in both games). The page is made of lines worked out on every pass (UWSetupRow.TextOf) from CoopNetworkInfo - the link's state,
/// who is who, where the other player is, the addresses to give, the traffic, the build, the keys - and one switch, "Network text
/// in the view", which puts the old lines back over the view. The bar's item and the window exist in co-op launches only
/// (CoopNetworkInfo.Available).
/// </summary>
public partial class UWSetupMenu
{
    private UWSetupPage mONetworkPage;

    /// <summary>Co-op: the Network window as the bar's one open window - for the test's picture of it (CoopTest). Nothing without the bar.</summary>
    public static void OpenNetworkWindow()
    {
        if (msMainMenuInstance == null)
            return;

        msMainMenuInstance.fOpenDialog(DialogEnum.Network);
        msMainMenuInstance.mbBarShown = true;
    }

    private static UWSetupRow fNetworkLine(string psId, Func<string> pfText, UWSetupRow.LookEnum peLook = UWSetupRow.LookEnum.Row, Func<bool> pfVisible = null)
    {
        return new UWSetupRow { Kind = Kind.Info, Id = "network." + psId, TextOf = pfText, Look = peLook, VisibleWhen = pfVisible, Advance = 22f };
    }

    private static UWSetupRow fNetworkHeading(string psId, string psText)
    {
        return new UWSetupRow { Kind = Kind.Info, Id = "network." + psId, Text = psText, Look = UWSetupRow.LookEnum.Heading, Advance = 26f };
    }

    private UWSetupPage fBuildNetworkPage()
    {
        return new UWSetupPage("network")
            .Add(fTitle("network.title", UWText.T("setup.network.title")))
            .Add(fHint("network.intro", UWText.T("setup.network.intro"), 14f))
            .Add(fNetworkHeading("link", UWText.T("setup.network.link")))
            .Add(fNetworkLine("state", CoopNetworkInfo.State, UWSetupRow.LookEnum.Accent))
            .Add(fNetworkLine("you", CoopNetworkInfo.You))
            .Add(fNetworkLine("where", CoopNetworkInfo.Where))
            .Add(fNetworkLine("addresses", CoopNetworkInfo.Addresses, UWSetupRow.LookEnum.Row, () => CoopNetworkInfo.IsHost))
            .Add(fNetworkLine("game", CoopNetworkInfo.Game))
            .Add(fNetworkLine("other", CoopNetworkInfo.Other))
            .Add(fNetworkLine("traffic", CoopNetworkInfo.Traffic, UWSetupRow.LookEnum.Dim))
            .Add(fNetworkLine("build", CoopNetworkInfo.Build, UWSetupRow.LookEnum.Dim))
            .Add(new UWSetupRow { Kind = Kind.Space, Advance = 8f })
            .Add(fNetworkHeading("voice", UWText.T("setup.network.voice")))
            .Add(new UWSetupRow { Kind = Kind.Hint, Id = "network.voice_line", TextOf = CoopNetworkInfo.Voice, Advance = 14f })
            .Add(fNetworkHeading("keys", UWText.T("setup.network.keys")))
            .Add(fNetworkLine("keys_one", CoopNetworkInfo.KeysOne))
            .Add(fNetworkLine("keys_two", CoopNetworkInfo.KeysTwo))
            .Add(new UWSetupRow { Kind = Kind.Hint, Id = "network.commands", TextOf = CoopNetworkInfo.Commands, Advance = 14f })
            .Add(fNetworkHeading("view", UWText.T("setup.network.view")))
            .Add(new UWSetupRow
            {
                Kind = Kind.Toggle, Id = "network.in_view", Text = UWText.T("setup.network.in_view"), Advance = 30f,
                GetOn = () => CoopNetworkInfo.InView, SetOn = pbOn => CoopNetworkInfo.InView = pbOn
            })
            .Add(fHint("network.in_view.hint", UWText.T("setup.network.in_view.hint"), 14f));
    }

    /// <summary>The Network window: the page fBuildNetworkPage, scrolled when it does not fit, Done below - as the Gameplay window.</summary>
    private void fDrawNetworkDialog(float pfWidth)
    {
        Rect lODialog = fDialogOnScreen(pfWidth, fMaxWidth(800f, mOPassPages.InnerNeeded(mONetworkPage) + ScrollBarRoom), 150f, 280f, 54f);

        fDrawPageScrolled(lODialog, mONetworkPage, 54f);

        if (mOPassRows.Done(lODialog))
            meOpenDialog = DialogEnum.None;
    }
}
