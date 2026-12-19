using System;
using System.Collections.Generic;
using System.IO;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using UnityEngine;
using UnityEngine.InputSystem;
using UWDataImport.UWData;

namespace UWCoop
{
    // THE NETWORK WINDOW'S FACTS (per user 2026-12-19: "the constant drawn text over the game screen showing the connected server is
    // hindering gameplay ... add a Network menu to the escape menu so we can tuck all that information away from the player until
    // they want to see it"). The text the co-op drew over the view all the time - what the link is doing, the other player, the
    // keys - lives in a window of the port's menu bar now (UWSetupMenu.Network.cs: the bar shows over the modern game menu and the
    // classic options panel, in both games, so Escape and then Network is the way to it), together with more: the addresses to give,
    // where the other player is, the traffic, the build. The window's one switch, "Network text in the view", puts the old lines back
    // over the view (off by default; network-text.json in the user folder). With it off the link's changes are told in the message
    // scroll instead (CoopSession.fLinkNotes).
    public static class CoopNetworkInfo
    {
        private const string FileName = "network-text.json";

        [Serializable]
        private class Stored
        {
            public bool InView;
        }

        private static Stored msStored;

        // The window and its bar item are for co-op launches.
        public static bool Available => CoopSession.Instance != null;

        // The status lines over the view, all the time (off by default).
        public static bool InView
        {
            get => fGet().InView;
            set
            {
                if (value == fGet().InView)
                    return;

                fGet().InView = value;
                fSave();
                Debug.Log("[Coop] network text in the view " + (value ? "on" : "off"));
            }
        }

        // ------------------------------------------------------------------ the lines of the window

        public static string State()
        {
            CoopSession lOSession = CoopSession.Instance;

            if (lOSession == null)
                return "Co-op: offline";

            switch (lOSession.Net.State)
            {
                case CoopNet.StateEnum.Listening:
                    return "Hosting: waiting for a player";

                case CoopNet.StateEnum.Connecting:
                    return "Joining: looking for the host";

                case CoopNet.StateEnum.Connected:
                    if (!lOSession.HelloOk)
                        return "Connected, greeting...";

                    if (!lOSession.SameGame)
                        return lOSession.PeerName + " is not in this game (both must play the same one)";

                    if (!lOSession.IsHost && lOSession.InGame && !lOSession.Join.InWorld)
                        return "Together with " + lOSession.PeerName + ", joining their world...";

                    return "Together with " + lOSession.PeerName;

                default:
                    return "Co-op: offline";
            }
        }

        public static string You()
        {
            CoopSession lOSession = CoopSession.Instance;

            return lOSession == null ? string.Empty : "You: " + lOSession.Options.Name + (lOSession.IsHost ? ", the host" : ", joined the host's game");
        }

        public static string Where()
        {
            CoopSession lOSession = CoopSession.Instance;

            if (lOSession == null)
                return string.Empty;

            return lOSession.IsHost
                ? "Listening on port " + lOSession.Options.Port
                : "Host's address: " + lOSession.Options.JoinHost + ", port " + lOSession.Options.Port;
        }

        public static bool IsHost => CoopSession.Instance != null && CoopSession.Instance.IsHost;

        // What the other player types in the launcher's Join: this PC's addresses on the networks it is on.
        public static string Addresses()
        {
            CoopSession lOSession = CoopSession.Instance;
            List<string> lsAddresses = fAddresses();

            if (lOSession == null)
                return string.Empty;

            return lsAddresses.Count == 0
                ? "Others join at: this PC's address (run ipconfig), port " + lOSession.Options.Port
                : "Others join at: " + string.Join(" or ", lsAddresses) + ", port " + lOSession.Options.Port;
        }

        public static string Game()
        {
            CoopSession lOSession = CoopSession.Instance;
            string lsGame = fGameName(CoopGame.Chosen);

            if (lOSession == null || !lOSession.HelloOk)
                return "Playing: " + lsGame;

            return lOSession.SameGame
                ? "Playing: " + lsGame + ", as " + lOSession.PeerName + " does"
                : "Playing: " + lsGame + "; " + lOSession.PeerName + " plays " + fGameName(lOSession.PeerGame);
        }

        public static string Other()
        {
            CoopSession lOSession = CoopSession.Instance;

            if (lOSession == null || !lOSession.HelloOk)
                return "The other player: nobody yet";

            string lsName = lOSession.PeerName;

            if (!lOSession.SameGame)
                return "The other player: " + lsName;

            if (!lOSession.HasRemote || !lOSession.PartnerInWorld)
                return "The other player: " + lsName + ", not in the dungeon yet";

            CoopProtocol.Pose lOPose = lOSession.Remote;
            bool lbSame = lOSession.Loader != null && lOPose.Level == lOSession.Loader.CurrentLevelIndex;

            return "The other player: " + lsName + ", " + (lbSame ? "on your level" : "on level " + (lOPose.Level + 1)) + ", health " + lOPose.HitPoints + "/"
                + lOPose.MaxHitPoints + (lOPose.Downed ? ", down" : string.Empty);
        }

        public static string Traffic()
        {
            CoopSession lOSession = CoopSession.Instance;

            return lOSession == null ? string.Empty : "Sent " + fKilobytes(lOSession.Net.BytesSent) + ", received " + fKilobytes(lOSession.Net.BytesReceived);
        }

        public static string Build()
        {
            return CoopTitle.Short + " v" + CoopTitle.Version + ", protocol " + CoopProtocol.Version + " (both players need the same build)";
        }

        public static string Voice()
        {
            CoopSession lOSession = CoopSession.Instance;

            return lOSession == null || lOSession.Voice == null ? string.Empty : lOSession.Voice.Describe();
        }

        public static string KeysOne()
        {
            CoopSession lOSession = CoopSession.Instance;

            return lOSession == null ? string.Empty : KeyName(lOSession.Options.ChatKey) + " chat     " + KeyName(lOSession.Options.LookKey) + " looks     "
                + KeyName(lOSession.Options.CallKey) + " call out";
        }

        public static string KeysTwo()
        {
            CoopSession lOSession = CoopSession.Instance;

            return lOSession == null ? string.Empty : KeyName(lOSession.Options.VanityKey) + " camera on yourself     " + KeyName(lOSession.Options.InspectKey)
                + " the other player's gear     " + KeyName(lOSession.Options.ReviveKey) + " hold: revive";
        }

        public static string Commands()
        {
            return "In the chat line: /goto  /bring  /inspect  /mic  /mute  /unmute  /volume 0-100  /music psx|pc";
        }

        // ------------------------------------------------------------------ helpers

        private static string fGameName(string psGame)
        {
            return psGame == "uw2" ? "Ultima Underworld II" : psGame == "uw1" ? "Ultima Underworld" : "not chosen yet";
        }

        private static string fKilobytes(long plBytes)
        {
            return plBytes < 10240 ? plBytes + " bytes" : (plBytes / 1024) + " KB";
        }

        // The keys as they are written on a keyboard.
        public static string KeyName(Key peKey)
        {
            switch (peKey)
            {
                case Key.Period: return ".";
                case Key.Comma: return ",";
                case Key.Backslash: return "\\";
                case Key.Slash: return "/";
                case Key.Semicolon: return ";";
                case Key.Quote: return "'";
                case Key.Minus: return "-";
                case Key.Equals: return "=";
                case Key.Backquote: return "`";
                default: return peKey.ToString();
            }
        }

        private static List<string> msAddresses;
        private static float mfAddressesAt = -100f;

        // This PC's addresses on the networks it is on (home network, a VPN-style network), read again every ten seconds.
        private static List<string> fAddresses()
        {
            if (msAddresses != null && Time.unscaledTime - mfAddressesAt < 10f)
                return msAddresses;

            List<string> lsFound = new List<string>();

            try
            {
                foreach (NetworkInterface lOInterface in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (lOInterface.OperationalStatus != OperationalStatus.Up || lOInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                        continue;

                    foreach (UnicastIPAddressInformation lOAddress in lOInterface.GetIPProperties().UnicastAddresses)
                    {
                        if (lOAddress.Address.AddressFamily != AddressFamily.InterNetwork)
                            continue;

                        string lsAddress = lOAddress.Address.ToString();

                        // Not the self-assigned ones a PC takes when no network answers.
                        if (!lsAddress.StartsWith("169.254.") && !lsFound.Contains(lsAddress))
                            lsFound.Add(lsAddress);
                    }
                }
            }
            catch (Exception lOError)
            {
                Debug.LogWarning("[Coop] this PC's addresses could not be read: " + lOError.Message);
            }

            msAddresses = lsFound;
            mfAddressesAt = Time.unscaledTime;

            return msAddresses;
        }

        private static Stored fGet()
        {
            if (msStored != null)
                return msStored;

            msStored = new Stored();

            try
            {
                string lsPath = UWUserFolder.Combine(FileName);

                if (File.Exists(lsPath))
                    JsonUtility.FromJsonOverwrite(File.ReadAllText(lsPath), msStored);
            }
            catch (Exception lOError)
            {
                Debug.LogWarning("[Coop] " + FileName + " could not be read, left off: " + lOError.Message);
            }

            return msStored;
        }

        private static void fSave()
        {
            try
            {
                File.WriteAllText(UWUserFolder.Combine(FileName), JsonUtility.ToJson(msStored, true));
            }
            catch (Exception lOError)
            {
                Debug.LogWarning("[Coop] " + FileName + " could not be written: " + lOError.Message);
            }
        }
    }
}
