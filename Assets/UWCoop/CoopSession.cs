using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UWDataImport.UWData;

namespace UWCoop
{
    /// <summary>
    /// CO-OP SPIKE (shared level): two copies of the game on one dungeon level, each drawing the other
    /// as a creature picture, with chat. Started by the command line only, so the unmodified game
    /// behaves exactly as before:
    ///
    ///   UR.exe -coop-host [port]            listen (default 7777)
    ///   UR.exe -coop-join host[:port]       connect
    ///   -coop-name NAME                     the name the other player sees
    ///   -coop-chatkey KEY                   key that opens the chat line (default Y), Enter sends, Esc cancels
    ///   -coop-nohud                         no status text in the corner
    ///
    /// Test helpers (they drive the game for runs nobody watches):
    ///   -coop-autostart                     leave the main menu with a ready-made character
    ///   -coop-say TEXT                      send one chat line once both players are in the dungeon
    ///   -coop-tele DX,DY                    teleport near the other player (tile offset), to separate the bodies
    ///   -coop-face                          turn to look at the other player (once they are a tile or more away)
    ///   -coop-shot PATH [-coop-shot-delay S]  write a screenshot of the GAME'S OWN picture (never the desktop)
    ///   -coop-quit SECONDS                  quit after that many seconds
    ///
    /// WHAT IS SHARED SO FAR: only where each player stands (the pose carries the level, so a player on
    /// another level is not drawn) and the chat. Creatures, doors and items are not synchronised yet.
    /// Everything else of the port is untouched; the one hook into it is UWTextEntryState (the chat line
    /// holds the keys while typing).
    /// </summary>
    public sealed class CoopSession : MonoBehaviour
    {
        private const float PoseSeconds = 1f / 15f;

        public static CoopSession Instance { get; private set; }

        /// <summary>The chat line is open: the port's key locks hold the game keys (UWTextEntryState).</summary>
        public static bool IsTypingChat => Instance != null && Instance.mbTyping;

        // ------------------------------------------------------------------ options

        private sealed class Options
        {
            public bool Host;
            public int Port = 7777;
            public string JoinHost;
            public string Name = Environment.UserName;
            public bool AutoStart;
            public string Say;
            public bool HasTele;
            public bool Face;
            public int TeleDx = 2, TeleDy;
            public string ShotPath;
            public float ShotDelay = 4f;
            public float QuitAfter;
            public bool NoHud;
            public Key ChatKey = Key.Y;

            public bool Requested => Host || JoinHost != null;

            public static Options Parse(string[] pyArgs)
            {
                Options lOOptions = new Options();

                if (fHas(pyArgs, "-coop-host"))
                {
                    lOOptions.Host = true;

                    if (int.TryParse(fValue(pyArgs, "-coop-host"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int liPort))
                        lOOptions.Port = liPort;
                }

                string lsJoin = fValue(pyArgs, "-coop-join");

                if (fHas(pyArgs, "-coop-join") && !string.IsNullOrEmpty(lsJoin))
                {
                    int liColon = lsJoin.LastIndexOf(':');

                    if (liColon > 0 && int.TryParse(lsJoin.Substring(liColon + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int liJoinPort))
                    {
                        lOOptions.Port = liJoinPort;
                        lsJoin = lsJoin.Substring(0, liColon);
                    }

                    lOOptions.JoinHost = lsJoin;
                }

                string lsName = fValue(pyArgs, "-coop-name");

                if (!string.IsNullOrEmpty(lsName))
                    lOOptions.Name = lsName;

                lOOptions.AutoStart = fHas(pyArgs, "-coop-autostart");
                lOOptions.Say = fValue(pyArgs, "-coop-say");
                lOOptions.NoHud = fHas(pyArgs, "-coop-nohud");
                lOOptions.Face = fHas(pyArgs, "-coop-face");
                lOOptions.ShotPath = fValue(pyArgs, "-coop-shot");

                if (float.TryParse(fValue(pyArgs, "-coop-shot-delay"), NumberStyles.Float, CultureInfo.InvariantCulture, out float lfDelay))
                    lOOptions.ShotDelay = lfDelay;

                if (float.TryParse(fValue(pyArgs, "-coop-quit"), NumberStyles.Float, CultureInfo.InvariantCulture, out float lfQuit))
                    lOOptions.QuitAfter = lfQuit;

                string lsTele = fValue(pyArgs, "-coop-tele");

                if (!string.IsNullOrEmpty(lsTele))
                {
                    string[] lsParts = lsTele.Split(',');

                    if (lsParts.Length == 2 && int.TryParse(lsParts[0], out int liDx) && int.TryParse(lsParts[1], out int liDy))
                    {
                        lOOptions.HasTele = true;
                        lOOptions.TeleDx = liDx;
                        lOOptions.TeleDy = liDy;
                    }
                }

                string lsKey = fValue(pyArgs, "-coop-chatkey");

                if (!string.IsNullOrEmpty(lsKey) && Enum.TryParse(lsKey, true, out Key leKey))
                    lOOptions.ChatKey = leKey;

                return lOOptions;
            }

            private static bool fHas(string[] pyArgs, string psName)
            {
                foreach (string lsArg in pyArgs)
                {
                    if (string.Equals(lsArg, psName, StringComparison.OrdinalIgnoreCase))
                        return true;
                }

                return false;
            }

            /// <summary>The token after the switch, or null; a following switch is no value.</summary>
            private static string fValue(string[] pyArgs, string psName)
            {
                for (int liAt = 0; liAt < pyArgs.Length - 1; liAt++)
                {
                    if (string.Equals(pyArgs[liAt], psName, StringComparison.OrdinalIgnoreCase))
                        return pyArgs[liAt + 1].StartsWith("-") ? null : pyArgs[liAt + 1];
                }

                return null;
            }
        }

        // ------------------------------------------------------------------ start

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (Instance != null)
                return;

            Options lOOptions = Options.Parse(Environment.GetCommandLineArgs());

            if (!lOOptions.Requested)
                return;

            GameObject lOHost = new GameObject("CoopSession");

            DontDestroyOnLoad(lOHost);
            lOHost.AddComponent<CoopSession>().mOOptions = lOOptions;
        }

        private Options mOOptions;
        private readonly CoopNet mONet = new CoopNet();

        private bool mbHelloOk;
        private string msPeerName = string.Empty;
        private bool mbHasRemote;
        private CoopProtocol.Pose mORemote;
        private float mfRemoteSince;
        private float mfRemoteLastRx;

        private CoopAvatar mOAvatar;
        private float mfNextAvatarTry;
        private int miAvatarLevel = -1;
        private int miAvatarBuiltLevel = -1;

        private float mfNextPose;
        private int miLastLocalLevel = -1;
        private Vector3 mOLocalFeet;
        private bool mbHasLocal;

        private readonly Queue<string> mOPendingChat = new Queue<string>();

        // typing
        private bool mbTyping;
        private string msTyped = string.Empty;
        private bool mbTextHooked;

        // test helpers
        private bool mbAutoStarted;
        private float mfNextAutoTry;
        private float mfNextSkip;
        private int miAutoTries;
        private bool mbSaid;
        private int miTeleStep = -1;
        private float mfTeleCheckAt;
        private Vector3 mOTeleFrom;
        private bool mbShotDone;
        private bool mbFaceDone;
        private float mfFaceAt;
        private Vector3 mOFacedRemote;
        private Vector3 mOLastRemoteFlat;
        private float mfRemoteStillSince;
        private float mfInGameSince = -1f;
        private float mfNextStatus;
        private string msHud = string.Empty;

        /// <summary>The test teleport's tries after the first, near to far: a clear view of the other player is
        /// the point, so short hops in every direction before long ones.</summary>
        private static readonly int[][] TeleFallbacks =
        {
            new[] { -2, 0 }, new[] { 0, 2 }, new[] { 0, -2 }, new[] { 3, 0 },
            new[] { -3, 0 }, new[] { 0, 3 }, new[] { 0, -3 }, new[] { 1, 1 },
            new[] { -1, -1 }, new[] { 4, 0 }, new[] { -4, 0 }, new[] { 0, 4 }, new[] { 0, -4 }
        };

        /// <summary>Whether nothing solid lies between this player's eye and the other player's body.</summary>
        private bool fHasLineOfSight(out string psBlocker)
        {
            psBlocker = string.Empty;

            Camera lOCamera = Camera.main;

            if (lOCamera == null || !mbHasRemote)
                return true;

            Vector3 lOTo = new Vector3(mORemote.X, mORemote.Y + UWWorldScale.EyeHeight * 0.6f, mORemote.Z);

            if (!Physics.Linecast(lOCamera.transform.position, lOTo, out RaycastHit lOHit, ~0, QueryTriggerInteraction.Ignore))
                return true;

            psBlocker = lOHit.collider != null ? lOHit.collider.name : "something";

            return false;
        }

        private void Awake()
        {
            Instance = this;
            Application.runInBackground = true;
        }

        private void Start()
        {
            mONet.Log = psLine => Debug.Log("[Coop] net: " + psLine);

            if (mOOptions.Host)
                mONet.StartHost(mOOptions.Port);
            else
                mONet.StartJoin(mOOptions.JoinHost, mOOptions.Port);

            Debug.Log("[Coop] started as " + (mOOptions.Host ? "host on port " + mOOptions.Port : "client of " + mOOptions.JoinHost + ":" + mOOptions.Port)
                + ", name '" + mOOptions.Name + "', protocol " + CoopProtocol.Version
                + (mOOptions.AutoStart ? ", autostart" : string.Empty));
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;

            if (mbTextHooked && Keyboard.current != null)
                Keyboard.current.onTextInput -= fOnText;

            mONet.Stop();
        }

        private void OnApplicationQuit()
        {
            mONet.Send(CoopProtocol.EncodeBye());
            mONet.Stop();
        }

        // ------------------------------------------------------------------ the frame

        private void Update()
        {
            if (!mbTextHooked && Keyboard.current != null)
            {
                Keyboard.current.onTextInput += fOnText;
                mbTextHooked = true;
            }

            fPump();

            // A player who is in a menu, a loading screen or the intro sends no poses: after a quiet
            // second and a half they are not standing anywhere, and their old spot must not stay drawn.
            if (mbHasRemote && Time.unscaledTime - mfRemoteLastRx > 1.5f)
            {
                mbHasRemote = false;
                Debug.Log("[Coop] " + msPeerName + " is not in the dungeon (no pose for 1.5 s)");

                if (mOAvatar != null)
                    mOAvatar.Hide();
            }

            bool lbInGame = fInGame(out UWLevelLoader lOLoader);

            fAutoStart(lbInGame);

            if (lbInGame)
            {
                if (mfInGameSince < 0f)
                {
                    mfInGameSince = Time.unscaledTime;
                    Debug.Log("[Coop] in the dungeon: level index " + lOLoader.CurrentLevelIndex);
                }

                fDrainPendingChat();
                fSendPose(lOLoader);
                fUpdateAvatar(lOLoader);
                fTestActions(lOLoader);
            }
            else
            {
                mfInGameSince = -1f;
                mbHasLocal = false;

                if (mOAvatar != null)
                    mOAvatar.Hide();
            }

            fChatInput(lbInGame);
            fStatus(lbInGame);
            fHudText();

            if (mOOptions.QuitAfter > 0f && Time.realtimeSinceStartup > mOOptions.QuitAfter)
            {
                Debug.Log("[Coop] -coop-quit reached, quitting");
                Application.Quit();
            }
        }

        private static bool fInGame(out UWLevelLoader pOLoader)
        {
            pOLoader = UWScene.LevelLoader;

            // The world is already built behind the logos and the main menu, so "a level is loaded" is not
            // enough: no intro or logo playing, no menu, no character creation. (IsStartingNewGame stays
            // set after the scene restart on purpose - the game keeps it until the next menu - so it
            // cannot be asked here.)
            UWIntroPlayer lOIntro = UWScene.IntroPlayer;

            return pOLoader != null && pOLoader.CurrentLevel != null && UWScene.Character != null && UWScene.Player != null
                && !UWMainMenu.IsOpen && !UWCharacterCreationScreen.IsAnyOpen && !(lOIntro != null && lOIntro.IsPlaying);
        }

        // ------------------------------------------------------------------ network messages

        private void fPump()
        {
            while (mONet.TryRead(out byte[] lyMessage))
            {
                switch (CoopProtocol.TypeOf(lyMessage))
                {
                    case CoopProtocol.Msg.LocalConnected:
                        mbHelloOk = false;
                        mONet.Send(CoopProtocol.EncodeHello(mOOptions.Name));
                        Debug.Log("[Coop] connection up, hello sent");
                        break;

                    case CoopProtocol.Msg.LocalDisconnected:
                        Debug.Log("[Coop] connection down" + (msPeerName.Length > 0 ? " (" + msPeerName + " left)" : string.Empty));
                        mbHelloOk = false;
                        mbHasRemote = false;
                        msPeerName = string.Empty;

                        if (mOAvatar != null)
                            mOAvatar.Hide();

                        break;

                    case CoopProtocol.Msg.Hello:
                        if (CoopProtocol.TryDecodeHello(lyMessage, out CoopProtocol.Hello lOHello))
                        {
                            if (lOHello.Version != CoopProtocol.Version)
                            {
                                Debug.LogWarning("[Coop] the other side speaks protocol " + lOHello.Version + ", this is " + CoopProtocol.Version + " - ignoring it");
                                break;
                            }

                            mbHelloOk = true;
                            msPeerName = lOHello.Name;
                            Debug.Log("[Coop] player joined: '" + msPeerName + "' (protocol " + lOHello.Version + ")");
                            fQueueChat("* " + msPeerName + " joined.");
                        }

                        break;

                    case CoopProtocol.Msg.Pose:
                        if (mbHelloOk && CoopProtocol.TryDecodePose(lyMessage, out CoopProtocol.Pose lOPose))
                        {
                            if (!mbHasRemote)
                                mfRemoteSince = Time.unscaledTime;

                            mORemote = lOPose;
                            mbHasRemote = true;
                            mfRemoteLastRx = Time.unscaledTime;
                        }

                        break;

                    case CoopProtocol.Msg.Chat:
                        if (mbHelloOk && CoopProtocol.TryDecodeChat(lyMessage, out string lsText))
                        {
                            Debug.Log("[Coop] chat from " + msPeerName + ": " + lsText);
                            fQueueChat(msPeerName + ": " + lsText);
                        }

                        break;

                    case CoopProtocol.Msg.Bye:
                        Debug.Log("[Coop] the other player said bye");
                        break;
                }
            }
        }

        private void fQueueChat(string psLine)
        {
            mOPendingChat.Enqueue(psLine);
        }

        /// <summary>Chat lines go into the game's own message scroll once there is a character to hold it.</summary>
        private void fDrainPendingChat()
        {
            UWCharacter lOCharacter = UWScene.Character;

            while (mOPendingChat.Count > 0 && lOCharacter != null)
                lOCharacter.AddMessage(mOPendingChat.Dequeue());
        }

        // ------------------------------------------------------------------ poses and the avatar

        private bool fReadLocal(UWLevelLoader pOLoader, out CoopProtocol.Pose pOPose)
        {
            pOPose = default;

            Camera lOCamera = Camera.main;
            Transform lOView = lOCamera != null ? lOCamera.transform : (UWScene.Character != null ? UWScene.Character.transform : null);

            if (lOView == null)
                return false;

            Vector3 lOFeet = UWPlayerThrow.GetFeet(lOView);

            pOPose.Level = (byte)Mathf.Clamp(pOLoader.CurrentLevelIndex, 0, 255);
            pOPose.X = lOFeet.x;
            pOPose.Y = lOFeet.y;
            pOPose.Z = lOFeet.z;
            pOPose.Yaw = lOView.eulerAngles.y;
            pOPose.Millis = (uint)(Time.realtimeSinceStartup * 1000f);

            mOLocalFeet = lOFeet;
            mbHasLocal = true;

            return true;
        }

        private void fSendPose(UWLevelLoader pOLoader)
        {
            if (!fReadLocal(pOLoader, out CoopProtocol.Pose lOPose))
                return;

            // Not in the first moments after the dungeon appears: the world stands behind the logos and the
            // menus too, and for a few frames the game cannot tell yet.
            if (!mbHelloOk || Time.unscaledTime < mfNextPose || Time.unscaledTime - mfInGameSince < 1.5f)
                return;

            mfNextPose = Time.unscaledTime + PoseSeconds;
            mONet.Send(CoopProtocol.EncodePose(lOPose));
        }

        private void fUpdateAvatar(UWLevelLoader pOLoader)
        {
            if (!mbHasRemote || !mbHelloOk)
            {
                if (mOAvatar != null)
                    mOAvatar.Hide();

                return;
            }

            // A new level is a new build of the world with a new material swap: the picture is made again.
            if (mOAvatar != null && miAvatarBuiltLevel != pOLoader.CurrentLevelIndex)
            {
                Destroy(mOAvatar.gameObject);
                mOAvatar = null;
            }

            if (mOAvatar == null)
            {
                if (Time.unscaledTime < mfNextAvatarTry)
                    return;

                mfNextAvatarTry = Time.unscaledTime + 3f;
                mOAvatar = CoopAvatar.Create(pOLoader, out string lsProblem);

                if (mOAvatar == null)
                {
                    Debug.LogWarning("[Coop] cannot draw the other player yet: " + lsProblem);

                    return;
                }

                miAvatarBuiltLevel = pOLoader.CurrentLevelIndex;
                Debug.Log("[Coop] the other player is drawn as " + mOAvatar.ObjectName + " (object 0x" + mOAvatar.ObjectId.ToString("X2")
                    + "), picture " + (mOAvatar.HasPicture ? "built" : "MISSING"));
            }

            bool lbSameLevel = mORemote.Level == pOLoader.CurrentLevelIndex;
            bool lbSnap = miAvatarLevel != mORemote.Level;

            miAvatarLevel = mORemote.Level;
            mOAvatar.Place(new Vector3(mORemote.X, mORemote.Y, mORemote.Z), lbSameLevel, lbSnap);
        }

        // ------------------------------------------------------------------ chat input

        private void fOnText(char pcChar)
        {
            if (!mbTyping || pcChar < 32 || pcChar == 127)
                return;

            if (msTyped.Length < 120)
                msTyped += pcChar;
        }

        private void fChatInput(bool pbInGame)
        {
            Keyboard lOKeyboard = Keyboard.current;

            if (lOKeyboard == null)
                return;

            if (!mbTyping)
            {
                if (pbInGame && mbHelloOk && !UWControls.IsTextEntryActive && lOKeyboard[mOOptions.ChatKey].wasPressedThisFrame)
                {
                    mbTyping = true;
                    msTyped = string.Empty;
                }

                return;
            }

            if (lOKeyboard.escapeKey.wasPressedThisFrame || !pbInGame)
            {
                mbTyping = false;

                return;
            }

            if (lOKeyboard.backspaceKey.wasPressedThisFrame && msTyped.Length > 0)
                msTyped = msTyped.Substring(0, msTyped.Length - 1);

            if (lOKeyboard.enterKey.wasPressedThisFrame || lOKeyboard.numpadEnterKey.wasPressedThisFrame)
            {
                string lsLine = msTyped.Trim();

                mbTyping = false;
                msTyped = string.Empty;

                if (lsLine.Length > 0)
                    fSay(lsLine);
            }
        }

        private void fSay(string psText)
        {
            if (!mONet.Send(CoopProtocol.EncodeChat(psText)))
            {
                fQueueChat("* not connected - nobody heard that.");

                return;
            }

            Debug.Log("[Coop] chat sent: " + psText);
            fQueueChat(mOOptions.Name + ": " + psText);
        }

        // ------------------------------------------------------------------ test helpers

        /// <summary>
        /// Starts a new game from the main menu with the first answer to every question of the
        /// character creation (the screen's own generator, driven through its own private steps, so the
        /// scene restart and the new-game flags are the game's). Reflection, because the screen has no
        /// public way in - this and the avatar's materials are the only such reaches.
        /// </summary>
        private void fAutoStart(bool pbInGame)
        {
            if (!mOOptions.AutoStart || mbAutoStarted || pbInGame)
                return;

            // The logos and the title play first; Escape would end them, the player's own step for that is private.
            UWIntroPlayer lOIntro = UWScene.IntroPlayer;

            if (lOIntro != null && lOIntro.IsPlaying)
            {
                if (Time.unscaledTime >= mfNextSkip)
                {
                    mfNextSkip = Time.unscaledTime + 1f;

                    MethodInfo lOFinish = typeof(UWIntroPlayer).GetMethod("fFinish", BindingFlags.Instance | BindingFlags.NonPublic);

                    if (lOFinish != null)
                    {
                        Debug.Log("[Coop] autostart: skipping the intro");
                        lOFinish.Invoke(lOIntro, null);
                    }
                }

                return;
            }

            if (!UWMainMenu.IsOpen || Time.unscaledTime < mfNextAutoTry)
                return;

            mfNextAutoTry = Time.unscaledTime + 1.5f;

            try
            {
                UWCharacterCreationScreen lOScreen = FindFirstObjectByType<UWCharacterCreationScreen>(FindObjectsInactive.Include);

                if (lOScreen == null)
                    return;

                BindingFlags leFlags = BindingFlags.Instance | BindingFlags.NonPublic;
                UWCharacterGeneration lOGeneration = typeof(UWCharacterCreationScreen).GetField("mOGeneration", leFlags)?.GetValue(lOScreen) as UWCharacterGeneration;
                MethodInfo lOChoose = typeof(UWCharacterCreationScreen).GetMethod("fChoose", leFlags);

                if (lOGeneration == null || !lOGeneration.IsLoaded || lOChoose == null)
                    return;

                if (++miAutoTries == 1)
                    Debug.Log("[Coop] autostart: creating a character");

                lOScreen.Show();

                for (int liGuard = 0; liGuard < 80 && lOGeneration.CurrentStage != UWCharacterGeneration.Stage.Done; liGuard++)
                {
                    UWCharacterGeneration.Stage leStage = lOGeneration.CurrentStage;

                    if (leStage == UWCharacterGeneration.Stage.Name)
                    {
                        lOGeneration.SetName(mOOptions.Name);

                        if (lOGeneration.CurrentStage == UWCharacterGeneration.Stage.Name)
                            break;

                        continue;
                    }

                    lOChoose.Invoke(lOScreen, new object[] { 0 });

                    if (leStage == UWCharacterGeneration.Stage.Confirm)
                    {
                        mbAutoStarted = true;
                        Debug.Log("[Coop] autostart: character confirmed, the game restarts the scene");

                        return;
                    }
                }
            }
            catch (Exception lOError)
            {
                Debug.LogWarning("[Coop] autostart failed: " + lOError.GetType().Name + ": " + lOError.Message);
            }
        }

        private void fTestActions(UWLevelLoader pOLoader)
        {
            // One chat line, a moment after both are in.
            if (!string.IsNullOrEmpty(mOOptions.Say) && !mbSaid && mbHelloOk && mbHasRemote && Time.unscaledTime - mfInGameSince > 2f)
            {
                mbSaid = true;
                fSay(mOOptions.Say);
            }

            // Stand somewhere else than the other player, so the bodies are told apart.
            if (mOOptions.HasTele && mbHelloOk && mbHasRemote && miTeleStep < TeleFallbacks.Length
                && mORemote.Level == pOLoader.CurrentLevelIndex && Time.unscaledTime - mfInGameSince > 3f)
            {
                if (miTeleStep >= 0 && Time.unscaledTime < mfTeleCheckAt)
                    return;

                if (miTeleStep >= 0)
                {
                    float lfMoved = Vector2.Distance(new Vector2(mOLocalFeet.x, mOLocalFeet.z), new Vector2(mOTeleFrom.x, mOTeleFrom.z));

                    // Moved, and the two can see each other (a wall between them would hide the picture) -
                    // or this was the last try.
                    if (lfMoved > UWWorldScale.TileSize)
                    {
                        bool lbSight = fHasLineOfSight(out string lsBlocker);

                        Debug.Log("[Coop] teleport: moved " + (lfMoved / UWWorldScale.TileSize).ToString("F1") + " tiles, "
                            + (lbSight ? "clear line to the other player" : "blocked by " + lsBlocker));

                        if (lbSight || miTeleStep >= TeleFallbacks.Length)
                        {
                            Debug.Log("[Coop] teleport done");
                            miTeleStep = TeleFallbacks.Length;

                            return;
                        }
                    }
                }

                int liDx = miTeleStep < 0 ? mOOptions.TeleDx : TeleFallbacks[miTeleStep][0];
                int liDy = miTeleStep < 0 ? mOOptions.TeleDy : TeleFallbacks[miTeleStep][1];

                miTeleStep++;
                mOTeleFrom = mOLocalFeet;
                mfTeleCheckAt = Time.unscaledTime + 1.5f;

                // The game's own world-to-tile (the world is not laid out from zero).
                UWTilePos lORemoteTile = UWTileQueries.WorldToTile(mORemote.X, mORemote.Z);
                int liTileX = lORemoteTile.X + liDx;
                int liTileY = lORemoteTile.Y + liDy;

                Debug.Log("[Coop] teleport try " + miTeleStep + ": tile (" + liTileX + "," + liTileY + ")");
                pOLoader.TeleportTo(pOLoader.CurrentLevelIndex, liTileX, liTileY);
            }

            // Look at the other player (the view yaw lives in the motion state, not only in the transform) -
            // once they have stood still for two seconds, and again if they move off afterwards.
            Vector3 lORemoteFlat = new Vector3(mORemote.X, 0f, mORemote.Z);

            if (Vector3.Distance(lORemoteFlat, mOLastRemoteFlat) > 1f)
            {
                mOLastRemoteFlat = lORemoteFlat;
                mfRemoteStillSince = Time.unscaledTime;
            }

            if (mOOptions.Face && mbHelloOk && mbHasRemote && mbHasLocal && mORemote.Level == pOLoader.CurrentLevelIndex
                && Time.unscaledTime - mfInGameSince > 3f && (!mOOptions.HasTele || miTeleStep >= TeleFallbacks.Length)
                && Time.unscaledTime - mfRemoteStillSince > 2f && (!mbFaceDone || Vector3.Distance(lORemoteFlat, mOFacedRemote) > 8f))
            {
                Vector3 lOAway = new Vector3(mORemote.X - mOLocalFeet.x, 0f, mORemote.Z - mOLocalFeet.z);

                if (lOAway.magnitude > UWWorldScale.TileSize)
                {
                    float lfYaw = Mathf.Atan2(lOAway.x, lOAway.z) * Mathf.Rad2Deg;

                    // Turn the TRANSFORM only: the movement code takes every step's change of the transform's yaw
                    // against the yaw it wrote last and adds that to the motion state (UWPlayerMovement, "liLookDelta"),
                    // exactly as it does for the mouse. Setting the motion's yaw as well turns twice (first try:
                    // +90 and -90 both ended facing south).
                    if (UWScene.Player != null)
                    {
                        UWScene.Player.transform.eulerAngles = new Vector3(0f, lfYaw, 0f);
                        mbFaceDone = true;
                        mOFacedRemote = lORemoteFlat;
                        mfFaceAt = Time.unscaledTime;
                        Debug.Log("[Coop] facing the other player: yaw " + lfYaw.ToString("F0") + ", " + (lOAway.magnitude / UWWorldScale.TileSize).ToString("F1") + " tiles away");
                    }
                }
            }

            // The game's own picture of what this player sees.
            if (!string.IsNullOrEmpty(mOOptions.ShotPath) && !mbShotDone && mbHelloOk && mbHasRemote
                && Time.unscaledTime - mfRemoteSince > mOOptions.ShotDelay && (!mOOptions.HasTele || miTeleStep >= TeleFallbacks.Length)
                && (!mOOptions.Face || (mbFaceDone && Time.unscaledTime - mfFaceAt > 2f && Vector3.Distance(lORemoteFlat, mOFacedRemote) < 8f)))
            {
                mbShotDone = true;

                if (mOAvatar != null)
                    Debug.Log("[Coop] avatar before the shot: " + mOAvatar.Describe());

                try
                {
                    string lsDirectory = System.IO.Path.GetDirectoryName(mOOptions.ShotPath);

                    if (!string.IsNullOrEmpty(lsDirectory))
                        System.IO.Directory.CreateDirectory(lsDirectory);

                    ScreenCapture.CaptureScreenshot(mOOptions.ShotPath);
                    Debug.Log("[Coop] screenshot requested: " + mOOptions.ShotPath + " (avatar shown=" + (mOAvatar != null && mOAvatar.IsShown)
                        + ", drawn=" + (mOAvatar != null && mOAvatar.IsDrawn) + ")");
                }
                catch (Exception lOError)
                {
                    Debug.LogWarning("[Coop] screenshot failed: " + lOError.Message);
                }
            }
        }

        // ------------------------------------------------------------------ status

        private void fStatus(bool pbInGame)
        {
            if (Time.unscaledTime < mfNextStatus)
                return;

            mfNextStatus = Time.unscaledTime + 3f;

            string lsLocal = mbHasLocal ? "(" + mOLocalFeet.x.ToString("F0") + "," + mOLocalFeet.z.ToString("F0") + ")" : "-";
            string lsRemote = mbHasRemote ? "(" + mORemote.X.ToString("F0") + "," + mORemote.Z.ToString("F0") + ") level " + mORemote.Level : "-";

            Debug.Log("[Coop] status: net=" + mONet.State + " hello=" + mbHelloOk + " inGame=" + pbInGame
                + " local=" + lsLocal + " remote=" + lsRemote
                + " avatar=" + (mOAvatar == null ? "none" : "shown:" + mOAvatar.IsShown + " drawn:" + mOAvatar.IsDrawn)
                + " rx=" + mONet.BytesReceived + "B tx=" + mONet.BytesSent + "B");
        }

        private void fHudText()
        {
            switch (mONet.State)
            {
                case CoopNet.StateEnum.Listening:
                    msHud = "CO-OP host: waiting for a player on port " + mOOptions.Port;
                    break;

                case CoopNet.StateEnum.Connecting:
                    msHud = "CO-OP: looking for the host at " + mOOptions.JoinHost + ":" + mOOptions.Port;
                    break;

                case CoopNet.StateEnum.Connected:
                    msHud = mbHelloOk
                        ? "CO-OP with " + msPeerName + (mbHasRemote ? " (level " + (mORemote.Level + 1) + ")" : string.Empty) + " - " + mOOptions.ChatKey + " to chat"
                        : "CO-OP: connected, greeting...";
                    break;

                default:
                    msHud = "CO-OP: offline";
                    break;
            }
        }

        private void OnGUI()
        {
            if (mOOptions == null || mOOptions.NoHud)
                return;

            GUIStyle lOStyle = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold };
            Rect lORect = new Rect(8f, 6f, 700f, 24f);

            lOStyle.normal.textColor = Color.black;
            GUI.Label(new Rect(lORect.x + 1f, lORect.y + 1f, lORect.width, lORect.height), msHud, lOStyle);
            lOStyle.normal.textColor = new Color(1f, 0.9f, 0.5f);
            GUI.Label(lORect, msHud, lOStyle);

            if (mbTyping)
            {
                Rect lOLine = new Rect(8f, Screen.height - 34f, Screen.width - 16f, 26f);
                string lsText = "Say: " + msTyped + (Mathf.FloorToInt(Time.unscaledTime * 2f) % 2 == 0 ? "_" : " ");

                lOStyle.normal.textColor = Color.black;
                GUI.Label(new Rect(lOLine.x + 1f, lOLine.y + 1f, lOLine.width, lOLine.height), lsText, lOStyle);
                lOStyle.normal.textColor = Color.white;
                GUI.Label(lOLine, lsText, lOStyle);
            }
        }
    }
}
