using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UWDataImport.UWData;

namespace UWCoop
{
    // One world for both players, the host's: when joining a running game, and again after either player loads or starts
    // another one. Each player saves with the game's own save; the character in it is theirs, the world comes from the
    // host.
    //
    //   1. The client, in the dungeon and not yet in the host's world, asks for it (WorldRequest).
    //   2. The host saves its game into a temporary folder (not a save slot) and sends LEV.ARK (the levels, map and
    //      notes), PLAYER.DAT, BGLOBALS.DAT (what the characters in conversations remember) and, in the second game,
    //      SCD.ARK (the characters' schedules).
    //   3. The client saves its own game into a temporary folder and builds a third: its own save with the host's
    //      LEV.ARK, BGLOBALS.DAT and SCD.ARK, and in PLAYER.DAT the host's place, quest flags, variables, story bits and
    //      clock. Character and inventory stay the client's. The game's own restore loads that.
    public sealed class CoopJoin
    {
        private const float RetrySeconds = 20f;
        private const float RestoreTimeout = 90f;

        private const string LevelFile = "LEV.ARK";
        private const string PlayerFile = "PLAYER.DAT";
        private const string GlobalsFile = "BGLOBALS.DAT";

        // The files of a save that are the world's, apart from PLAYER.DAT: taken from the host as they are.
        private static readonly string[] HostFiles = { LevelFile, GlobalsFile, UWSaveCodec.ScheduleFileName };

        // What belongs to the world in the (decrypted) PLAYER.DAT: first byte, last byte, bits. The first game's.
        private static readonly int[][] WorldBytes =
        {
            new[] { 0x5E, 0x5E, 0xFF },   // moonstone and silver tree levels
            new[] { 0x60, 0x60, 0xE0 },   // orb destroyed, key of truth given, cup of wonder found
            new[] { 0x61, 0x61, 0x03 },   // incense counter
            new[] { 0x62, 0x62, 0x0C },   // talismans destroyable, Garamon buried
            new[] { 0x65, 0xAF, 0xFF },   // quest flags, dreams, game variables
            new[] { 0xB4, 0xB4, 0xFF },   // difficulty
            new[] { 0xBA, 0xC1, 0xFF },   // the creatures' alarm
            new[] { 0xCE, 0xD1, 0xFF }    // clock
        };

        // The same in the second game's record (offsets in UWPlayerRecordUw2).
        private static readonly int[][] WorldBytesUw2 =
        {
            new[] { UWPlayerRecordUw2.MoonstonesOffset, UWPlayerRecordUw2.MoonstonesOffset + UWPlayerRecordUw2.MoonstoneCount - 1, 0xFF },
            new[] { 0x61, 0x61, 0x08 },                                       // Armageddon was cast
            new[] { UWPlayerRecordUw2.PitsByteOffset, UWPlayerRecordUw2.PitsByteOffset, UWPlayerRecordUw2.VoidBit },
            // quests, quest bytes, map scrap, variables, the automap kept for the Void, the dream's way back, difficulty
            new[] { UWPlayerRecordUw2.QuestsOffset, UWPlayerRecordUw2.EasyOffset, 0xFF },
            new[] { UWPlayerRecordUw2.GameClockOffset, UWPlayerRecordUw2.XClocksOffset + 15, 0xFF }   // clock, the 16 X clocks
        };

        private UWGameSession mOSession;
        private float mfRequestedAt = -1f;
        private float mfRestoringSince = -1f;
        private uint muPack;
        private uint muSendPack;
        private byte[] myIncoming;
        private int miIncoming;
        private int miFolder;
        private string msFolder;

        // Client: this game is the host's world (the host: always).
        public bool InWorld { get; private set; }

        public bool IsJoining => mfRequestedAt >= 0f || mfRestoringSince >= 0f;

        public int Joins { get; private set; }

        public int Sent { get; private set; }

        public void Disconnected()
        {
            InWorld = false;
            fForget();
        }

        // Every frame while in the dungeon.
        public void Tick(CoopSession pOSession, UWLevelLoader pOLoader)
        {
            UWGameSession lONow = UWGameSession.Current;

            if (!ReferenceEquals(lONow, mOSession))
            {
                bool lbFirst = mOSession == null;

                mOSession = lONow;
                fNewGame(pOSession, lbFirst);
            }

            if (pOSession.IsHost)
            {
                InWorld = true;

                return;
            }

            if (mfRestoringSince >= 0f)
            {
                if (Time.unscaledTime - mfRestoringSince > RestoreTimeout)
                {
                    Debug.LogWarning("[Coop] the host's world did not load, asking again");
                    mfRestoringSince = -1f;
                }

                return;
            }

            if (InWorld || !pOSession.HelloOk || !pOSession.HasRemote || !pOSession.Remote.InWorld || pOSession.Down.IsDown
                || Time.unscaledTime - pOSession.InGameSince < pOSession.Options.JoinWait
                || (mfRequestedAt >= 0f && Time.unscaledTime - mfRequestedAt < RetrySeconds))
                return;

            if (CoopGame.Vitals == null || CoopGame.Vitals.CurrentHP <= 0)
                return;

            mfRequestedAt = Time.unscaledTime;
            myIncoming = null;
            pOSession.Net.Send(CoopProtocol.EncodeWorldRequest());
            CoopGame.Say("Joining " + pOSession.PeerName + "'s world...");
            Debug.Log("[Coop] asking " + pOSession.PeerName + " for the world");
        }

        // The running game saved into any folder, not a save slot. Null, or what failed.
        private static string fSaveGame(string psFolder)
        {
            return CoopGame.IsUw2 ? UWWorldViewUw2.SaveTo(psFolder, "co-op") : UWSavegameWriter.SaveTo(psFolder, "co-op");
        }

        // The host plays another game now.
        public void OnWorldChanged(CoopSession pOSession)
        {
            if (pOSession.IsHost)
                return;

            InWorld = false;
            fForget();
            Debug.Log("[Coop] the host plays another game now");
        }

        // Host: the client asks for the world.
        public void OnRequest(CoopSession pOSession)
        {
            if (!pOSession.IsHost || !pOSession.InGame)
                return;

            try
            {
                string lsFolder = fFolder("send");
                string lsError = fSaveGame(lsFolder);

                if (lsError != null)
                {
                    Debug.LogWarning("[Coop] cannot send the world: " + lsError);

                    return;
                }

                // The other player gets the map notes as they are now; what is written from here on is sent after.
                pOSession.Notes.Baseline(pOSession.Loader);
                pOSession.State.Baseline(pOSession.Loader);
                pOSession.World.Baseline(pOSession.Loader.UWDataImporter.Levels);

                List<KeyValuePair<string, byte[]>> lOFiles = new List<KeyValuePair<string, byte[]>>();

                List<string> lONames = new List<string>(HostFiles) { PlayerFile };

                foreach (string lsName in lONames)
                {
                    string lsPath = Path.Combine(lsFolder, lsName);

                    if (File.Exists(lsPath))
                        lOFiles.Add(new KeyValuePair<string, byte[]>(lsName, File.ReadAllBytes(lsPath)));
                }

                byte[] lyBlob = CoopProtocol.PackFiles(lOFiles);

                if (lyBlob.Length > CoopProtocol.MaxWorldPack)
                {
                    Debug.LogWarning("[Coop] cannot send the world: " + lyBlob.Length + " bytes is too large");

                    return;
                }

                foreach (byte[] lyFrame in CoopProtocol.EncodeWorldPack(++muSendPack, lyBlob))
                    pOSession.Net.Send(lyFrame);

                Sent++;
                Debug.Log("[Coop] world sent to " + pOSession.PeerName + ": " + lOFiles.Count + " files, " + lyBlob.Length + " bytes packed");
            }
            catch (Exception lOError) when (lOError is IOException || lOError is UnauthorizedAccessException)
            {
                Debug.LogWarning("[Coop] cannot send the world: " + lOError.Message);
            }
        }

        // Client: a piece of the world.
        public void OnPiece(CoopSession pOSession, uint puPack, int piTotal, int piAt, byte[] pyPiece)
        {
            if (pOSession.IsHost || mfRequestedAt < 0f)
                return;

            if (piAt == 0)
            {
                if (piTotal <= 0 || piTotal > CoopProtocol.MaxWorldPack)
                    return;

                muPack = puPack;
                myIncoming = new byte[piTotal];
                miIncoming = 0;
            }

            if (myIncoming == null || puPack != muPack || piAt != miIncoming || pyPiece.Length > myIncoming.Length - piAt)
                return;

            Buffer.BlockCopy(pyPiece, 0, myIncoming, piAt, pyPiece.Length);
            miIncoming += pyPiece.Length;
            mfRequestedAt = Time.unscaledTime;

            if (miIncoming < myIncoming.Length)
                return;

            byte[] lyBlob = myIncoming;

            fForget();

            if (pOSession.InGame)
                fLoad(lyBlob);
        }

        private void fNewGame(CoopSession pOSession, bool pbFirst)
        {
            pOSession.ForgetWorld();

            if (pOSession.IsHost)
            {
                if (!pbFirst && pOSession.HelloOk)
                    pOSession.TellWorldChanged();

                return;
            }

            if (mfRestoringSince >= 0f)
            {
                mfRestoringSince = -1f;
                InWorld = true;
                Joins++;

                CoopGame.Say("You are in " + pOSession.PeerName + "'s world.");
                Debug.Log("[Coop] now playing in " + pOSession.PeerName + "'s world");

                return;
            }

            InWorld = false;
            fForget();
        }

        private void fForget()
        {
            mfRequestedAt = -1f;
            myIncoming = null;
        }

        // Builds the joined save from the host's files and this game, and has the game restore it.
        private void fLoad(byte[] pyBlob)
        {
            try
            {
                Dictionary<string, byte[]> lOFiles = CoopProtocol.UnpackFiles(pyBlob);

                if (lOFiles == null || !lOFiles.ContainsKey(LevelFile) || !lOFiles.ContainsKey(PlayerFile))
                {
                    Debug.LogWarning("[Coop] the world sent is incomplete");

                    return;
                }

                // A new folder each time: the running game keeps the last one as its own save to copy from.
                miFolder++;

                string lsMine = fFolder("mine" + miFolder);
                string lsError = fSaveGame(lsMine);

                if (lsError != null)
                {
                    Debug.LogWarning("[Coop] cannot join: this game cannot be saved (" + lsError + ")");

                    return;
                }

                string lsRoot = fFolder("join" + miFolder);
                string lsSlot = Path.Combine(lsRoot, "SAVE1");

                Directory.CreateDirectory(lsSlot);

                foreach (string lsFile in Directory.GetFiles(lsMine))
                {
                    if (!lsFile.EndsWith(".bak", StringComparison.OrdinalIgnoreCase))
                        File.Copy(lsFile, Path.Combine(lsSlot, Path.GetFileName(lsFile)), true);
                }

                foreach (string lsName in HostFiles)
                {
                    if (lOFiles.TryGetValue(lsName, out byte[] lyFile))
                        File.WriteAllBytes(Path.Combine(lsSlot, lsName), lyFile);
                }

                lsError = CoopGame.IsUw2 ? fMergePlayerUw2(lOFiles[PlayerFile], lsSlot) : fMergePlayer(lOFiles[PlayerFile], lsSlot);

                if (lsError != null)
                {
                    Debug.LogWarning("[Coop] cannot join: " + lsError);

                    return;
                }

                mfRestoringSince = Time.unscaledTime;
                Debug.Log("[Coop] loading the host's world with this character");

                if (!UWGameStart.LoadSave(lsSlot))
                {
                    mfRestoringSince = -1f;
                    Debug.LogWarning("[Coop] cannot join: the game does not accept the joined save");
                }
            }
            catch (Exception lOError) when (lOError is IOException || lOError is UnauthorizedAccessException)
            {
                mfRestoringSince = -1f;
                Debug.LogWarning("[Coop] cannot join: " + lOError.Message);
            }
        }

        // PLAYER.DAT in pOSlot is this player's. It gets the host's place and the host's world fields.
        private static string fMergePlayer(byte[] pyHostFile, string psSlot)
        {
            byte[] lyHost = UWPlayerData.Decrypt(pyHostFile);

            if (lyHost == null || lyHost.Length <= UWPlayerData.PlayerObjectOffset)
                return "the host's character file cannot be read";

            string lsError = UWPlayerData.WritePosition(psSlot, lyHost[0x5C], fWord(lyHost, 0x54), fWord(lyHost, 0x56), fWord(lyHost, 0x58),
                fWord(lyHost, 0x5A));

            if (lsError != null)
                return lsError;

            string lsFile = Path.Combine(psSlot, PlayerFile);
            byte[] lyMine = UWPlayerData.Decrypt(File.ReadAllBytes(lsFile));

            if (lyMine == null || lyMine.Length <= UWPlayerData.PlayerObjectOffset)
                return "this character file cannot be read";

            fTakeWorldBytes(lyMine, lyHost, WorldBytes);
            File.WriteAllBytes(lsFile, UWPlayerData.Encrypt(lyMine, UWPlayerData.KeyFor(lyMine)));

            return null;
        }

        // The second game's PLAYER.DAT: the record deciphered by the game's own reader; the inventory lies behind it and
        // stays.
        private static string fMergePlayerUw2(byte[] pyHostFile, string psSlot)
        {
            string lsFile = Path.Combine(psSlot, PlayerFile);
            UWPlayerFile lOHost = UWPlayerFile.Read(pyHostFile, UWGame.Uw2);

            if (lOHost == null)
                return "the host's character file cannot be read";

            UWPlayerFile lOMine = UWPlayerFile.Read(File.ReadAllBytes(lsFile), UWGame.Uw2);

            if (lOMine == null)
                return "this character file cannot be read";

            fTakeWorldBytes(lOMine.Record, lOHost.Record, WorldBytesUw2);
            UWPlayerRecordUw2.WritePosition(lOMine, UWPlayerRecordUw2.PositionX(lOHost), UWPlayerRecordUw2.PositionY(lOHost),
                UWPlayerRecordUw2.ZPosition(lOHost), UWPlayerRecordUw2.Heading(lOHost), UWPlayerRecordUw2.Level(lOHost));
            File.WriteAllBytes(lsFile, lOMine.ToBytes());

            return null;
        }

        private static void fTakeWorldBytes(byte[] pyMine, byte[] pyHost, int[][] piRanges)
        {
            foreach (int[] liRange in piRanges)
            {
                for (int liAt = liRange[0]; liAt <= liRange[1]; liAt++)
                    pyMine[liAt] = (byte)((pyMine[liAt] & ~liRange[2]) | (pyHost[liAt] & liRange[2]));
            }
        }

        private static int fWord(byte[] pyData, int piAt)
        {
            return pyData[piAt] | (pyData[piAt + 1] << 8);
        }

        // A folder of this running copy's own under the temporary folder (two copies on one PC share that).
        private string fFolder(string psName)
        {
            if (msFolder == null)
                msFolder = Path.Combine(Application.temporaryCachePath, "coop-" + System.Diagnostics.Process.GetCurrentProcess().Id);

            string lsFolder = Path.Combine(msFolder, psName);

            Directory.CreateDirectory(lsFolder);

            return lsFolder;
        }
    }
}
