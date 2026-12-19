using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UWDataImport.UWData;

namespace UWCoop
{
    // The running co-op session: link, poses, the other player's picture, chat, creature sync.
    // Starts only from the command line (CoopOptions). Test driving lives in CoopTest.
    public sealed class CoopSession : MonoBehaviour
    {
        private const float PoseSeconds = 1f / 15f;
        private const float CreatureSeconds = 0.1f;
        private const float WorldSeconds = 0.2f;
        private const float CheckSeconds = 1f;
        private const float RemoteQuietSeconds = 1.5f;
        private const float InGameSettleSeconds = 1.5f;

        public static CoopSession Instance { get; private set; }

        // The chat line has the keys: while it is open, and to the end of the frame that closed it (its Enter or Escape
        // must not also answer a question or open the game menu).
        public static bool IsTypingChat => Instance != null && (Instance.mbTyping || Instance.miChatClosedFrame == Time.frameCount);

        // Two players are in one world: reading the map must not stop it for the other (UWHudMap).
        public static bool WorldRunsOn => Instance != null && Instance.HelloOk && Instance.PartnerInWorld && Instance.Join.InWorld;

        // Client with a host's creature feed for this level: UWCritterDriver runs no brains.
        public static bool CreaturesArePuppets => Instance != null && Instance.mbPuppets;

        public CoopOptions Options { get; private set; }

        public CoopNet Net { get; } = new CoopNet();

        public CoopCreatures Creatures { get; } = new CoopCreatures();

        public CoopWorld World { get; } = new CoopWorld();

        public CoopDoors Doors { get; } = new CoopDoors();

        public CoopLevels Levels { get; } = new CoopLevels();

        // A change of level the player makes on purpose is held until the other player agrees (per user 2026-12-19).
        public CoopLevelGate LevelGate { get; } = new CoopLevelGate();

        public CoopDowned Down { get; } = new CoopDowned();

        public CoopJoin Join { get; } = new CoopJoin();

        public CoopNotes Notes { get; } = new CoopNotes();

        public CoopFlights Flights { get; } = new CoopFlights();

        // The other player's carried light, where they stand (the world is lit by it for this player too).
        public CoopRemoteLight RemoteLight { get; } = new CoopRemoteLight();

        public CoopState State { get; } = new CoopState();

        public CoopTalk Talk { get; } = new CoopTalk();

        public CoopRest Rest { get; } = new CoopRest();

        public CoopCall Call { get; } = new CoopCall();

        public CoopBring Bring { get; } = new CoopBring();
        public CoopInspect Inspect { get; } = new CoopInspect();

        public CoopSave Save { get; } = new CoopSave();

        public CoopSolid Solid { get; } = new CoopSolid();

        public CoopFollow Follow { get; } = new CoopFollow();

        public CoopWipe Wipe { get; } = new CoopWipe();

        public CoopRules Rules { get; } = new CoopRules();

        public CoopHealOther HealOther { get; } = new CoopHealOther();

        // A line for the message scroll, written once there is a character to read it.
        public void Tell(string psLine)
        {
            mOPendingChat.Enqueue(psLine);
        }

        // A question of the co-op's is on screen (party rest, a call to the other player's side, the co-op save, the other
        // player's wish to go to another level).
        public bool QuestionOpen => Rest.QuestionOpen || Bring.QuestionOpen || Save.QuestionOpen || Wipe.QuestionOpen || LevelGate.QuestionOpen || Inspect.IsOpen;

        // The other player is in the dungeon and playing in the host's world (this machine's own side: Join.InWorld).
        public bool PartnerInWorld => HasRemote && Remote.InWorld && !mbAwaitRejoin;

        public int StrikesSent { get; set; }

        public int StrikesTaken { get; private set; }

        public int LaunchesSent { get; set; }

        public int LaunchesTaken { get; private set; }

        public int DamageRedirected { get; private set; }

        public int DamageReceived { get; private set; }

        public int RewardsTaken { get; private set; }

        // How often the other player was put in jail (second game), for the tests.
        public int Jailings { get; private set; }

        public bool IsHost => Options.Host;

        public bool HelloOk { get; private set; }

        public string PeerName { get; private set; } = string.Empty;

        public bool HasRemote { get; private set; }

        public CoopProtocol.Pose Remote { get; private set; }

        public float RemoteSince { get; private set; }

        public bool HasLocal { get; private set; }

        public Vector3 LocalFeet { get; private set; }

        public bool InGame { get; private set; }

        public bool IsTyping => mbTyping;

        public UWLevelLoader Loader { get; private set; }

        public float InGameSince { get; private set; } = -1f;

        public CoopAvatar Avatar { get; private set; }

        // The proximity voice chat (created in Start; it does nothing until asked for or a voice arrives).
        public CoopVoice Voice { get; private set; }

        // A line in the chat window that no player said.
        public void Notice(string psText)
        {
            mOPendingChat.Enqueue("* " + psText);
        }

        // How this player wants the other to see them (kept per character, CoopLook), and how the other wants to be
        // seen (their Look message; null until one came: the usual figure).
        public CoopLook LocalLook { get; private set; } = new CoopLook();

        public CoopLook RemoteLook { get; private set; }

        public CoopLookScreen LookScreen => mOLookScreen;

        private readonly CoopLookScreen mOLookScreen = new CoopLookScreen();
        private string msLookCharacter;
        private bool mbLookSent;
        private static readonly CoopLook msUsualLook = new CoopLook();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (Instance != null)
                return;

            CoopOptions lOOptions = CoopOptions.Parse(Environment.GetCommandLineArgs());

            if (!lOOptions.Requested)
                return;

            // The character creation's race question, and the other game's faces where both games draw the player's own
            // (their conversations).
            CoopMountainFolk.Install();
            UWCharacterGeneration.CoopPageBack = true; // the creation's Back and Escape: one page back (CoopCreationPortrait.ShowBack)
            UWConversationScreenUw2.CoopForeignPortrait = fForeignPortrait;
            UWClassicConversationRenderer.CoopForeignPortrait = fForeignPortrait;

            GameObject lOHost = new GameObject("CoopSession");

            DontDestroyOnLoad(lOHost);
            lOHost.AddComponent<CoopSession>().Options = lOOptions;
            lOHost.AddComponent<CoopVanity>();

            if (lOOptions.HasTestSwitches)
                lOHost.AddComponent<CoopTest>();

            if (lOOptions.Companion && !lOOptions.Host)
                lOHost.AddComponent<CoopCompanion>();
        }

        // A chat line from the other player, as it arrived (the companion takes its orders from these).
        public event Action<string> ChatHeard;

        private float mfRemoteLastRx;
        private float mfNextAvatarTry;
        private int miAvatarLevel = -1;
        private int miAvatarBuiltLevel = -1;
        private float mfNextPose;

        private readonly Queue<string> mOPendingChat = new Queue<string>();
        private bool mbTyping;
        private int miChatClosedFrame = -1;
        private string msTyped = string.Empty;
        private bool mbTextHooked;

        private bool mbPuppets;
        private int miPuppetLevel = -1;
        private float mfNextCreatureTick;
        private float mfNextCheck;
        private uint muCreatureTick;
        private float mfNextWorldTick;
        private float mfNextWorldCheck;
        private uint muWorldTick;
        private int miRemoteLevelSeen = -1;
        private int miLocalLevelSeen = -1;
        private bool mbRemoteInWorld;
        private bool mbAwaitRejoin;
        private readonly List<CoopProtocol.Note> mONoteChanges = new List<CoopProtocol.Note>();
        private readonly List<CoopProtocol.Flight> mOFlightList = new List<CoopProtocol.Flight>();
        private readonly List<KeyValuePair<ushort, ulong>> mOStateChanges = new List<KeyValuePair<ushort, ulong>>();
        private readonly List<byte[]> mOEntries = new List<byte[]>();
        private readonly List<KeyValuePair<byte, uint>> mOChecks = new List<KeyValuePair<byte, uint>>();
        private readonly List<uint> mOWorldChunks = new List<uint>();
        private readonly List<KeyValuePair<ushort, byte>> mODoorStates = new List<KeyValuePair<ushort, byte>>();

        private float mfNextStatus;

        private void Awake()
        {
            Instance = this;
            Application.runInBackground = true;
        }

        private void Start()
        {
            mfStartedAt = Time.unscaledTime;
            Voice = new CoopVoice(this);

            // The Japanese PlayStation disc as a mod (the PSX Content Injector): made where the disc is found and the mod lacks it, the
            // music too with -coop-ps1-music (in the background).
            CoopPsx.Prepare();

            Net.Log = psLine => Debug.Log("[Coop] net: " + psLine);

            // The player's swing, shot or cast goes to the other player (their figure of this player plays it).
            UWCoopHooks.PlayerSwing = piKind =>
            {
                // A Trilkhai has no hand on screen: claw marks show the blow (CoopSwipe). The vanity camera's figure swings.
                if (piKind <= 2 && CoopRaces.Local == CoopRaces.Trilkhai && !CoopVanity.IsOn)
                    CoopSwipe.Play();

                CoopVanity.Swing(piKind);

                if (Instance != null && Instance.HelloOk && Instance.InGame)
                    Instance.Net.Send(CoopProtocol.EncodeSwing((byte)piKind));
            };
            UWCoopHooks.PlayerDown = () => Instance != null && Instance.Down.TryTakeDeath(Instance);
            UWCoopHooks.LevelChangeGate = (piFrom, piTo, pOAgain) => Instance == null || Instance.LevelGate.Gate(Instance, piFrom, piTo, pOAgain);
            UWCoopHooks.PanelHeld = () => Instance != null && (Instance.Down.IsDown || Instance.mOLookScreen.IsOpen || Instance.QuestionOpen);
            UWCoopHooks.ScreenOpen = () => Instance != null && (Instance.mOLookScreen.IsOpen || Instance.QuestionOpen);
            mOLookScreen.KeyName = Options.LookKey.ToString();
            mOLookScreen.Kept = fKeepLook;
            UWCoopHooks.PlayerJailed = () =>
            {
                // Either player: the other is told (DFU Allies tells the party of an arrest); the host's world also calms its
                // guards for a client in jail (CoopCombat.OnPartnerJailed).
                if (Instance != null && Instance.HelloOk)
                {
                    Instance.Net.Send(CoopProtocol.EncodeJailed());
                    Debug.Log("[Coop] this player is in jail: the other player is told");
                }
            };
            UWCoopHooks.WorldRunsElsewhere = () => CreaturesArePuppets;
            Talk.Install();
            Rest.Install(this);
            UWCoopHooks.OtherPlayerTile = () => Instance != null ? Instance.fOtherPlayerTile() : null;
            UWCoopHooks.WorldEditMade = pOEdit =>
            {
                if (Instance != null)
                    Instance.World.AttachTo(pOEdit);
            };
            Solid.Attach(this);
            Rules.Install(this);
            HealOther.Attach(this);

            // -coop-saves: save slots of this copy's own (two copies on one PC otherwise share the game's four slots).
            if (!string.IsNullOrEmpty(Options.SavesFolder) && UnderworldRevisited.UWSettings.Instance != null)
            {
                System.IO.Directory.CreateDirectory(Options.SavesFolder);
                UnderworldRevisited.UWSettings.Instance.SavegameFolder = Options.SavesFolder;
                UWCoopHooks.SecondGameSavegameRoot = System.IO.Path.Combine(Options.SavesFolder.TrimEnd('\\', '/'), "UW2");
                Debug.Log("[Coop] save slots of this copy: " + Options.SavesFolder + " (the second game's in UW2 inside)");
            }

            if (Options.Host)
            {
                Net.StartHost(Options.Port);
                CoopCombat.Install();
                UWCoopHooks.GameSaved = (piSlot, psName) =>
                {
                    if (Instance != null)
                        Instance.Save.OnHostSaved(Instance, piSlot, psName);
                };
            }
            else
            {
                Net.StartJoin(Options.JoinHost, Options.Port);
            }

            Debug.Log("[Coop] started as " + (Options.Host ? "host on port " + Options.Port : "client of " + Options.JoinHost + ":" + Options.Port)
                + ", name '" + Options.Name + "', protocol " + CoopProtocol.Version);
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;

            if (mbTextHooked && Keyboard.current != null)
                Keyboard.current.onTextInput -= fOnText;

            CoopCombat.Uninstall();
            UWCoopHooks.PlayerDown = null;
            UWCoopHooks.PanelHeld = null;
            UWCoopHooks.ScreenOpen = null;
            mOLookScreen.Destroy();
            UWCoopHooks.PlayerJailed = null;
            UWCoopHooks.WorldRunsElsewhere = null;
            Talk.Uninstall();
            Rest.Uninstall();
            UWCoopHooks.OtherPlayerTile = null;
            UWCoopHooks.WorldEditMade = null;
            CoopSolid.Detach();
            CoopRules.Uninstall();
            CoopHealOther.Detach();
            UWCoopHooks.GameSaved = null;
            UWCoopHooks.SecondGameSavegameRoot = null;
            Down.Reset();
            mOHud.Destroy();

            if (Voice != null)
                Voice.Stop();

            Net.Stop();
        }

        private void OnApplicationQuit()
        {
            Net.Send(CoopProtocol.EncodeBye());
            Net.Stop();
        }

        private void Update()
        {
            if (!mbTextHooked && Keyboard.current != null)
            {
                Keyboard.current.onTextInput += fOnText;
                mbTextHooked = true;
            }

            fChooseGame();
            InGame = CoopGame.IsPlaying(out UWLevelLoader lOLoader);
            Loader = lOLoader;

            fPump();
            fGreetAgain();

            if (Voice != null)
                Voice.Tick();

            CoopPsx.Tick(this);

            // No poses for a while: menu, loading screen or intro. Their old spot must not stay drawn.
            if (HasRemote && Time.unscaledTime - mfRemoteLastRx > RemoteQuietSeconds)
            {
                HasRemote = false;
                Debug.Log("[Coop] " + PeerName + " is not in the dungeon (no pose for " + RemoteQuietSeconds + " s)");

                if (Avatar != null)
                    Avatar.Hide();
            }

            if (InGame)
            {
                if (InGameSince < 0f)
                {
                    InGameSince = Time.unscaledTime;
                    Debug.Log("[Coop] in the dungeon: level index " + lOLoader.CurrentLevelIndex);
                }

                Join.Tick(this, lOLoader);
                fDrainPendingChat();
                fSendPose(lOLoader);
                fUpdateAvatar(lOLoader);
                RemoteLight.Tick(this, lOLoader);
                fHostCreatures(lOLoader);
                fLevelChange(lOLoader);
                Levels.Tick(this, lOLoader);
                Down.Tick(this, lOLoader);
                Notes.Tick(this, lOLoader);
                State.Tick(this, lOLoader);
                fLooks(lOLoader);
                Call.Tick(this, !mbTyping && !UWControls.IsTextEntryActive && !mOLookScreen.IsOpen && !QuestionOpen);

                if (HelloOk && PartnerInWorld && Join.InWorld && Remote.Level == lOLoader.CurrentLevelIndex)
                    Flights.Send(this, lOLoader);

                Flights.Tick();
            }
            else
            {
                InGameSince = -1f;
                HasLocal = false;
                Down.Reset();
                mOLookScreen.Close(false);
                RemoteLight.Hide();

                if (Avatar != null)
                    Avatar.Hide();
            }

            // A screen inside the game stops the world only while this player is alone in it (UWGameClock).
            UWGameClock.Refresh();
            fPuppetGate(lOLoader);
            fForwardWorld(lOLoader);
            Rest.Tick(this);
            Bring.Tick(this);
            LevelGate.Tick(this);
            fInspectKey();
            Inspect.Tick(this);
            Save.Tick(this);
            Follow.Tick(this);
            Wipe.Tick(this);
            fChatInput();
            fStatus();
            fLinkNotes();
            fHudText();
            fDrawHud();
        }

        // The link's changes in the message scroll, once each (per user 2026-12-19: the status lines left the view for the Network
        // window of the menu bar; with "Network text in the view" on they are over the view as before, and this still tells).
        private int miLinkNote = -1;
        private bool mbLinkWasUp;
        private bool mbKeysTold;
        private int miVersionTold = -1;
        private float mfMismatchSince = -1f;

        // Seconds the two games must differ before it is told: the choice of the game is made a moment after the greeting
        // (a shot of the test run showed the line "is not in this game" for two players of the same game).
        private const float MismatchSeconds = 4f;

        private void fLinkNotes()
        {
            int liNow = 0;
            string lsNote = null;

            if (Net.State != CoopNet.StateEnum.Connected || !HelloOk || SameGame)
                mfMismatchSince = -1f;

            switch (Net.State)
            {
                case CoopNet.StateEnum.Listening:
                    liNow = 1;
                    lsNote = mbLinkWasUp
                        ? "The link to " + PeerName + " was lost. Waiting for them to come back."
                        : "Hosting on port " + Options.Port + ", waiting for a player. Esc, Network shows the addresses to give.";
                    break;

                case CoopNet.StateEnum.Connecting:
                    liNow = 2;
                    lsNote = mbLinkWasUp
                        ? "The link to " + PeerName + " was lost. Looking for them again."
                        : "Looking for the host at " + Options.JoinHost + ", port " + Options.Port + ".";
                    break;

                case CoopNet.StateEnum.Connected:
                    if (!HelloOk)
                    {
                        liNow = 3;
                    }
                    else if (!SameGame)
                    {
                        if (mfMismatchSince < 0f)
                            mfMismatchSince = Time.unscaledTime;

                        // Not yet: it may only be that the games are not both chosen yet.
                        if (Time.unscaledTime - mfMismatchSince < MismatchSeconds)
                            return;

                        liNow = 4;
                        lsNote = PeerName + " is not in this game (both must play the same one).";
                        mbLinkWasUp = true;
                    }
                    else
                    {
                        liNow = 5;
                        mbLinkWasUp = true;
                    }

                    break;
            }

            if (liNow == miLinkNote)
                return;

            miLinkNote = liNow;

            if (lsNote != null)
                mOPendingChat.Enqueue("* " + lsNote);

            // Together on one game: the key hint that ran over the view for a minute is told here once (the Network window lists the keys).
            if (liNow == 5 && !mbKeysTold)
            {
                mbKeysTold = true;
                mOPendingChat.Enqueue("* " + CoopNetworkInfo.KeyName(Options.ChatKey) + ": chat, " + CoopNetworkInfo.KeyName(Options.LookKey) + ": looks, "
                    + CoopNetworkInfo.KeyName(Options.CallKey) + ": call. Esc, Network lists everything.");
            }
        }

        // ------------------------------------------------------------------ which game

        private float mfStartedAt;
        private bool mbGameSwitched;
        private string msGameSent;

        // -coop-game: the other game of the two is chosen the way the menu bar's Game window does it, once, as soon as the
        // level loader has chosen one at all. A test run leaves the settings file alone.
        private void fChooseGame()
        {
            if (Options.Game == null || mbGameSwitched || Time.unscaledTime - mfStartedAt < 0.5f || CoopGame.Chosen == null)
                return;

            mbGameSwitched = true;

            if (CoopGame.Chosen == Options.Game)
                return;

            if (Options.HasTestSwitches)
                UWUserSettings.SaveSuspended = true;

            IUWGameProfile lOWanted = Options.Game == "uw2" ? UWGameProfiles.Uw2 : UWGameProfiles.Uw1;

            foreach (IUWGameProfile lOOffered in UWGameSwitch.Offered())
            {
                if (lOOffered == lOWanted)
                {
                    Debug.Log("[Coop] switching to " + lOWanted.Title);
                    UWGameSwitch.Switch(lOWanted);

                    return;
                }
            }

            Debug.LogWarning("[Coop] cannot switch to " + lOWanted.Title + ": the installation does not hold it");
        }

        // Both players have to play the same one of the two games.
        public string PeerGame { get; private set; } = string.Empty;

        public bool SameGame => PeerGame == (CoopGame.Chosen ?? string.Empty);

        private void fSendHello()
        {
            msGameSent = CoopGame.Chosen ?? string.Empty;
            Net.Send(CoopProtocol.EncodeHello(Options.Name, msGameSent));
        }

        // The game was chosen, or changed in the menu, after the greeting.
        private void fGreetAgain()
        {
            if (Net.State == CoopNet.StateEnum.Connected && msGameSent != null && msGameSent != (CoopGame.Chosen ?? string.Empty))
                fSendHello();
        }

        // ------------------------------------------------------------------ messages

        private void fPump()
        {
            while (Net.TryRead(out byte[] lyMessage))
            {
                switch (CoopProtocol.TypeOf(lyMessage))
                {
                    case CoopProtocol.Msg.LocalConnected:
                        HelloOk = false;
                        PeerGame = string.Empty;
                        RemoteLook = null;
                        mbLookSent = false;
                        mbRemoteKnown = false;
                        fResendAll();
                        fSendHello();
                        Debug.Log("[Coop] connection up, hello sent");
                        break;

                    case CoopProtocol.Msg.LocalDisconnected:
                        Debug.Log("[Coop] connection down" + (PeerName.Length > 0 ? " (" + PeerName + " left)" : string.Empty));
                        HelloOk = false;
                        HasRemote = false;
                        mbRemoteKnown = false;
                        PeerName = string.Empty;
                        RemoteLook = null;
                        mbLookSent = false;
                        mbRemoteInWorld = false;
                        mbAwaitRejoin = false;
                        Join.Disconnected();
                        Rest.Reset();
                        Bring.Reset();
                        LevelGate.Reset();
                        Inspect.Reset();
                        Save.Reset();
                        Solid.Reset();
                        Wipe.Reset();
                        Flights.Clear();

                        if (Avatar != null)
                            Avatar.Hide();

                        break;

                    case CoopProtocol.Msg.Hello:
                        fOnHello(lyMessage);
                        break;

                    case CoopProtocol.Msg.Pose:
                        if (HelloOk && SameGame && CoopProtocol.TryDecodePose(lyMessage, out CoopProtocol.Pose lOPose))
                        {
                            if (!HasRemote)
                            {
                                RemoteSince = Time.unscaledTime;
                                fResendAll();
                            }

                            if (lOPose.Level != miRemoteLevelSeen)
                            {
                                miRemoteLevelSeen = lOPose.Level;
                                fResendAll();
                            }

                            // The other player came into (or left) the host's world: the feeds start over.
                            if (lOPose.InWorld != mbRemoteInWorld)
                            {
                                mbRemoteInWorld = lOPose.InWorld;
                                fResendAll();
                            }

                            if (!lOPose.InWorld)
                                mbAwaitRejoin = false;

                            Remote = lOPose;
                            HasRemote = true;
                            mbRemoteKnown = true;
                            mfRemoteLastRx = Time.unscaledTime;
                        }

                        break;

                    case CoopProtocol.Msg.Chat:
                        if (HelloOk && CoopProtocol.TryDecodeChat(lyMessage, out string lsText))
                        {
                            Debug.Log("[Coop] chat from " + PeerName + ": " + lsText);
                            mOPendingChat.Enqueue(PeerName + ": " + lsText);
                            ChatHeard?.Invoke(lsText);
                        }

                        break;

                    case CoopProtocol.Msg.Creatures:
                        fOnCreatures(lyMessage);
                        break;

                    case CoopProtocol.Msg.CreatureCheck:
                        fOnCheck(lyMessage);
                        break;

                    case CoopProtocol.Msg.World:
                        fOnWorld(lyMessage);
                        break;

                    case CoopProtocol.Msg.WorldCheck:
                        fOnWorldCheck(lyMessage);
                        break;

                    case CoopProtocol.Msg.Doors:
                        fOnDoors(lyMessage);
                        break;

                    case CoopProtocol.Msg.Taken:
                        if (IsHost && InGame && CoopProtocol.TryDecodeTaken(lyMessage, out byte lyTakenLevel, out ushort lyTakenId) && lyTakenLevel == Loader.CurrentLevelIndex)
                            World.OnTaken(Loader, lyTakenId);

                        break;

                    case CoopProtocol.Msg.Placed:
                        if (IsHost && InGame && CoopProtocol.TryDecodePlaced(lyMessage, out CoopProtocol.PlacedObject lOPlaced) && lOPlaced.Level == Loader.CurrentLevelIndex)
                            World.OnPlaced(Loader, lOPlaced);

                        break;

                    case CoopProtocol.Msg.StrikeYou:
                        if (!IsHost && InGame && mbPuppets && CoopProtocol.TryDecodeStrike(lyMessage, out CoopProtocol.Strike lOStrike))
                        {
                            StrikesTaken++;
                            CoopCombat.OnStrike(lOStrike);
                        }

                        break;

                    case CoopProtocol.Msg.LaunchAtYou:
                        if (!IsHost && InGame && mbPuppets && CoopProtocol.TryDecodeLaunch(lyMessage, out CoopProtocol.Launch lOLaunch))
                        {
                            LaunchesTaken++;
                            CoopCombat.OnLaunch(lOLaunch);
                        }

                        break;

                    case CoopProtocol.Msg.DamageObject:
                        if (IsHost && InGame && CoopProtocol.TryDecodeDamageObject(lyMessage, out byte lyHitLevel, out ushort lyHitId, out ushort lyHitAmount, out byte lyHitType)
                            && lyHitLevel == Loader.CurrentLevelIndex)
                            World.OnDamaged(Loader, lyHitId, lyHitAmount, lyHitType);

                        break;

                    case CoopProtocol.Msg.DamageCreature:
                        if (IsHost && InGame && CoopProtocol.TryDecodeDamage(lyMessage, out CoopProtocol.Damage lODamage))
                        {
                            DamageReceived++;
                            CoopCombat.OnDamage(lODamage);
                        }

                        break;

                    case CoopProtocol.Msg.KillReward:
                        if (!IsHost && InGame && CoopProtocol.TryDecodeKillReward(lyMessage, out CoopProtocol.KillReward lOReward))
                        {
                            RewardsTaken++;
                            CoopCombat.OnKillReward(lOReward);
                        }

                        break;

                    case CoopProtocol.Msg.MapNotes:
                        mONoteChanges.Clear();

                        if (HelloOk && InGame && CoopProtocol.TryDecodeNotes(lyMessage, out byte lyPage, mONoteChanges))
                            Notes.Apply(this, Loader, lyPage, mONoteChanges);

                        break;

                    case CoopProtocol.Msg.Flights:
                        mOFlightList.Clear();

                        if (HelloOk && InGame && Join.InWorld && CoopProtocol.TryDecodeFlights(lyMessage, out byte lyFlightLevel, mOFlightList)
                            && lyFlightLevel == Loader.CurrentLevelIndex)
                            Flights.OnMessage(Loader, mOFlightList);

                        break;

                    case CoopProtocol.Msg.State:
                        mOStateChanges.Clear();

                        if (HelloOk && InGame && CoopProtocol.TryDecodeState(lyMessage, out CoopProtocol.StateKind leKind, out byte lyStateLevel, mOStateChanges))
                            State.Apply(this, Loader, leKind, lyStateLevel, mOStateChanges);

                        break;

                    case CoopProtocol.Msg.DoorUse:
                        if (IsHost && InGame && CoopProtocol.TryDecodeDoorUse(lyMessage, out byte lyDoorLevel, out ushort lyDoorId, out bool lbDoorClosed)
                            && lyDoorLevel == Loader.CurrentLevelIndex)
                            Doors.OnUse(Loader, lyDoorId, lbDoorClosed, PeerName);

                        break;

                    case CoopProtocol.Msg.WorldRequest:
                        if (HelloOk && Wipe.HostGoingBack)
                            Debug.Log("[Coop] world request held: going back to the co-op save, " + PeerName + " is told of the new world after");
                        else if (HelloOk)
                            Join.OnRequest(this);

                        break;

                    case CoopProtocol.Msg.WorldPack:
                        if (HelloOk && CoopProtocol.TryDecodeWorldPack(lyMessage, out uint luPack, out int liTotal, out int liAt, out byte[] lyPiece))
                            Join.OnPiece(this, luPack, liTotal, liAt, lyPiece);

                        break;

                    case CoopProtocol.Msg.WorldChanged:
                        if (HelloOk)
                            Join.OnWorldChanged(this);

                        break;

                    case CoopProtocol.Msg.Call:
                        if (HelloOk && SameGame && InGame)
                            Call.OnCall(this);

                        break;

                    case CoopProtocol.Msg.Bring:
                        if (HelloOk && SameGame && CoopProtocol.TryDecodeBring(lyMessage, out CoopProtocol.Bring lOBring))
                            Bring.OnMessage(this, lOBring);

                        break;

                    case CoopProtocol.Msg.LevelGate:
                        if (HelloOk && SameGame && CoopProtocol.TryDecodeLevelGate(lyMessage, out CoopProtocol.LevelGateMessage lOLevelGate))
                            LevelGate.OnMessage(this, lOLevelGate);

                        break;

                    case CoopProtocol.Msg.Saved:
                        if (HelloOk && SameGame && CoopProtocol.TryDecodeSaved(lyMessage, out CoopProtocol.SavedKind leSaved, out int liSavedSlot, out string lsSavedAs))
                            Save.OnMessage(this, leSaved, liSavedSlot, lsSavedAs);

                        break;

                    case CoopProtocol.Msg.Rules:
                        if (HelloOk && CoopProtocol.TryDecodeRules(lyMessage, out int liDealt, out int liTaken, out bool lbRespawn))
                            Rules.OnMessage(this, liDealt, liTaken, lbRespawn);

                        break;

                    case CoopProtocol.Msg.Voice:
                        if (HelloOk && SameGame && Voice != null)
                            Voice.OnMessage(lyMessage);

                        break;

                    case CoopProtocol.Msg.Swing:
                        if (HelloOk && InGame && SameGame && CoopProtocol.TryDecodeSwing(lyMessage, out byte lySwing) && Avatar != null)
                            Avatar.Swing(lySwing);

                        break;

                    case CoopProtocol.Msg.Inspect:
                        if (HelloOk && InGame && SameGame && CoopProtocol.TryDecodeInspect(lyMessage, out CoopProtocol.InspectKind leInspect, out byte lyInspectIndex, out byte lyInspectCount, out byte[] lyInspectData))
                            Inspect.OnMessage(this, leInspect, lyInspectIndex, lyInspectCount, lyInspectData);

                        break;

                    case CoopProtocol.Msg.Heal:
                        if (HelloOk && SameGame && CoopProtocol.TryDecodeHeal(lyMessage, out int liHealed, out bool lbHealedFully))
                            HealOther.OnMessage(this, liHealed, lbHealedFully);

                        break;

                    case CoopProtocol.Msg.Wipe:
                        if (HelloOk && SameGame && CoopProtocol.TryDecodeWipe(lyMessage, out CoopProtocol.WipeKind leWipe, out int liWipeSlot))
                            Wipe.OnMessage(this, leWipe, liWipeSlot);

                        break;

                    case CoopProtocol.Msg.Revive:
                        if (HelloOk && InGame)
                            Down.OnRevive(this);

                        break;

                    case CoopProtocol.Msg.Jailed:
                        if (HelloOk && InGame)
                        {
                            Jailings++;
                            mOPendingChat.Enqueue("* " + PeerName + " has been thrown in the castle's jail.");
                            Debug.Log("[Coop] " + PeerName + " has been thrown in jail: told in the message scroll");

                            if (IsHost)
                                CoopCombat.OnPartnerJailed(this);
                        }

                        break;

                    case CoopProtocol.Msg.Talked:
                        if (HelloOk && InGame && CoopProtocol.TryDecodeTalked(lyMessage, out CoopProtocol.Talked lOTalked))
                            Talk.Apply(this, Loader, lOTalked);

                        break;

                    case CoopProtocol.Msg.Look:
                        if (HelloOk && CoopProtocol.TryDecodeLook(lyMessage, out CoopLook lOLook) && !fSameLook(lOLook, RemoteLook))
                        {
                            RemoteLook = lOLook;
                            Debug.Log("[Coop] " + PeerName + "'s look: " + lOLook.Describe());
                        }

                        break;

                    case CoopProtocol.Msg.Rest:
                        if (HelloOk && SameGame && CoopProtocol.TryDecodeRest(lyMessage, out CoopProtocol.Rest lORest))
                            Rest.OnMessage(this, lORest);

                        break;

                    case CoopProtocol.Msg.Bye:
                        Debug.Log("[Coop] the other player said bye");
                        break;
                }
            }
        }

        private void fOnHello(byte[] pyMessage)
        {
            if (!CoopProtocol.TryDecodeHello(pyMessage, out CoopProtocol.Hello lOHello))
                return;

            if (lOHello.Version != CoopProtocol.Version)
            {
                Debug.LogWarning("[Coop] the other side speaks protocol " + lOHello.Version + ", this is " + CoopProtocol.Version + " - ignoring it");

                // The status lines that said "Connected, greeting..." are out of the view (the Network window): tell it once.
                if (miVersionTold != lOHello.Version)
                {
                    miVersionTold = lOHello.Version;
                    mOPendingChat.Enqueue("* " + lOHello.Name + " runs another build of the mod (protocol " + lOHello.Version + ", yours " + CoopProtocol.Version
                        + "). Both players need the same one.");
                }

                return;
            }

            bool lbAgain = HelloOk && PeerName == lOHello.Name;

            HelloOk = true;
            PeerName = lOHello.Name;
            PeerGame = lOHello.Game;

            // Greeted (again): the look goes over once more, the other side may have started afresh.
            mbLookSent = false;
            Debug.Log("[Coop] player joined: '" + PeerName + "' (protocol " + lOHello.Version + ", game " + (PeerGame.Length > 0 ? PeerGame : "not chosen") + ")");

            if (!lbAgain)
                mOPendingChat.Enqueue("* " + PeerName + " joined.");

            // The host's co-op rules go over after every greeting.
            Rules.SendTo(this);
        }

        // Host: the client's square when the client stands in this world on this level.
        private UWTilePos? fOtherPlayerTile()
        {
            if (!IsHost || !HelloOk || !PartnerInWorld || !HasRemote || !InGame || Loader == null || Remote.Level != Loader.CurrentLevelIndex)
                return null;

            return UWTileQueries.WorldToTile(Remote.X, Remote.Z);
        }

        // Client: a blow on a thing of the world (a door, a barrel) goes to the host, whose thing it is; what it does comes back
        // with the world.
        public static bool RedirectObjectDamage(UWObject pOObject, int piDamage, int piDamageType, int piAttacker)
        {
            CoopSession lOSession = Instance;

            if (lOSession == null || lOSession.IsHost || !lOSession.mbPuppets || piAttacker != UWCritterBrain.PlayerIndex || pOObject == null || pOObject is UWNpc
                || lOSession.Loader == null || !lOSession.World.TryIdOf(lOSession.Loader.CurrentLevel, pOObject, out ushort lyId))
                return false;

            lOSession.DamageRedirected++;
            lOSession.Net.Send(CoopProtocol.EncodeDamageObject((byte)lOSession.Loader.CurrentLevelIndex, lyId,
                (ushort)Mathf.Clamp(piDamage, 0, ushort.MaxValue), (byte)Mathf.Clamp(piDamageType, 0, 255)));
            Debug.Log("[Coop] blow on object " + lyId + " sent to the host: " + piDamage + " damage, type " + piDamageType);

            return true;
        }

        // Client: a blow on one of the host's creatures goes to the host instead of landing on the puppet.
        public static bool RedirectDamage(int piCreature, int piDamage, int piDamageType, int piAttacker)
        {
            CoopSession lOSession = Instance;

            if (lOSession == null || lOSession.IsHost || !lOSession.mbPuppets || piAttacker != UWCritterBrain.PlayerIndex || piCreature <= 1 || piCreature > 255)
                return false;

            lOSession.DamageRedirected++;
            lOSession.Net.Send(CoopProtocol.EncodeDamage(new CoopProtocol.Damage
            {
                Creature = (byte)piCreature,
                Amount = (ushort)Mathf.Clamp(piDamage, 0, ushort.MaxValue),
                Type = (byte)Mathf.Clamp(piDamageType, 0, 255)
            }));
            Debug.Log("[Coop] blow on creature " + piCreature + " sent to the host: " + piDamage + " damage, type " + piDamageType);

            return true;
        }

        public void Say(string psText)
        {
            // A line that starts with a slash is a command, not chat.
            if (psText.StartsWith("/"))
            {
                fCommand(psText.Trim().ToLowerInvariant());

                return;
            }

            if (!Net.Send(CoopProtocol.EncodeChat(psText)))
            {
                mOPendingChat.Enqueue("* not connected - nobody heard that.");

                return;
            }

            Debug.Log("[Coop] chat sent: " + psText);
            mOPendingChat.Enqueue(Options.Name + ": " + psText);
        }

        // The chat line's commands. /goto: to the other player's side, as DFU Allies' Teleport to Ally (the game's own
        // teleport on the level, which finds a square with room next to theirs); on another level the level follow brings
        // the players together anyway.
        public int Gotos { get; private set; }

        private void fCommand(string psCommand)
        {
            string lsPeer = PeerName.Length > 0 ? PeerName : "the other player";

            switch (psCommand)
            {
                case "/goto":
                    if (GoToPartner(out string lsWhy))
                        mOPendingChat.Enqueue("* You go to " + PeerName + ".");
                    else
                        mOPendingChat.Enqueue("* " + lsWhy);

                    break;

                case "/bring":
                    Bring.Ask(this);
                    break;

                case "/inspect":
                    Inspect.Ask(this);
                    break;

                case "/mic":
                    Voice.ToggleMic();
                    break;

                case "/mute":
                    Voice.Muted = true;
                    mOPendingChat.Enqueue("* " + lsPeer + " is muted.");
                    break;

                case "/unmute":
                    Voice.Muted = false;
                    mOPendingChat.Enqueue("* " + lsPeer + " is not muted.");
                    break;

                case "/voice":
                    mOPendingChat.Enqueue("* " + Voice.Describe());
                    break;

                default:
                    if (psCommand.StartsWith("/volume ") && int.TryParse(psCommand.Substring(8).Trim(), out int liVolume))
                    {
                        Voice.Volume = Mathf.Clamp(liVolume, 0, 100);
                        mOPendingChat.Enqueue("* " + lsPeer + "'s voice is at volume " + Voice.Volume + ".");

                        break;
                    }

                    if (psCommand == "/music" || psCommand.StartsWith("/music "))
                    {
                        mOPendingChat.Enqueue("* " + CoopPsx.Command(psCommand.Substring(6)));

                        break;
                    }

                    mOPendingChat.Enqueue("* Commands: /goto (go to " + lsPeer + "), /bring (call " + lsPeer + " here), /inspect (see " + lsPeer + "'s gear), /mic, /mute, /unmute, /volume 0-100, /voice, /music psx|pc");
                    break;
            }
        }

        // The inspection key (the comma): asks the other player for their gear, as long as nothing else holds the keys.
        private void fInspectKey()
        {
            Keyboard lOKeyboard = Keyboard.current;

            if (lOKeyboard != null && InGame && HelloOk && !Inspect.IsOpen && !mbTyping && !UWControls.IsTextEntryActive && !mOLookScreen.IsOpen && !QuestionOpen && !CoopGame.IsTalking
                && !CoopGame.IsMapOpen && lOKeyboard[Options.InspectKey].wasPressedThisFrame)
                Inspect.Ask(this);
        }

        // This player to the other one's side on the level, by the game's own teleport (/goto, and a yes to /bring); false
        // and why when not now.
        public bool GoToPartner(out string psWhy)
        {
            psWhy = null;

            if (!InGame || Loader == null || !HelloOk || !PartnerInWorld || !Join.InWorld)
                psWhy = (PeerName.Length > 0 ? PeerName : "Nobody") + " is not in the dungeon with you.";
            else if (Down.IsDown)
                psWhy = "Not while you are down.";
            else if (Remote.Level != Loader.CurrentLevelIndex)
                psWhy = PeerName + " is on another level: one of you follows the other there.";

            if (psWhy != null)
                return false;

            UWTilePos lOTile = UWTileQueries.WorldToTile(Remote.X, Remote.Z);

            Gotos++;
            Debug.Log("[Coop] goto: to " + PeerName + " on tile (" + lOTile.X + "," + lOTile.Y + ")");
            Loader.TeleportTo(Remote.Level, lOTile.X, lOTile.Y);

            return true;
        }

        // Chat lines go into the game's message scroll once there is a character.
        private void fDrainPendingChat()
        {
            while (mOPendingChat.Count > 0 && CoopGame.Say(mOPendingChat.Peek()))
                mOPendingChat.Dequeue();
        }

        // ------------------------------------------------------------------ poses and the other player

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

            UWPlayerVitals lOVitals = CoopGame.Vitals;

            if (lOVitals != null)
            {
                pOPose.FeetZ = (byte)Mathf.Clamp(CoopGame.FeetZPos, 0, 0x7F);
                pOPose.BodyHeightZ = (byte)Mathf.Clamp(CoopGame.BodyHeightZ, 0, 255);
                pOPose.FacingEighth = (byte)((UWPlayerThrow.GetPlayerHeading(lOView) >> 5) & 7);
                pOPose.Loudness = (byte)Mathf.Clamp(lOVitals.Quietness, 0, 255);
                pOPose.Visibility = (byte)Mathf.Clamp(lOVitals.Visibility, 0, 255);
                pOPose.HitPoints = (ushort)Mathf.Clamp(lOVitals.CurrentHP, 0, ushort.MaxValue);
                pOPose.MaxHitPoints = (ushort)Mathf.Clamp(lOVitals.MaxHP, 0, ushort.MaxValue);
                pOPose.WeaponDrawn = CoopGame.WeaponDrawn;
                pOPose.Flags = (byte)((CoopGame.IsFemale ? 1 : 0) | (Down.IsDown ? 2 : 0) | (Join.InWorld ? 4 : 0) | (CoopGame.IsTalking ? 8 : 0)
                    | (lOVitals.Poison > 0 ? 16 : 0) | (Options.Invisible || (lOVitals.StealthBonus & UWArmourProtection.InvisibilityBit) != 0 ? 32 : 0));
                pOPose.Portrait = (byte)Mathf.Clamp(CoopGame.Portrait, 0, 255);
                pOPose.CharacterClass = (byte)Mathf.Clamp(CoopGame.CharacterClass, 0, 255);
                pOPose.CharacterLevel = (byte)Mathf.Clamp(lOVitals.Level, 0, 255);
                pOPose.Mana = (ushort)Mathf.Clamp(lOVitals.CurrentMana, 0, ushort.MaxValue);
                pOPose.MaxMana = (ushort)Mathf.Clamp(lOVitals.MaxMana, 0, ushort.MaxValue);
                pOPose.Weapon = (ushort)Mathf.Clamp(CoopGame.WeaponInHand, 0, ushort.MaxValue);
            }

            // The light this body gives, for the other player to see by (CoopRemoteLight): the brighter of the carried and the
            // cast one - not a place's minimum, the crystal ball's or Roaming Sight's, which are this player's view alone.
            UWPlayerLight lOLight = UWGameSession.Current != null && UWGameSession.Current.PlayerState != null ? UWGameSession.Current.PlayerState.Light : null;

            if (lOLight != null)
            {
                int liCarried = lOLight.CarriedBrightness;
                int liMagic = lOLight.MagicBrightness;

                pOPose.LightBrightness = (byte)Mathf.Clamp(Mathf.Max(liCarried, liMagic), 0, 7);
                pOPose.LightItem = (byte)(lOLight.CarriedLightObjectId > 0 && lOLight.CarriedLightObjectId < 256 && liCarried >= liMagic ? lOLight.CarriedLightObjectId : 0);
            }

            LocalFeet = lOFeet;
            HasLocal = true;

            return true;
        }

        private void fSendPose(UWLevelLoader pOLoader)
        {
            if (!fReadLocal(pOLoader, out CoopProtocol.Pose lOPose))
                return;

            // The world stands behind menus too and the game cannot tell for a few frames.
            if (!HelloOk || Time.unscaledTime < mfNextPose || Time.unscaledTime - InGameSince < InGameSettleSeconds)
                return;

            mfNextPose = Time.unscaledTime + PoseSeconds;
            Net.Send(CoopProtocol.EncodePose(lOPose));
        }

        private void fUpdateAvatar(UWLevelLoader pOLoader)
        {
            if (!HasRemote || !HelloOk)
            {
                if (Avatar != null)
                    Avatar.Hide();

                return;
            }

            // New level = new material swap: build the picture again (also when the other player's character changed sex,
            // or they chose another look).
            if (Avatar != null && (miAvatarBuiltLevel != pOLoader.CurrentLevelIndex || Avatar.Female != Remote.Female || Avatar.Invisible != Remote.Invisible
                || !fSameLook(Avatar.Appearance, RemoteLook)))
            {
                Destroy(Avatar.gameObject);
                Avatar = null;
            }

            if (Avatar == null)
            {
                if (Time.unscaledTime < mfNextAvatarTry)
                    return;

                mfNextAvatarTry = Time.unscaledTime + 3f;
                Avatar = CoopAvatar.Create(pOLoader, Remote.Female, RemoteLook, Remote.Invisible, out string lsProblem);

                if (Avatar == null)
                {
                    Debug.LogWarning("[Coop] cannot draw the other player yet: " + lsProblem);

                    return;
                }

                miAvatarBuiltLevel = pOLoader.CurrentLevelIndex;
                Debug.Log("[Coop] the other player is drawn as " + Avatar.ObjectName + " (object 0x" + Avatar.ObjectId.ToString("X2")
                    + "), picture " + (Avatar.HasPicture ? "built" : "MISSING")
                    + (RemoteLook != null ? ", look: " + RemoteLook.Describe() : "") + (Avatar.Invisible ? ", invisible: a ghost of it" : ""));
            }

            bool lbSameLevel = Remote.Level == pOLoader.CurrentLevelIndex;
            bool lbSnap = miAvatarLevel != Remote.Level;

            miAvatarLevel = Remote.Level;
            Avatar.Look(Remote.Yaw);
            Avatar.SetDowned(Remote.Downed);
            Avatar.Place(new Vector3(Remote.X, Remote.Y, Remote.Z), lbSameLevel, lbSnap);
        }

        // ------------------------------------------------------------------ looks

        // The look the view's height was measured for (CoopEye).
        private CoopLook mOEyeLook;
        private bool mbEyeFemale;

        // This character's look: read when the character is known (-coop-look's instead in a test), sent once the
        // other player has greeted, and again whenever it changes; the look key opens the appearance screen.
        private void fLooks(UWLevelLoader pOLoader)
        {
            string lsCharacter = CoopGame.CharacterName ?? string.Empty;

            if (lsCharacter != msLookCharacter)
            {
                msLookCharacter = lsCharacter;
                LocalLook = Options.Look != null ? Options.Look.Copy() : CoopLook.Load(lsCharacter);
                mbLookSent = false;
                Debug.Log("[Coop] this character's look (" + (lsCharacter.Length > 0 ? lsCharacter : "no name") + "): " + LocalLook.Describe());
            }

            // The chosen portrait, else the race's usual one, where the game draws the player's own face (the
            // conversations of both games); the other game's faces are not in this game's files: fForeignPortrait.
            CoopPortraits.Face lOFace = CoopPortraits.FaceOf(LocalLook, CoopGame.IsUw2);

            UWConversationLayout.ChosenPortraitIndex = CoopPortraits.InOwnFiles(lOFace.Set, CoopGame.IsUw2) ? lOFace.Index : -1;
            UWConversationLayout.ChosenPortraitType = CoopPortraits.TypeOf(lOFace.Set, CoopGame.IsUw2);

            // Everybody sees from about their figure's eyes (its size too), measured again when the look changes (in the
            // dungeon, where the creatures' pictures are loaded); the paperdoll's body follows the look too (CoopBodies).
            bool lbFemale = CoopGame.IsFemale;

            if (InGame && (mOEyeLook == null || !mOEyeLook.Same(LocalLook) || mbEyeFemale != lbFemale))
            {
                CoopBodies.Apply(pOLoader != null ? pOLoader.UWDataImporter : null, CoopGame.IsUw2, LocalLook, lbFemale);
                UWCoopHooks.EyeRaise = CoopEye.Raise(pOLoader != null ? pOLoader.UWDataImporter : null, LocalLook, lbFemale, out string lsEye);
                mOEyeLook = LocalLook.Copy();
                mbEyeFemale = lbFemale;
                Debug.Log("[Coop] the view: " + lsEye);
            }

            if (!mbLookSent && HelloOk && SameGame && Net.State == CoopNet.StateEnum.Connected)
                mbLookSent = Net.Send(CoopProtocol.EncodeLook(LocalLook));

            // Somebody lying on the floor has other worries than their clothes.
            if (mOLookScreen.IsOpen && Down.IsDown)
                mOLookScreen.Close(false);

            Keyboard lOKeyboard = Keyboard.current;
            bool lbKey = lOKeyboard != null && !mbTyping && !UWControls.IsTextEntryActive && lOKeyboard[Options.LookKey].wasPressedThisFrame;

            if (mOLookScreen.IsOpen)
                mOLookScreen.Tick(lbKey);
            else if (lbKey && CanOpenLookScreen)
                OpenLookScreen(pOLoader);
        }

        // Not over another screen, a conversation, the map or a player who is down.
        public bool CanOpenLookScreen
        {
            get
            {
                UWControlScheme lOControls = UWControlScheme.Shared;

                return InGame && !Down.IsDown && !CoopGame.IsMapOpen && !UWScreenUi.IsScreenMenuOpen && !QuestionOpen
                    && (lOControls == null || (!lOControls.IsUIModalOpen && !lOControls.IsConversationOpen));
            }
        }

        public void OpenLookScreen(UWLevelLoader pOLoader)
        {
            if (pOLoader != null && !mOLookScreen.IsOpen)
                mOLookScreen.Open(pOLoader.UWDataImporter, CoopGame.IsUw2, LocalLook, HelloOk ? PeerName : null);
        }

        // Done on the appearance screen: kept for this character (not in a test run) and sent.
        private void fKeepLook(CoopLook pOLook)
        {
            if (pOLook == null)
                return;

            bool lbChanged = !fSameLook(pOLook, LocalLook);

            LocalLook = pOLook;
            mbLookSent = false;

            if (lbChanged && !Options.HasTestSwitches && !string.IsNullOrEmpty(msLookCharacter))
                CoopLook.Save(msLookCharacter, pOLook);

            Debug.Log("[Coop] this player's look " + (lbChanged ? "is now " : "stays ") + pOLook.Describe());
        }

        // A look put on by code (the companion's draw): worn and sent, not kept.
        public void Wear(CoopLook pOLook)
        {
            LocalLook = pOLook;
            mbLookSent = false;
            Debug.Log("[Coop] this player's look is now " + pOLook.Describe());
        }

        // Both games' conversations ask for the player's face from outside their files: the other game's face, chosen in
        // the grid or the race's usual one (CoopPortraits.FaceOf) - in the first game half its size, as its faces are.
        private static Texture2D fForeignPortrait()
        {
            CoopLook lOLook = Instance != null ? Instance.LocalLook : null;

            if (lOLook == null)
                return null;

            CoopPortraits.Face lOFace = CoopPortraits.FaceOf(lOLook, CoopGame.IsUw2);

            if (lOFace.Set == CoopPortraits.SetNone || CoopPortraits.InOwnFiles(lOFace.Set, CoopGame.IsUw2))
                return null;

            UWLevelLoader lOLoader = UWScene.LevelLoader;

            return CoopPortraits.Picture(lOLoader != null ? lOLoader.UWDataImporter : null, CoopGame.IsUw2, lOFace.Set, lOFace.Index, !CoopGame.IsUw2);
        }

        private static bool fSameLook(CoopLook pOA, CoopLook pOB)
        {
            return (pOA ?? msUsualLook).Same(pOB ?? msUsualLook);
        }

        // ------------------------------------------------------------------ creatures

        // This machine's level changed: what was known about the old level's objects is no use.
        private void fLevelChange(UWLevelLoader pOLoader)
        {
            if (pOLoader.CurrentLevelIndex == miLocalLevelSeen)
                return;

            if (miLocalLevelSeen >= 0)
                Debug.Log("[Coop] this player is on level " + (pOLoader.CurrentLevelIndex + 1) + " now (was " + (miLocalLevelSeen + 1) + ")");

            miLocalLevelSeen = pOLoader.CurrentLevelIndex;
            World.LevelChanged();
            Creatures.LevelChanged();
        }

        private void fResendAll()
        {
            Creatures.ResendAll();
            World.ResendAll();
            Doors.ResendAll();
        }

        // Another game was loaded or started on this machine: what was known about the old one's objects is no use.
        public void ForgetWorld()
        {
            mbPuppets = false;
            miLocalLevelSeen = -1;
            miAvatarBuiltLevel = -1;
            World.LevelChanged();
            World.ClearHeld();
            Creatures.LevelChanged();
            Levels.Reset();
            Notes.Forget();
            State.Forget();
            Doors.Forget();
            Flights.Clear();
            fResendAll();
        }

        // Host: the other player has to fetch the world again; until their pose says they know, they are not in it.
        public void TellWorldChanged()
        {
            mbAwaitRejoin = true;
            Net.Send(CoopProtocol.EncodeWorldChanged());
            Debug.Log("[Coop] another game here now: told " + PeerName);
        }

        private void fHostCreatures(UWLevelLoader pOLoader)
        {
            if (!IsHost || !HelloOk || !PartnerInWorld || Remote.Level != pOLoader.CurrentLevelIndex)
                return;

            if (Time.unscaledTime >= mfNextCreatureTick)
            {
                mfNextCreatureTick = Time.unscaledTime + CreatureSeconds;

                bool lbCheck = Time.unscaledTime >= mfNextCheck;

                if (lbCheck)
                    mfNextCheck = Time.unscaledTime + CheckSeconds;

                Creatures.HostTick(Net, pOLoader.CurrentLevelIndex, ++muCreatureTick, lbCheck);
            }

            if (Time.unscaledTime >= mfNextWorldTick)
            {
                mfNextWorldTick = Time.unscaledTime + WorldSeconds;

                bool lbCheck = Time.unscaledTime >= mfNextWorldCheck;

                if (lbCheck)
                    mfNextWorldCheck = Time.unscaledTime + CheckSeconds;

                World.HostTick(Net, pOLoader, ++muWorldTick, lbCheck);
                Doors.HostTick(Net, pOLoader);
            }
        }

        private void fOnDoors(byte[] pyMessage)
        {
            if (IsHost || !HelloOk || !InGame || !mbPuppets)
                return;

            mODoorStates.Clear();

            if (!CoopProtocol.TryDecodeDoors(pyMessage, out byte lyLevel, mODoorStates) || lyLevel != Loader.CurrentLevelIndex)
                return;

            Doors.Apply(Loader, mODoorStates);
        }

        private void fOnWorld(byte[] pyMessage)
        {
            if (IsHost || !HelloOk || !InGame || !mbPuppets)
                return;

            mOEntries.Clear();

            if (!CoopProtocol.TryDecodeWorld(pyMessage, out byte lyLevel, out uint luTick, mOEntries) || lyLevel != Loader.CurrentLevelIndex)
                return;

            int liChanged = World.Apply(Loader, mOEntries);

            // What the host's feed wrote is not to be sent back as this player's own doing.
            foreach (byte[] lyEntry in mOEntries)
            {
                int liId = lyEntry[0] | (lyEntry[1] << 8);

                Doors.SetByHost((ushort)liId);
                State.SetByHost(Loader, liId);
            }

            if (liChanged > 0)
                Debug.Log("[Coop] world: " + liChanged + " of " + mOEntries.Count + " object entries changed something (tick " + luTick + ")");
        }

        private void fOnWorldCheck(byte[] pyMessage)
        {
            // Only in the host's world: a game of this machine's own (a load, before the world is fetched again) is not it.
            if (IsHost || !mbPuppets || !InGame || !Join.InWorld)
                return;

            mOWorldChunks.Clear();

            if (!CoopProtocol.TryDecodeWorldCheck(pyMessage, out byte lyLevel, out uint luTick, mOWorldChunks) || lyLevel != Loader.CurrentLevelIndex)
                return;

            // What this player did here before the host came is not in the host's lists yet: no fair comparison.
            if (World.HeldHere > 0)
            {
                Debug.Log("[Coop] world check (tick " + luTick + ") left out: " + World.HeldHere + " changes made here are not with the host yet");

                return;
            }

            string lsReport = World.Check(Loader, mOWorldChunks, out bool lbDiffers);

            if (lbDiffers || World.Checked <= 2 || World.Checked % 10 == 0)
                Debug.Log("[Coop] world check #" + World.Checked + " (tick " + luTick + "): " + lsReport);
        }

        private void fOnCreatures(byte[] pyMessage)
        {
            if (IsHost || !HelloOk || !InGame || !Join.InWorld)
                return;

            mOEntries.Clear();

            if (!CoopProtocol.TryDecodeCreatures(pyMessage, out byte lyLevel, out uint luTick, mOEntries) || lyLevel != Loader.CurrentLevelIndex)
                return;

            int liApplied = Creatures.Apply(Loader, mOEntries);

            if (!mbPuppets)
            {
                mbPuppets = true;
                miPuppetLevel = lyLevel;
                Debug.Log("[Coop] creatures follow the host now (level index " + lyLevel + ", first batch " + mOEntries.Count + ", applied " + liApplied + ")");
            }
        }

        private void fOnCheck(byte[] pyMessage)
        {
            // Only in the host's world (as fOnWorldCheck).
            if (IsHost || !mbPuppets || !InGame || !Join.InWorld)
                return;

            mOChecks.Clear();

            if (!CoopProtocol.TryDecodeCheck(pyMessage, out byte lyLevel, out uint luTick, mOChecks) || lyLevel != Loader.CurrentLevelIndex)
                return;

            string lsReport = Creatures.Check(Loader, mOChecks, out bool lbDiffers);

            if (lbDiffers || Creatures.Checked <= 2 || Creatures.Checked % 10 == 0)
                Debug.Log("[Coop] creature check #" + Creatures.Checked + " (tick " + luTick + "): " + lsReport);
        }

        // Client: what its own game does to the world (pickups, drops, throws, doors) goes to the host; what it does on a
        // level before the host's feed is there too waits for it.
        private void fForwardWorld(UWLevelLoader pOLoader)
        {
            bool lbListen = !IsHost && InGame && Join.InWorld && pOLoader != null;
            bool lbForward = lbListen && mbPuppets && pOLoader.CurrentLevelIndex == miPuppetLevel;

            World.Listening = lbListen;
            World.SetForwarding(lbForward, lbForward ? pOLoader.CurrentLevelIndex : -1);

            if (lbListen)
                World.Attach(pOLoader, Net);
            else
                World.Detach();

            if (lbForward)
            {
                World.SendHeld();
                World.Tick();
                Doors.ClientTick(Net, pOLoader);
            }
            else
            {
                Doors.Forget();
            }
        }

        // Creatures run their own brains again when the host's feed is not for this level.
        private void fPuppetGate(UWLevelLoader pOLoader)
        {
            if (!mbPuppets)
                return;

            if (!InGame || !HelloOk || !HasRemote || !Join.InWorld || pOLoader == null || pOLoader.CurrentLevelIndex != miPuppetLevel)
            {
                mbPuppets = false;
                Debug.Log("[Coop] creatures run on their own again");
            }
        }

        // ------------------------------------------------------------------ chat input

        private void fOnText(char pcChar)
        {
            if (!mbTyping || pcChar < 32 || pcChar == 127)
                return;

            if (msTyped.Length < 120)
                msTyped += pcChar;
        }

        private void fChatInput()
        {
            Keyboard lOKeyboard = Keyboard.current;

            if (lOKeyboard == null)
                return;

            if (!mbTyping)
            {
                if (InGame && HelloOk && !UWControls.IsTextEntryActive && !mOLookScreen.IsOpen && !QuestionOpen && lOKeyboard[Options.ChatKey].wasPressedThisFrame)
                {
                    mbTyping = true;
                    msTyped = string.Empty;
                }

                return;
            }

            if (lOKeyboard.escapeKey.wasPressedThisFrame || !InGame)
            {
                mbTyping = false;
                miChatClosedFrame = Time.frameCount;

                return;
            }

            if (lOKeyboard.backspaceKey.wasPressedThisFrame && msTyped.Length > 0)
                msTyped = msTyped.Substring(0, msTyped.Length - 1);

            if (lOKeyboard.enterKey.wasPressedThisFrame || lOKeyboard.numpadEnterKey.wasPressedThisFrame)
            {
                string lsLine = msTyped.Trim();

                mbTyping = false;
                miChatClosedFrame = Time.frameCount;
                msTyped = string.Empty;

                if (lsLine.Length > 0)
                    Say(lsLine);
            }
        }

        // ------------------------------------------------------------------ status

        private void fStatus()
        {
            if (Time.unscaledTime < mfNextStatus)
                return;

            mfNextStatus = Time.unscaledTime + 3f;

            string lsLocal = HasLocal ? "(" + LocalFeet.x.ToString("F0") + "," + LocalFeet.z.ToString("F0") + ")" : "-";
            string lsRemote = HasRemote ? "(" + Remote.X.ToString("F0") + "," + Remote.Z.ToString("F0") + ") level " + Remote.Level + " hp " + Remote.HitPoints + "/" + Remote.MaxHitPoints + (Remote.Downed ? " DOWN" : string.Empty) : "-";
            string lsCreatures = IsHost
                ? "sent " + Creatures.SentTotal + " (removed " + Creatures.RemovedTotal + "), world sent " + World.SentTotal
                    + ", client took " + World.TakenReceived + " and put " + World.PlacedReceived + ", doors sent " + Doors.SentTotal + ", strikes sent " + StrikesSent + ", missiles sent " + LaunchesSent + ", client blows received " + DamageReceived
                : "applied " + Creatures.AppliedTotal + " (removed " + Creatures.RemovedTotal + "), checks " + Creatures.Checked + " ("
                    + Creatures.ChecksWithDifferences + " with differences), world applied " + World.AppliedTotal + ", world checks " + World.Checked
                    + " (" + World.ChecksWithDifferences + " with differences), doors moved " + Doors.AppliedTotal + ", told host: took " + World.TakenSent + " put " + World.PlacedSent + ", strikes taken " + StrikesTaken + ", missiles taken " + LaunchesTaken + ", blows sent to host " + DamageRedirected
                    + ", kill rewards " + RewardsTaken + ", puppets " + mbPuppets;

            Debug.Log("[Coop] status: net=" + Net.State + " hello=" + HelloOk + " inGame=" + InGame + " local=" + lsLocal + " remote=" + lsRemote
                + " avatar=" + (Avatar == null ? "none" : "shown:" + Avatar.IsShown + " drawn:" + Avatar.IsDrawn)
                + " creatures: " + lsCreatures + " rx=" + Net.BytesReceived + "B tx=" + Net.BytesSent + "B");
        }


        // The status text, in lines: what the link is doing and, once together, the other player.
        private readonly List<string> mlsStatus = new List<string>();
        private readonly List<string> mlsNotice = new List<string>();
        private readonly CoopHud mOHud = new CoopHud();

        private readonly List<CoopPartyMember> mOParty = new List<CoopPartyMember>();
        private readonly CoopPartyMember mOPartner = new CoopPartyMember();

        // A pose came since the link was made: the party panel has someone to show, grey while poses stop.
        private bool mbRemoteKnown;

        private const float KeyHintSeconds = 60f;

        private void fHudText()
        {
            mlsStatus.Clear();
            mOParty.Clear();

            switch (Net.State)
            {
                case CoopNet.StateEnum.Listening:
                    mlsStatus.Add("Host: waiting for a player");
                    mlsStatus.Add("(port " + Options.Port + ")");
                    break;

                case CoopNet.StateEnum.Connecting:
                    mlsStatus.Add("Looking for the host");
                    mlsStatus.Add(Options.JoinHost + ":" + Options.Port);
                    break;

                case CoopNet.StateEnum.Connected:
                    if (!HelloOk)
                    {
                        mlsStatus.Add("Connected, greeting...");
                    }
                    else if (!SameGame)
                    {
                        mlsStatus.Add(PeerName + " is not in this game");
                        mlsStatus.Add("(both must play the same one)");
                    }
                    else
                    {
                        // Once a pose came the party panel shows the other player; the keys are told for a minute.
                        if (mbRemoteKnown)
                        {
                            mOPartner.Name = PeerName;
                            mOPartner.Pose = Remote;
                            mOPartner.Here = HasRemote;
                            mOPartner.SameLevel = Loader != null && Remote.Level == Loader.CurrentLevelIndex;
                            mOPartner.Speaking = Voice != null && Voice.OtherSpeaking;
                            mOPartner.Look = RemoteLook;
                            mOParty.Add(mOPartner);
                        }
                        else
                        {
                            mlsStatus.Add(PeerName);
                        }

                        if (!IsHost && InGame && !Join.InWorld)
                            mlsStatus.Add("Joining " + PeerName + "'s world...");
                        else if (!mbRemoteKnown || Time.unscaledTime - RemoteSince < KeyHintSeconds)
                            mlsStatus.Add(Options.ChatKey + ": chat, " + Options.LookKey + ": looks, " + Options.CallKey + ": call");
                    }

                    break;

                default:
                    mlsStatus.Add("Co-op: offline");
                    break;
            }
        }

        // Text on screen in the game's own font (CoopHud); only while in the dungeon.
        private void fDrawHud()
        {
            // The appearance screen covers the view the text is for.
            if (!InGame || Loader == null || mOLookScreen.IsOpen)
            {
                mOHud.Hide();

                return;
            }

            mlsNotice.Clear();
            Down.Overlay(this, mlsNotice);
            Rest.Overlay(this, mlsNotice);
            Bring.Overlay(this, mlsNotice);
            LevelGate.Overlay(this, mlsNotice);
            Wipe.Overlay(this, mlsNotice);

            string lsChat = mbTyping ? "Say: " + msTyped + (Mathf.FloorToInt(Time.unscaledTime * 2f) % 2 == 0 ? "_" : " ") : null;

            // The status text and the panel would lie across the open map, the conversation's own pictures, or a window of
            // the port's menu bar (the effects window and the others lie over the view; seen in a test shot, 2026-12-08).
            bool lbCovered = Options.NoHud || CoopGame.IsMapOpen || CoopGame.IsTalking || UWSetupMenu.HasOpenPanel;

            // A question lies over the middle of the view: the status lines (the key hint) would run under it.
            CoopHud.Question lOQuestion = Wipe.Question ?? Rest.Question ?? Bring.Question ?? Save.Question ?? LevelGate.Question;

            // The status lines are for the Network window unless "Network text in the view" is on (per user 2026-12-19).
            bool lbStatus = CoopNetworkInfo.InView && !lbCovered && lOQuestion == null && !Inspect.IsOpen;

            mOHud.Show(Loader, lbStatus ? mlsStatus : null, lbCovered || Inspect.IsOpen ? null : mOParty, mlsNotice, Down.IsDown, lsChat, lOQuestion,
                lbCovered ? null : Inspect.Shown);

            // The other player on the open map, where the map shows their level (DFU Allies' Detect Ally).
            bool lbMark = !Options.NoHud && PartnerInWorld && CoopGame.IsMapOpen;

            mOHud.ShowMapMark(Loader, lbMark ? (PeerName.Length > 0 ? PeerName : "?") : null, Remote.X, Remote.Z, Remote.Level);

            // After their call, where they stand in the view (CoopFlare): on this level, over the view only.
            bool lbFlare = !lbCovered && lOQuestion == null && PartnerInWorld && Remote.Level == Loader.CurrentLevelIndex && Time.unscaledTime < Call.FlareUntil;
            Vector3 lOFeet = LocalFeet;
            float lfSquares = Mathf.Sqrt(((Remote.X - lOFeet.x) * (Remote.X - lOFeet.x)) + ((Remote.Z - lOFeet.z) * (Remote.Z - lOFeet.z))) / UWWorldScale.TileSize;

            mOHud.ShowFlare(Loader, lbFlare ? (PeerName.Length > 0 ? PeerName : "?") : null, fPartnerHead(), Mathf.RoundToInt(lfSquares));
        }

        // The top of the other player's figure, or a little above their feet while it is not drawn.
        private Vector3 fPartnerHead()
        {
            if (Avatar != null && Avatar.TryGetTop(out Vector3 lOTop))
                return lOTop;

            return new Vector3(Remote.X, Remote.Y + UWWorldScale.EyeHeight, Remote.Z);
        }

        public CoopHud Hud => mOHud;
    }
}
