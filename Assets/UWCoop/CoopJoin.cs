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
    //   2. The host saves its game into a temporary folder (not a save slot) and sends LEV.ARK (the nine levels, map and
    //      notes), PLAYER.DAT and BGLOBALS.DAT (what the characters in conversations remember).
    //   3. The client saves its own game into a temporary folder and builds a third: its own save with the host's
    //      LEV.ARK and BGLOBALS.DAT, and in PLAYER.DAT the host's place, quest flags, variables, story bits and clock.
    //      Character and inventory stay the client's. The game's own restore loads that.
    public sealed class CoopJoin
    {
        private const float RetrySeconds = 20f;
        private const float RestoreTimeout = 90f;

        private const string LevelFile = "LEV.ARK";
        private const string PlayerFile = "PLAYER.DAT";
        private const string GlobalsFile = "BGLOBALS.DAT";

        // What belongs to the world in the (decrypted) PLAYER.DAT: first byte, last byte, bits.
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

            if (CoopGame.IsUw2)
            {
                fTickUw2(pOSession);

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

            UWCharacter lOPlayer = UWScene.Character;

            if (lOPlayer == null || lOPlayer.Vitals == null || lOPlayer.Vitals.CurrentHP <= 0)
                return;

            mfRequestedAt = Time.unscaledTime;
            myIncoming = null;
            pOSession.Net.Send(CoopProtocol.EncodeWorldRequest());
            lOPlayer.AddMessage("Joining " + pOSession.PeerName + "'s world...");
            Debug.Log("[Coop] asking " + pOSession.PeerName + " for the world");
        }

        // Second game, until its save can be sent and merged: the client plays its own copy of the game and counts as in
        // the host's world from the moment the host is there, so what the host runs (creatures, objects, doors) follows.
        // The two worlds are only alike when both start from the same state.
        private void fTickUw2(CoopSession pOSession)
        {
            if (InWorld || !pOSession.HelloOk || !pOSession.HasRemote || !pOSession.Remote.InWorld
                || Time.unscaledTime - pOSession.InGameSince < pOSession.Options.JoinWait)
                return;

            InWorld = true;
            Joins++;
            CoopGame.Say("Playing alongside " + pOSession.PeerName + ".");
            Debug.LogWarning("[Coop] second game: the host's saved world is not fetched yet - this player's own world follows the host's from here");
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
                string lsError = UWSavegameWriter.SaveTo(lsFolder, "co-op");

                if (lsError != null)
                {
                    Debug.LogWarning("[Coop] cannot send the world: " + lsError);

                    return;
                }

                // The other player gets the map notes as they are now; what is written from here on is sent after.
                pOSession.Notes.Baseline(pOSession.Loader);
                pOSession.State.Baseline(pOSession.Loader);

                List<KeyValuePair<string, byte[]>> lOFiles = new List<KeyValuePair<string, byte[]>>();

                foreach (string lsName in new[] { LevelFile, PlayerFile, GlobalsFile })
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

                if (UWScene.Character != null)
                    UWScene.Character.AddMessage("You are in " + pOSession.PeerName + "'s world.");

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
                string lsError = UWSavegameWriter.SaveTo(lsMine, "co-op");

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

                File.WriteAllBytes(Path.Combine(lsSlot, LevelFile), lOFiles[LevelFile]);

                if (lOFiles.TryGetValue(GlobalsFile, out byte[] lyGlobals))
                    File.WriteAllBytes(Path.Combine(lsSlot, GlobalsFile), lyGlobals);

                lsError = fMergePlayer(lOFiles[PlayerFile], lsSlot);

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

            foreach (int[] liRange in WorldBytes)
            {
                for (int liAt = liRange[0]; liAt <= liRange[1]; liAt++)
                    lyMine[liAt] = (byte)((lyMine[liAt] & ~liRange[2]) | (lyHost[liAt] & liRange[2]));
            }

            File.WriteAllBytes(lsFile, UWPlayerData.Encrypt(lyMine, UWPlayerData.KeyFor(lyMine)));

            return null;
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
