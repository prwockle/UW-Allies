using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace UWCoop
{
    // Wire format. Frame = u16 length + payload, payload[0] = message type. No Unity types in here.
    // World messages carry the level so players on different levels can be told apart later.
    public static class CoopProtocol
    {
        public const ushort Version = 29; // 29: the pose carries the carried light, and the level gate's message (a change of level the other player must agree to); 28: blows on things of the world; 27: the paperdoll inspection;  20: the look carries the portrait and the race; 21: and the body; 22: the other game's figures, faces and bodies; 23: the races goblin and Trilkhai; 24: the swing message; 25: the voice frame; 26: the look's colours by part

        // The whole world sent to a joining player, deflated; larger is not a world.
        public const int MaxWorldPack = 4 * 1024 * 1024;

        private const int WorldPackPiece = 3800;

        public const int MaxFrame = 4096;

        public enum Msg : byte
        {
            Hello = 1,
            Pose = 2,
            Chat = 3,
            Bye = 4,
            Creatures = 5,
            CreatureCheck = 6,
            World = 7,
            WorldCheck = 8,
            StrikeYou = 9,
            DamageCreature = 10,
            LaunchAtYou = 11,
            Doors = 12,
            Taken = 13,
            Placed = 14,
            KillReward = 15,
            Revive = 16,
            WorldRequest = 17,
            WorldPack = 18,
            WorldChanged = 19,
            MapNotes = 20,
            Flights = 21,
            State = 22,
            DoorUse = 23,
            Jailed = 24,
            Look = 25,
            Talked = 26,
            Rest = 27,
            Call = 28,
            Bring = 29,
            Saved = 30,
            Wipe = 31,
            Rules = 32,
            Heal = 33,
            Swing = 34,
            Voice = 35,
            Inspect = 36,
            DamageObject = 37,
            LevelGate = 38,

            // Queued locally by CoopNet, never sent.
            LocalConnected = 0xF0,
            LocalDisconnected = 0xF1
        }

        // index, tile x, tile y, 27-byte mobile record (link zeroed). Tile x = RemovedTile: creature is gone.
        public const int CreatureEntrySize = 30;

        public const byte RemovedTile = 0xFF;

        // Static-object entries have their own length (3 when not in the world, 13 when in it), so each is sent
        // with a length byte.
        private const int WorldFrameBytes = 3800;

        private const int CreaturesPerFrame = 120;

        public struct Pose
        {
            public byte Level;
            public float X, Y, Z;
            public float Yaw;
            public uint Millis;

            // What a creature needs to see of the player (CritterTarget).
            public byte FeetZ;
            public byte BodyHeightZ;
            public byte FacingEighth;
            public byte Loudness;
            public byte Visibility;
            public ushort HitPoints;
            public bool WeaponDrawn;

            // Bit 0: the player's character is a woman (decides which picture stands for them).
            // Bit 1: the player is down (0 hit points, waiting to be revived).
            public byte Flags;

            public ushort MaxHitPoints;

            public bool Female => (Flags & 1) != 0;

            public bool Downed => (Flags & 2) != 0;

            // Bit 2: this player is playing in the host's world (the host always; a joining player once it has it).
            public bool InWorld => (Flags & 4) != 0;

            // Bit 3: this player is in a conversation; creatures leave them be meanwhile.
            public bool Talking => (Flags & 8) != 0;

            // Bit 4: this player's character is poisoned (the game's flask turns green).
            public bool Poisoned => (Flags & 16) != 0;

            // Bit 5: this player is invisible (the Invisibility spell's bit of the stealth bonus): drawn as a ghost (CoopAvatar).
            public bool Invisible => (Flags & 32) != 0;

            // The party panel's: the face (HEADS.GR), class, character level, mana, and the object in the weapon hand (the
            // fist when it is empty).
            public byte Portrait;
            public byte CharacterClass;
            public byte CharacterLevel;
            public ushort Mana;
            public ushort MaxMana;
            public ushort Weapon;

            // The light this player's body gives (UWPlayerLight): the brighter of the carried and the cast one, 0 to 7 (0 none),
            // and the lit object number of the carried light that makes it (0 when a spell does).
            public byte LightBrightness;
            public byte LightItem;
        }

        // Host to client: a creature died by a player's hand; the experience for it, as the kill's own rule gives it.
        public struct KillReward
        {
            public ushort ObjectId;
            public bool Strong;
            public byte DungeonLevel;
        }

        public struct Strike
        {
            public byte Creature;
            public byte Attack;
            public short Charge;
            public short Flank;
            public byte Ninth;
        }

        // Client to host: an object the client's game put into the world.
        public struct PlacedObject
        {
            public byte Level;
            public byte[] Record;
            public byte TileX;
            public byte TileY;
            public ushort XPos;
            public ushort YPos;
            public ushort ZPos;
        }

        public struct Launch
        {
            public byte Creature;
            public ushort ObjectId;
            public byte DamageType;
            public short Pitch;
            public ushort Sound;
        }

        public struct Damage
        {
            public byte Creature;
            public ushort Amount;
            public byte Type;
        }

        public struct Hello
        {
            public ushort Version;
            public string Name;

            // "uw1" or "uw2": the game this side plays; empty while none is chosen yet.
            public string Game;
        }

        public static Msg TypeOf(byte[] pyPayload)
        {
            return pyPayload != null && pyPayload.Length > 0 ? (Msg)pyPayload[0] : 0;
        }

        public static byte[] EncodeHello(string psName, string psGame)
        {
            return fBuild(Msg.Hello, w =>
            {
                w.Write(Version);
                w.Write(psName ?? string.Empty);
                w.Write(psGame ?? string.Empty);
            });
        }

        public static bool TryDecodeHello(byte[] pyPayload, out Hello pOHello)
        {
            Hello lOHello = default;
            bool lbOk = fRead(pyPayload, Msg.Hello, r =>
            {
                lOHello.Version = r.ReadUInt16();
                lOHello.Name = r.ReadString();

                // An older side's greeting ends here; its version is told apart by the caller.
                lOHello.Game = lOHello.Version >= 11 ? r.ReadString() : string.Empty;
            });

            pOHello = lOHello;

            return lbOk;
        }

        public static byte[] EncodePose(Pose pOPose)
        {
            return fBuild(Msg.Pose, w =>
            {
                w.Write(pOPose.Level);
                w.Write(pOPose.X);
                w.Write(pOPose.Y);
                w.Write(pOPose.Z);
                w.Write(pOPose.Yaw);
                w.Write(pOPose.Millis);
                w.Write(pOPose.FeetZ);
                w.Write(pOPose.BodyHeightZ);
                w.Write(pOPose.FacingEighth);
                w.Write(pOPose.Loudness);
                w.Write(pOPose.Visibility);
                w.Write(pOPose.HitPoints);
                w.Write(pOPose.WeaponDrawn);
                w.Write(pOPose.Flags);
                w.Write(pOPose.MaxHitPoints);
                w.Write(pOPose.Portrait);
                w.Write(pOPose.CharacterClass);
                w.Write(pOPose.CharacterLevel);
                w.Write(pOPose.Mana);
                w.Write(pOPose.MaxMana);
                w.Write(pOPose.Weapon);
                w.Write(pOPose.LightBrightness);
                w.Write(pOPose.LightItem);
            });
        }

        public static bool TryDecodePose(byte[] pyPayload, out Pose pOPose)
        {
            Pose lOPose = default;
            bool lbOk = fRead(pyPayload, Msg.Pose, r =>
            {
                lOPose.Level = r.ReadByte();
                lOPose.X = r.ReadSingle();
                lOPose.Y = r.ReadSingle();
                lOPose.Z = r.ReadSingle();
                lOPose.Yaw = r.ReadSingle();
                lOPose.Millis = r.ReadUInt32();
                lOPose.FeetZ = r.ReadByte();
                lOPose.BodyHeightZ = r.ReadByte();
                lOPose.FacingEighth = r.ReadByte();
                lOPose.Loudness = r.ReadByte();
                lOPose.Visibility = r.ReadByte();
                lOPose.HitPoints = r.ReadUInt16();
                lOPose.WeaponDrawn = r.ReadBoolean();
                lOPose.Flags = r.ReadByte();
                lOPose.MaxHitPoints = r.ReadUInt16();
                lOPose.Portrait = r.ReadByte();
                lOPose.CharacterClass = r.ReadByte();
                lOPose.CharacterLevel = r.ReadByte();
                lOPose.Mana = r.ReadUInt16();
                lOPose.MaxMana = r.ReadUInt16();
                lOPose.Weapon = r.ReadUInt16();
                lOPose.LightBrightness = r.ReadByte();
                lOPose.LightItem = r.ReadByte();
            });

            pOPose = lOPose;

            return lbOk;
        }

        // To a downed player: the sender has revived you.
        // ------------------------------------------------------------------ joining the host's world

        // Client to host: send me your world.
        public static byte[] EncodeWorldRequest()
        {
            return fBuild(Msg.WorldRequest, w => { });
        }

        // Host to client: the host now plays another game (a load, a new game); ask for the world again.
        public static byte[] EncodeWorldChanged()
        {
            return fBuild(Msg.WorldChanged, w => { });
        }

        // The world pack in pieces: pack number, whole length, where this piece goes, the piece.
        public static List<byte[]> EncodeWorldPack(uint puPack, byte[] pyBlob)
        {
            List<byte[]> lOFrames = new List<byte[]>();

            for (int liAt = 0; liAt < pyBlob.Length; liAt += WorldPackPiece)
            {
                int liFrom = liAt;
                int liLength = Math.Min(WorldPackPiece, pyBlob.Length - liFrom);

                lOFrames.Add(fBuild(Msg.WorldPack, w =>
                {
                    w.Write(puPack);
                    w.Write(pyBlob.Length);
                    w.Write(liFrom);
                    w.Write((ushort)liLength);
                    w.Write(pyBlob, liFrom, liLength);
                }));
            }

            return lOFrames;
        }

        public static bool TryDecodeWorldPack(byte[] pyPayload, out uint puPack, out int piTotal, out int piAt, out byte[] pyPiece)
        {
            uint luPack = 0;
            int liTotal = 0;
            int liAt = 0;
            byte[] lyPiece = null;
            bool lbOk = fRead(pyPayload, Msg.WorldPack, r =>
            {
                luPack = r.ReadUInt32();
                liTotal = r.ReadInt32();
                liAt = r.ReadInt32();

                int liLength = r.ReadUInt16();

                lyPiece = r.ReadBytes(liLength);

                if (lyPiece.Length != liLength)
                    lyPiece = null;
            });

            puPack = luPack;
            piTotal = liTotal;
            piAt = liAt;
            pyPiece = lyPiece;

            return lbOk && lyPiece != null;
        }

        // Named files, deflated into one blob (a savegame is mostly zeros).
        public static byte[] PackFiles(List<KeyValuePair<string, byte[]>> pOFiles)
        {
            using (MemoryStream lOOut = new MemoryStream())
            {
                using (DeflateStream lODeflate = new DeflateStream(lOOut, CompressionLevel.Fastest, true))
                using (BinaryWriter lOWriter = new BinaryWriter(lODeflate, Encoding.UTF8))
                {
                    lOWriter.Write(pOFiles.Count);

                    foreach (KeyValuePair<string, byte[]> lOFile in pOFiles)
                    {
                        lOWriter.Write(lOFile.Key);
                        lOWriter.Write(lOFile.Value.Length);
                        lOWriter.Write(lOFile.Value);
                    }
                }

                return lOOut.ToArray();
            }
        }

        // Null when the blob is not a pack. Names come back as sent; the caller takes only the ones it knows.
        public static Dictionary<string, byte[]> UnpackFiles(byte[] pyBlob)
        {
            try
            {
                using (MemoryStream lOIn = new MemoryStream(pyBlob, false))
                using (DeflateStream lODeflate = new DeflateStream(lOIn, CompressionMode.Decompress))
                using (BinaryReader lOReader = new BinaryReader(lODeflate, Encoding.UTF8))
                {
                    Dictionary<string, byte[]> lOFiles = new Dictionary<string, byte[]>();
                    int liCount = lOReader.ReadInt32();

                    if (liCount < 0 || liCount > 8)
                        return null;

                    for (int liAt = 0; liAt < liCount; liAt++)
                    {
                        string lsName = lOReader.ReadString();
                        int liLength = lOReader.ReadInt32();

                        if (liLength < 0 || liLength > MaxWorldPack)
                            return null;

                        byte[] lyData = lOReader.ReadBytes(liLength);

                        if (lyData.Length != liLength)
                            return null;

                        lOFiles[lsName] = lyData;
                    }

                    return lOFiles;
                }
            }
            catch (Exception lOError) when (lOError is EndOfStreamException || lOError is IOException || lOError is InvalidDataException)
            {
                return null;
            }
        }

        // ------------------------------------------------------------------ map notes

        // One change to a page of map notes: a note that went (Gone) or came.
        public struct Note
        {
            public bool Gone;
            public int X;
            public int Y;
            public string Text;
        }

        private const int NotesPerFrame = 30;

        public static List<byte[]> EncodeNotes(byte pyPage, List<Note> pONotes)
        {
            List<byte[]> lOFrames = new List<byte[]>();

            for (int liAt = 0; liAt < pONotes.Count; liAt += NotesPerFrame)
            {
                int liFrom = liAt;
                int liCount = Math.Min(NotesPerFrame, pONotes.Count - liFrom);

                lOFrames.Add(fBuild(Msg.MapNotes, w =>
                {
                    w.Write(pyPage);
                    w.Write((byte)liCount);

                    for (int liNote = liFrom; liNote < liFrom + liCount; liNote++)
                    {
                        string lsText = pONotes[liNote].Text ?? string.Empty;

                        w.Write(pONotes[liNote].Gone);
                        w.Write((short)pONotes[liNote].X);
                        w.Write((short)pONotes[liNote].Y);
                        w.Write(lsText.Length > 60 ? lsText.Substring(0, 60) : lsText);
                    }
                }));
            }

            return lOFrames;
        }

        public static bool TryDecodeNotes(byte[] pyPayload, out byte pyPage, List<Note> pOInto)
        {
            byte lyPage = 0;
            bool lbOk = fRead(pyPayload, Msg.MapNotes, r =>
            {
                lyPage = r.ReadByte();

                int liCount = r.ReadByte();

                for (int liNote = 0; liNote < liCount; liNote++)
                    pOInto.Add(new Note { Gone = r.ReadBoolean(), X = r.ReadInt16(), Y = r.ReadInt16(), Text = r.ReadString() });
            });

            pyPage = lyPage;

            return lbOk;
        }

        // ------------------------------------------------------------------ things in flight

        // One thing in the air on the sender's machine: its own number for it, the object and where it is now.
        public struct Flight
        {
            public ushort Id;
            public ushort ObjectId;
            public float X, Y, Z;
            public byte Heading;
        }

        public const int MaxFlights = 64;

        // Everything in the air now; what is not listed has stopped.
        public static byte[] EncodeFlights(byte pyLevel, List<Flight> pOFlights)
        {
            int liCount = Math.Min(MaxFlights, pOFlights.Count);

            return fBuild(Msg.Flights, w =>
            {
                w.Write(pyLevel);
                w.Write((byte)liCount);

                for (int liAt = 0; liAt < liCount; liAt++)
                {
                    Flight lOFlight = pOFlights[liAt];

                    w.Write(lOFlight.Id);
                    w.Write(lOFlight.ObjectId);
                    w.Write(lOFlight.X);
                    w.Write(lOFlight.Y);
                    w.Write(lOFlight.Z);
                    w.Write(lOFlight.Heading);
                }
            });
        }

        public static bool TryDecodeFlights(byte[] pyPayload, out byte pyLevel, List<Flight> pOInto)
        {
            byte lyLevel = 0;
            bool lbOk = fRead(pyPayload, Msg.Flights, r =>
            {
                lyLevel = r.ReadByte();

                int liCount = r.ReadByte();

                for (int liAt = 0; liAt < liCount; liAt++)
                {
                    pOInto.Add(new Flight
                    {
                        Id = r.ReadUInt16(),
                        ObjectId = r.ReadUInt16(),
                        X = r.ReadSingle(),
                        Y = r.ReadSingle(),
                        Z = r.ReadSingle(),
                        Heading = r.ReadByte()
                    });
                }
            });

            pyLevel = lyLevel;

            return lbOk;
        }

        // ------------------------------------------------------------------ world state changed in place

        public enum StateKind : byte
        {
            Tiles = 0,
            Things = 1,
            Quests = 2,
            Variables = 3,

            // Second game: a byte of the player record that belongs to the world (quests, variables, X clocks), by offset.
            Record = 4
        }

        private const int StatesPerFrame = 350;

        // Changes as (tile index, master index or flag number; the new value packed).
        public static List<byte[]> EncodeState(StateKind peKind, byte pyLevel, List<KeyValuePair<ushort, ulong>> pOChanges)
        {
            List<byte[]> lOFrames = new List<byte[]>();

            for (int liAt = 0; liAt < pOChanges.Count; liAt += StatesPerFrame)
            {
                int liFrom = liAt;
                int liCount = Math.Min(StatesPerFrame, pOChanges.Count - liFrom);

                lOFrames.Add(fBuild(Msg.State, w =>
                {
                    w.Write((byte)peKind);
                    w.Write(pyLevel);
                    w.Write((ushort)liCount);

                    for (int liEntry = liFrom; liEntry < liFrom + liCount; liEntry++)
                    {
                        w.Write(pOChanges[liEntry].Key);
                        w.Write(pOChanges[liEntry].Value);
                    }
                }));
            }

            return lOFrames;
        }

        public static bool TryDecodeState(byte[] pyPayload, out StateKind peKind, out byte pyLevel, List<KeyValuePair<ushort, ulong>> pOInto)
        {
            byte lyKind = 0;
            byte lyLevel = 0;
            bool lbOk = fRead(pyPayload, Msg.State, r =>
            {
                lyKind = r.ReadByte();
                lyLevel = r.ReadByte();

                int liCount = r.ReadUInt16();

                for (int liEntry = 0; liEntry < liCount; liEntry++)
                    pOInto.Add(new KeyValuePair<ushort, ulong>(r.ReadUInt16(), r.ReadUInt64()));
            });

            peKind = (StateKind)lyKind;
            pyLevel = lyLevel;

            return lbOk && lyKind <= (byte)StateKind.Record;
        }

        // Client to host: this player's game opened or shut a door (by its master index).
        public static byte[] EncodeDoorUse(byte pyLevel, ushort pyId, bool pbClosed)
        {
            return fBuild(Msg.DoorUse, w =>
            {
                w.Write(pyLevel);
                w.Write(pyId);
                w.Write(pbClosed);
            });
        }

        public static bool TryDecodeDoorUse(byte[] pyPayload, out byte pyLevel, out ushort pyId, out bool pbClosed)
        {
            byte lyLevel = 0;
            ushort lyId = 0;
            bool lbClosed = false;
            bool lbOk = fRead(pyPayload, Msg.DoorUse, r =>
            {
                lyLevel = r.ReadByte();
                lyId = r.ReadUInt16();
                lbClosed = r.ReadBoolean();
            });

            pyLevel = lyLevel;
            pyId = lyId;
            pbClosed = lbClosed;

            return lbOk;
        }

        public static byte[] EncodeRevive()
        {
            return fBuild(Msg.Revive, w => { });
        }

        // Both ways: this player calls out to the other one (CoopCall); where from, the pose tells.
        public static byte[] EncodeCall()
        {
            return fBuild(Msg.Call, w => { });
        }

        // Both ways: party rest (CoopRest). Ask: the sender wants to sleep. Answer: yes, or why not. Night (host to client):
        // what the host's night was, for the client's to take over (UWCoopNight). Cancel: the asker stopped waiting.
        public enum RestKind : byte
        {
            Ask = 1,
            Answer = 2,
            Night = 3,
            Cancel = 4
        }

        public struct Rest
        {
            public RestKind Kind;
            public byte Answer;
            public bool Slept;
            public bool Interrupted;
            public sbyte FirstHours;
            public sbyte RestHours;
            public short Dream;
            public int DreamFlags;
            public int Clock;
        }

        public static byte[] EncodeRest(Rest pORest)
        {
            return fBuild(Msg.Rest, w =>
            {
                w.Write((byte)pORest.Kind);
                w.Write(pORest.Answer);
                w.Write((byte)((pORest.Slept ? 1 : 0) | (pORest.Interrupted ? 2 : 0)));
                w.Write(pORest.FirstHours);
                w.Write(pORest.RestHours);
                w.Write(pORest.Dream);
                w.Write(pORest.DreamFlags);
                w.Write(pORest.Clock);
            });
        }

        public static bool TryDecodeRest(byte[] pyPayload, out Rest pORest)
        {
            Rest lORest = default;
            bool lbOk = fRead(pyPayload, Msg.Rest, r =>
            {
                lORest.Kind = (RestKind)r.ReadByte();
                lORest.Answer = r.ReadByte();

                byte lyFlags = r.ReadByte();

                lORest.Slept = (lyFlags & 1) != 0;
                lORest.Interrupted = (lyFlags & 2) != 0;
                lORest.FirstHours = r.ReadSByte();
                lORest.RestHours = r.ReadSByte();
                lORest.Dream = r.ReadInt16();
                lORest.DreamFlags = r.ReadInt32();
                lORest.Clock = r.ReadInt32();
            });

            pORest = lORest;

            return lbOk;
        }

        // Both ways: calling the other player to the sender's side (CoopBring). Ask: come here? Answer: go, or why not.
        // Cancel: the asker stopped waiting.
        public enum BringKind : byte
        {
            Ask = 1,
            Answer = 2,
            Cancel = 3
        }

        public struct Bring
        {
            public BringKind Kind;
            public byte Answer;
        }

        public static byte[] EncodeBring(Bring pOBring)
        {
            return fBuild(Msg.Bring, w =>
            {
                w.Write((byte)pOBring.Kind);
                w.Write(pOBring.Answer);
            });
        }

        public static bool TryDecodeBring(byte[] pyPayload, out Bring pOBring)
        {
            Bring lOBring = default;
            bool lbOk = fRead(pyPayload, Msg.Bring, r =>
            {
                lOBring.Kind = (BringKind)r.ReadByte();
                lOBring.Answer = r.ReadByte();
            });

            pOBring = lOBring;

            return lbOk;
        }

        // A player's wish to change level on purpose (stairs, a pit, a teleport, a spell), held until the other player agrees
        // (CoopLevelGate). Ask: this player wants to go to level Level (index); Answer: the other player's answer (CoopLevelGate.Answer);
        // Cancel: the asking player stopped waiting.
        public enum LevelGateKind : byte
        {
            Ask = 1,
            Answer = 2,
            Cancel = 3
        }

        public struct LevelGateMessage
        {
            public LevelGateKind Kind;
            public byte Answer;
            public byte Level;
        }

        public static byte[] EncodeLevelGate(LevelGateMessage pOMessage)
        {
            return fBuild(Msg.LevelGate, w =>
            {
                w.Write((byte)pOMessage.Kind);
                w.Write(pOMessage.Answer);
                w.Write(pOMessage.Level);
            });
        }

        public static bool TryDecodeLevelGate(byte[] pyPayload, out LevelGateMessage pOMessage)
        {
            LevelGateMessage lOMessage = default;
            bool lbOk = fRead(pyPayload, Msg.LevelGate, r =>
            {
                lOMessage.Kind = (LevelGateKind)r.ReadByte();
                lOMessage.Answer = r.ReadByte();
                lOMessage.Level = r.ReadByte();
            });

            pOMessage = lOMessage;

            return lbOk;
        }

        // The co-op save (CoopSave). Host to client: the host saved into a slot (and what it called the save), the client is
        // asked to save into its own slot of that number too. Client to host: it did, or it did not.
        public enum SavedKind : byte
        {
            HostSaved = 1,
            Saved = 2,
            NotSaved = 3
        }

        public static byte[] EncodeSaved(SavedKind peKind, int piSlot, string psDescription)
        {
            return fBuild(Msg.Saved, w =>
            {
                w.Write((byte)peKind);
                w.Write((byte)piSlot);
                w.Write(psDescription ?? string.Empty);
            });
        }

        public static bool TryDecodeSaved(byte[] pyPayload, out SavedKind peKind, out int piSlot, out string psDescription)
        {
            SavedKind leKind = SavedKind.HostSaved;
            int liSlot = 0;
            string lsDescription = string.Empty;
            bool lbOk = fRead(pyPayload, Msg.Saved, r =>
            {
                leKind = (SavedKind)r.ReadByte();
                liSlot = r.ReadByte();
                lsDescription = r.ReadString();
            });

            peKind = leKind;
            piSlot = liSlot;
            psDescription = lsDescription;

            return lbOk;
        }

        // Host to client, after every greeting: the host's co-op rules, the damage dials in percent (100: the original) and
        // whether a downed player nobody revives wakes again (respawn).
        public static byte[] EncodeRules(int piDealtPercent, int piTakenPercent, bool pbRespawn)
        {
            return fBuild(Msg.Rules, w =>
            {
                w.Write((ushort)piDealtPercent);
                w.Write((ushort)piTakenPercent);
                w.Write(pbRespawn);
            });
        }

        public static bool TryDecodeRules(byte[] pyPayload, out int piDealtPercent, out int piTakenPercent, out bool pbRespawn)
        {
            int liDealt = 100;
            int liTaken = 100;
            bool lbRespawn = false;
            bool lbOk = fRead(pyPayload, Msg.Rules, r =>
            {
                liDealt = r.ReadUInt16();
                liTaken = r.ReadUInt16();
                lbRespawn = r.ReadBoolean();
            });

            piDealtPercent = liDealt;
            piTakenPercent = liTaken;
            pbRespawn = lbRespawn;

            return lbOk;
        }

        // Either way, Heal Other (CoopHealOther): the sender's healing spell went to the receiver - the hit points rolled, or a
        // full heal.
        public static byte[] EncodeHeal(int piAmount, bool pbFull)
        {
            return fBuild(Msg.Heal, w =>
            {
                w.Write((ushort)Math.Max(0, Math.Min(piAmount, ushort.MaxValue)));
                w.Write(pbFull);
            });
        }

        public static bool TryDecodeHeal(byte[] pyPayload, out int piAmount, out bool pbFull)
        {
            int liAmount = 0;
            bool lbFull = false;
            bool lbOk = fRead(pyPayload, Msg.Heal, r =>
            {
                liAmount = r.ReadUInt16();
                lbFull = r.ReadBoolean();
            });

            piAmount = liAmount;
            pbFull = lbFull;

            return lbOk;
        }

        // Either way, the sender's swing, shot or cast began (CoopAvatar plays the figure's attack): 0 a slash, 1 a bash, 2 a stab, 3 a missile
        // launched, 4 a spell cast.
        public static byte[] EncodeSwing(byte pyKind)
        {
            return fBuild(Msg.Swing, w => w.Write(pyKind));
        }

        public static bool TryDecodeSwing(byte[] pyPayload, out byte pyKind)
        {
            byte lyKind = 0;
            bool lbOk = fRead(pyPayload, Msg.Swing, r => lyKind = r.ReadByte());

            pyKind = lyKind;

            return lbOk && lyKind <= 4;
        }

        // Either way, the paperdoll inspection (CoopInspect): Ask - show me your gear; Piece - one piece (index of count) of the
        // answer, a picture of the sender's figure and the lines under it, in pieces to fit the frame.
        public enum InspectKind : byte
        {
            Ask = 0,
            Piece = 1
        }

        public const int InspectPieceBytes = 3500;

        public static byte[] EncodeInspect(InspectKind peKind, byte pyIndex, byte pyCount, byte[] pyData, int piOffset, int piLength)
        {
            return fBuild(Msg.Inspect, w =>
            {
                w.Write((byte)peKind);
                w.Write(pyIndex);
                w.Write(pyCount);
                w.Write((ushort)piLength);

                if (piLength > 0)
                    w.Write(pyData, piOffset, piLength);
            });
        }

        public static bool TryDecodeInspect(byte[] pyPayload, out InspectKind peKind, out byte pyIndex, out byte pyCount, out byte[] pyData)
        {
            InspectKind leKind = InspectKind.Ask;
            byte lyIndex = 0;
            byte lyCount = 0;
            byte[] lyData = null;
            bool lbOk = fRead(pyPayload, Msg.Inspect, r =>
            {
                leKind = (InspectKind)r.ReadByte();
                lyIndex = r.ReadByte();
                lyCount = r.ReadByte();
                int liLength = r.ReadUInt16();

                if (liLength > InspectPieceBytes)
                    throw new ArgumentException("piece too long");

                lyData = liLength > 0 ? r.ReadBytes(liLength) : new byte[0];

                if (lyData.Length != liLength)
                    throw new EndOfStreamException();
            });

            peKind = leKind;
            pyIndex = lyIndex;
            pyCount = lyCount;
            pyData = lyData;

            return lbOk && leKind <= InspectKind.Piece && (leKind == InspectKind.Ask || (lyCount > 0 && lyIndex < lyCount));
        }

        // Either way, a frame of the sender's voice (CoopVoice): a sequence number and 20 ms of Opus (16 kHz, mono).
        public static byte[] EncodeVoice(ushort puSequence, byte[] pyOpus, int piLength)
        {
            return fBuild(Msg.Voice, w =>
            {
                w.Write(puSequence);
                w.Write((ushort)piLength);
                w.Write(pyOpus, 0, piLength);
            });
        }

        public static bool TryDecodeVoice(byte[] pyPayload, out ushort puSequence, out byte[] pyOpus)
        {
            ushort luSequence = 0;
            byte[] lyOpus = null;
            bool lbOk = fRead(pyPayload, Msg.Voice, r =>
            {
                luSequence = r.ReadUInt16();
                int liLength = r.ReadUInt16();

                lyOpus = liLength > 0 && liLength <= 1275 ? r.ReadBytes(liLength) : null;
            });

            puSequence = luSequence;
            pyOpus = lyOpus;

            return lbOk && lyOpus != null && lyOpus.Length > 0;
        }

        // Host to client, the whole party down (CoopWipe): back to the co-op save in this slot (both load their own), or the
        // game's death for both.
        public enum WipeKind : byte
        {
            Load = 1,
            Die = 2
        }

        public static byte[] EncodeWipe(WipeKind peKind, int piSlot)
        {
            return fBuild(Msg.Wipe, w =>
            {
                w.Write((byte)peKind);
                w.Write((byte)piSlot);
            });
        }

        public static bool TryDecodeWipe(byte[] pyPayload, out WipeKind peKind, out int piSlot)
        {
            WipeKind leKind = WipeKind.Die;
            int liSlot = 0;
            bool lbOk = fRead(pyPayload, Msg.Wipe, r =>
            {
                leKind = (WipeKind)r.ReadByte();
                liSlot = r.ReadByte();
            });

            peKind = leKind;
            piSlot = liSlot;

            return lbOk;
        }

        // Second game, both ways: this player was put in jail (the other is told; the host also calms its guards for a client).
        public static byte[] EncodeJailed()
        {
            return fBuild(Msg.Jailed, w => { });
        }

        // Both ways: what a conversation that just ended on the sender's machine changed - the conversation's memory and,
        // with a partner, what it wrote into the partner and what the partner carries now (CoopTalk).
        public sealed class Talked
        {
            public const int MaxMemory = 1000;
            public const int MaxContents = 60;

            public byte Level;
            public ushort Slot;
            public ushort[] Memory;

            // The partner by its mobile index; 0: a conversation without one (a talking door).
            public ushort Npc;
            public byte Attitude;
            public byte Goal;
            public byte GTarg;
            public byte HitPoints;
            public byte HomeX;
            public byte HomeY;
            public bool TalkedTo;
            public bool Ally;
            public bool Hungry;
            public bool LootSpawned;
            public bool Teleports;
            public byte TeleportX;
            public byte TeleportY;

            // The partner's things (top of the chain first), each in the original's 8-byte object record; null: not sent.
            public List<byte[]> Contents;
        }

        public static byte[] EncodeTalked(Talked pOTalked)
        {
            return fBuild(Msg.Talked, w =>
            {
                w.Write(pOTalked.Level);
                w.Write(pOTalked.Slot);

                int liWords = pOTalked.Memory != null ? Math.Min(pOTalked.Memory.Length, Talked.MaxMemory) : 0;

                w.Write((ushort)liWords);

                for (int liAt = 0; liAt < liWords; liAt++)
                    w.Write(pOTalked.Memory[liAt]);

                w.Write(pOTalked.Npc);

                if (pOTalked.Npc == 0)
                    return;

                w.Write(pOTalked.Attitude);
                w.Write(pOTalked.Goal);
                w.Write(pOTalked.GTarg);
                w.Write(pOTalked.HitPoints);
                w.Write(pOTalked.HomeX);
                w.Write(pOTalked.HomeY);
                w.Write((byte)((pOTalked.TalkedTo ? 1 : 0) | (pOTalked.Ally ? 2 : 0) | (pOTalked.Hungry ? 4 : 0) | (pOTalked.LootSpawned ? 8 : 0)
                    | (pOTalked.Teleports ? 16 : 0)));
                w.Write(pOTalked.TeleportX);
                w.Write(pOTalked.TeleportY);

                int liThings = pOTalked.Contents != null ? Math.Min(pOTalked.Contents.Count, Talked.MaxContents) : -1;

                w.Write((short)liThings);

                for (int liAt = 0; liAt < liThings; liAt++)
                    w.Write(pOTalked.Contents[liAt], 0, 8);
            });
        }

        public static bool TryDecodeTalked(byte[] pyPayload, out Talked pOTalked)
        {
            Talked lOTalked = new Talked();
            bool lbOk = fRead(pyPayload, Msg.Talked, r =>
            {
                lOTalked.Level = r.ReadByte();
                lOTalked.Slot = r.ReadUInt16();

                int liWords = r.ReadUInt16();

                lOTalked.Memory = new ushort[liWords];

                for (int liAt = 0; liAt < liWords; liAt++)
                    lOTalked.Memory[liAt] = r.ReadUInt16();

                lOTalked.Npc = r.ReadUInt16();

                if (lOTalked.Npc == 0)
                    return;

                lOTalked.Attitude = r.ReadByte();
                lOTalked.Goal = r.ReadByte();
                lOTalked.GTarg = r.ReadByte();
                lOTalked.HitPoints = r.ReadByte();
                lOTalked.HomeX = r.ReadByte();
                lOTalked.HomeY = r.ReadByte();

                byte lyBits = r.ReadByte();

                lOTalked.TalkedTo = (lyBits & 1) != 0;
                lOTalked.Ally = (lyBits & 2) != 0;
                lOTalked.Hungry = (lyBits & 4) != 0;
                lOTalked.LootSpawned = (lyBits & 8) != 0;
                lOTalked.Teleports = (lyBits & 16) != 0;
                lOTalked.TeleportX = r.ReadByte();
                lOTalked.TeleportY = r.ReadByte();

                int liThings = r.ReadInt16();

                if (liThings < 0)
                    return;

                lOTalked.Contents = new List<byte[]>();

                for (int liAt = 0; liAt < liThings; liAt++)
                    lOTalked.Contents.Add(r.ReadBytes(8));
            });

            pOTalked = lbOk ? lOTalked : null;

            return lbOk;
        }

        // Both ways: how the sender wants to be seen (CoopLook).
        public static byte[] EncodeLook(CoopLook pOLook)
        {
            return fBuild(Msg.Look, w => w.Write(pOLook.Encode()));
        }

        public static bool TryDecodeLook(byte[] pyPayload, out CoopLook pOLook)
        {
            byte[] lyBytes = null;
            bool lbOk = fRead(pyPayload, Msg.Look, r => lyBytes = r.ReadBytes(CoopLook.Bytes));

            pOLook = lbOk ? CoopLook.Read(lyBytes, 0) : null;

            return pOLook != null;
        }

        public static byte[] EncodeKillReward(KillReward pOReward)
        {
            return fBuild(Msg.KillReward, w =>
            {
                w.Write(pOReward.ObjectId);
                w.Write(pOReward.Strong);
                w.Write(pOReward.DungeonLevel);
            });
        }

        public static bool TryDecodeKillReward(byte[] pyPayload, out KillReward pOReward)
        {
            KillReward lOReward = default;
            bool lbOk = fRead(pyPayload, Msg.KillReward, r =>
            {
                lOReward.ObjectId = r.ReadUInt16();
                lOReward.Strong = r.ReadBoolean();
                lOReward.DungeonLevel = r.ReadByte();
            });

            pOReward = lOReward;

            return lbOk;
        }

        public static byte[] EncodeChat(string psText)
        {
            return fBuild(Msg.Chat, w => w.Write(psText ?? string.Empty));
        }

        public static bool TryDecodeChat(byte[] pyPayload, out string psText)
        {
            string lsText = string.Empty;
            bool lbOk = fRead(pyPayload, Msg.Chat, r => lsText = r.ReadString());

            psText = lsText;

            return lbOk;
        }

        public static byte[] EncodeBye()
        {
            return fBuild(Msg.Bye, w => { });
        }

        // Host to client: this creature's blow lands on you; resolve it with your own character.
        public static byte[] EncodeStrike(Strike pOStrike)
        {
            return fBuild(Msg.StrikeYou, w =>
            {
                w.Write(pOStrike.Creature);
                w.Write(pOStrike.Attack);
                w.Write(pOStrike.Charge);
                w.Write(pOStrike.Flank);
                w.Write(pOStrike.Ninth);
            });
        }

        public static bool TryDecodeStrike(byte[] pyPayload, out Strike pOStrike)
        {
            Strike lOStrike = default;
            bool lbOk = fRead(pyPayload, Msg.StrikeYou, r =>
            {
                lOStrike.Creature = r.ReadByte();
                lOStrike.Attack = r.ReadByte();
                lOStrike.Charge = r.ReadInt16();
                lOStrike.Flank = r.ReadInt16();
                lOStrike.Ninth = r.ReadByte();
            });

            pOStrike = lOStrike;

            return lbOk;
        }

        // Client to host: the client's game took this object (net id) out of the world.
        public static byte[] EncodeTaken(byte pyLevel, ushort pyId)
        {
            return fBuild(Msg.Taken, w =>
            {
                w.Write(pyLevel);
                w.Write(pyId);
            });
        }

        public static bool TryDecodeTaken(byte[] pyPayload, out byte pyLevel, out ushort pyId)
        {
            byte lyLevel = 0;
            ushort lyId = 0;
            bool lbOk = fRead(pyPayload, Msg.Taken, r =>
            {
                lyLevel = r.ReadByte();
                lyId = r.ReadUInt16();
            });

            pyLevel = lyLevel;
            pyId = lyId;

            return lbOk;
        }

        public static byte[] EncodePlaced(PlacedObject pOPlaced)
        {
            return fBuild(Msg.Placed, w =>
            {
                w.Write(pOPlaced.Level);
                w.Write(pOPlaced.Record, 0, 8);
                w.Write(pOPlaced.TileX);
                w.Write(pOPlaced.TileY);
                w.Write(pOPlaced.XPos);
                w.Write(pOPlaced.YPos);
                w.Write(pOPlaced.ZPos);
            });
        }

        public static bool TryDecodePlaced(byte[] pyPayload, out PlacedObject pOPlaced)
        {
            PlacedObject lOPlaced = default;
            bool lbOk = fRead(pyPayload, Msg.Placed, r =>
            {
                lOPlaced.Level = r.ReadByte();
                lOPlaced.Record = r.ReadBytes(8);

                if (lOPlaced.Record.Length != 8)
                    throw new EndOfStreamException();

                lOPlaced.TileX = r.ReadByte();
                lOPlaced.TileY = r.ReadByte();
                lOPlaced.XPos = r.ReadUInt16();
                lOPlaced.YPos = r.ReadUInt16();
                lOPlaced.ZPos = r.ReadUInt16();
            });

            pOPlaced = lOPlaced;

            return lbOk;
        }

        // Door states by master index: 1 = shut or shutting, 0 = open or opening.
        public static byte[] EncodeDoors(byte pyLevel, List<KeyValuePair<ushort, byte>> pODoors)
        {
            return fBuild(Msg.Doors, w =>
            {
                w.Write(pyLevel);
                w.Write((ushort)pODoors.Count);

                foreach (KeyValuePair<ushort, byte> lODoor in pODoors)
                {
                    w.Write(lODoor.Key);
                    w.Write(lODoor.Value);
                }
            });
        }

        public static bool TryDecodeDoors(byte[] pyPayload, out byte pyLevel, List<KeyValuePair<ushort, byte>> pOInto)
        {
            byte lyLevel = 0;
            bool lbOk = fRead(pyPayload, Msg.Doors, r =>
            {
                lyLevel = r.ReadByte();

                int liCount = r.ReadUInt16();

                for (int liAt = 0; liAt < liCount; liAt++)
                    pOInto.Add(new KeyValuePair<ushort, byte>(r.ReadUInt16(), r.ReadByte()));
            });

            pyLevel = lyLevel;

            return lbOk;
        }

        // Host to client: this creature's missile or spell missile flies at you; launch it from your copy.
        public static byte[] EncodeLaunch(Launch pOLaunch)
        {
            return fBuild(Msg.LaunchAtYou, w =>
            {
                w.Write(pOLaunch.Creature);
                w.Write(pOLaunch.ObjectId);
                w.Write(pOLaunch.DamageType);
                w.Write(pOLaunch.Pitch);
                w.Write(pOLaunch.Sound);
            });
        }

        public static bool TryDecodeLaunch(byte[] pyPayload, out Launch pOLaunch)
        {
            Launch lOLaunch = default;
            bool lbOk = fRead(pyPayload, Msg.LaunchAtYou, r =>
            {
                lOLaunch.Creature = r.ReadByte();
                lOLaunch.ObjectId = r.ReadUInt16();
                lOLaunch.DamageType = r.ReadByte();
                lOLaunch.Pitch = r.ReadInt16();
                lOLaunch.Sound = r.ReadUInt16();
            });

            pOLaunch = lOLaunch;

            return lbOk;
        }

        // Client to host: my blow on this creature did this much.
        public static byte[] EncodeDamage(Damage pODamage)
        {
            return fBuild(Msg.DamageCreature, w =>
            {
                w.Write(pODamage.Creature);
                w.Write(pODamage.Amount);
                w.Write(pODamage.Type);
            });
        }

        public static bool TryDecodeDamage(byte[] pyPayload, out Damage pODamage)
        {
            Damage lODamage = default;
            bool lbOk = fRead(pyPayload, Msg.DamageCreature, r =>
            {
                lODamage.Creature = r.ReadByte();
                lODamage.Amount = r.ReadUInt16();
                lODamage.Type = r.ReadByte();
            });

            pODamage = lODamage;

            return lbOk;
        }

        // Client to host: my blow on this thing of the world (a door, a barrel) did this much.
        public static byte[] EncodeDamageObject(byte pyLevel, ushort pyId, ushort pyAmount, byte pyType)
        {
            return fBuild(Msg.DamageObject, w =>
            {
                w.Write(pyLevel);
                w.Write(pyId);
                w.Write(pyAmount);
                w.Write(pyType);
            });
        }

        public static bool TryDecodeDamageObject(byte[] pyPayload, out byte pyLevel, out ushort pyId, out ushort pyAmount, out byte pyType)
        {
            byte lyLevel = 0;
            ushort lyId = 0;
            ushort lyAmount = 0;
            byte lyType = 0;
            bool lbOk = fRead(pyPayload, Msg.DamageObject, r =>
            {
                lyLevel = r.ReadByte();
                lyId = r.ReadUInt16();
                lyAmount = r.ReadUInt16();
                lyType = r.ReadByte();
            });

            pyLevel = lyLevel;
            pyId = lyId;
            pyAmount = lyAmount;
            pyType = lyType;

            return lbOk;
        }

        // Entries are CreatureEntrySize bytes each; split into frames that fit MaxFrame.
        public static List<byte[]> EncodeCreatures(byte pyLevel, uint puTick, List<byte[]> pOEntries)
        {
            List<byte[]> lOFrames = new List<byte[]>();

            for (int liFrom = 0; liFrom < pOEntries.Count; liFrom += CreaturesPerFrame)
            {
                int liCount = Math.Min(CreaturesPerFrame, pOEntries.Count - liFrom);
                int liStart = liFrom;

                lOFrames.Add(fBuild(Msg.Creatures, w =>
                {
                    w.Write(pyLevel);
                    w.Write(puTick);
                    w.Write((byte)liCount);

                    for (int liAt = 0; liAt < liCount; liAt++)
                        w.Write(pOEntries[liStart + liAt], 0, CreatureEntrySize);
                }));
            }

            return lOFrames;
        }

        public static bool TryDecodeCreatures(byte[] pyPayload, out byte pyLevel, out uint puTick, List<byte[]> pOInto)
        {
            byte lyLevel = 0;
            uint luTick = 0;
            bool lbOk = fRead(pyPayload, Msg.Creatures, r =>
            {
                lyLevel = r.ReadByte();
                luTick = r.ReadUInt32();

                int liCount = r.ReadByte();

                for (int liAt = 0; liAt < liCount; liAt++)
                {
                    byte[] lyEntry = r.ReadBytes(CreatureEntrySize);

                    if (lyEntry.Length != CreatureEntrySize)
                        throw new EndOfStreamException();

                    pOInto.Add(lyEntry);
                }
            });

            pyLevel = lyLevel;
            puTick = luTick;

            return lbOk;
        }

        public static List<byte[]> EncodeWorld(byte pyLevel, uint puTick, List<byte[]> pOEntries)
        {
            List<byte[]> lOFrames = new List<byte[]>();
            int liFrom = 0;

            while (liFrom < pOEntries.Count)
            {
                int liBytes = 0;
                int liTo = liFrom;

                while (liTo < pOEntries.Count && liBytes + 1 + pOEntries[liTo].Length <= WorldFrameBytes)
                {
                    liBytes += 1 + pOEntries[liTo].Length;
                    liTo++;
                }

                int liStart = liFrom;
                int liEnd = liTo;

                lOFrames.Add(fBuild(Msg.World, w =>
                {
                    w.Write(pyLevel);
                    w.Write(puTick);
                    w.Write((ushort)(liEnd - liStart));

                    for (int liAt = liStart; liAt < liEnd; liAt++)
                    {
                        w.Write((byte)pOEntries[liAt].Length);
                        w.Write(pOEntries[liAt]);
                    }
                }));

                liFrom = liTo;
            }

            return lOFrames;
        }

        public static bool TryDecodeWorld(byte[] pyPayload, out byte pyLevel, out uint puTick, List<byte[]> pOInto)
        {
            byte lyLevel = 0;
            uint luTick = 0;
            bool lbOk = fRead(pyPayload, Msg.World, r =>
            {
                lyLevel = r.ReadByte();
                luTick = r.ReadUInt32();

                int liCount = r.ReadUInt16();

                for (int liAt = 0; liAt < liCount; liAt++)
                {
                    int liLength = r.ReadByte();
                    byte[] lyEntry = r.ReadBytes(liLength);

                    if (lyEntry.Length != liLength)
                        throw new EndOfStreamException();

                    pOInto.Add(lyEntry);
                }
            });

            pyLevel = lyLevel;
            puTick = luTick;

            return lbOk;
        }

        // One hash per chunk of static slots.
        public static byte[] EncodeWorldCheck(byte pyLevel, uint puTick, List<uint> pOChunks)
        {
            return fBuild(Msg.WorldCheck, w =>
            {
                w.Write(pyLevel);
                w.Write(puTick);
                w.Write((byte)pOChunks.Count);

                foreach (uint luChunk in pOChunks)
                    w.Write(luChunk);
            });
        }

        public static bool TryDecodeWorldCheck(byte[] pyPayload, out byte pyLevel, out uint puTick, List<uint> pOInto)
        {
            byte lyLevel = 0;
            uint luTick = 0;
            bool lbOk = fRead(pyPayload, Msg.WorldCheck, r =>
            {
                lyLevel = r.ReadByte();
                luTick = r.ReadUInt32();

                int liCount = r.ReadByte();

                for (int liAt = 0; liAt < liCount; liAt++)
                    pOInto.Add(r.ReadUInt32());
            });

            pyLevel = lyLevel;
            puTick = luTick;

            return lbOk;
        }

        // One checksum per creature index, to prove the client's records match the host's.
        public static byte[] EncodeCheck(byte pyLevel, uint puTick, List<KeyValuePair<byte, uint>> pOChecks)
        {
            return fBuild(Msg.CreatureCheck, w =>
            {
                w.Write(pyLevel);
                w.Write(puTick);
                w.Write((byte)pOChecks.Count);

                foreach (KeyValuePair<byte, uint> lOCheck in pOChecks)
                {
                    w.Write(lOCheck.Key);
                    w.Write(lOCheck.Value);
                }
            });
        }

        public static bool TryDecodeCheck(byte[] pyPayload, out byte pyLevel, out uint puTick, List<KeyValuePair<byte, uint>> pOInto)
        {
            byte lyLevel = 0;
            uint luTick = 0;
            bool lbOk = fRead(pyPayload, Msg.CreatureCheck, r =>
            {
                lyLevel = r.ReadByte();
                luTick = r.ReadUInt32();

                int liCount = r.ReadByte();

                for (int liAt = 0; liAt < liCount; liAt++)
                    pOInto.Add(new KeyValuePair<byte, uint>(r.ReadByte(), r.ReadUInt32()));
            });

            pyLevel = lyLevel;
            puTick = luTick;

            return lbOk;
        }

        private static byte[] fBuild(Msg peType, Action<BinaryWriter> pFWrite)
        {
            using (MemoryStream lOStream = new MemoryStream(64))
            using (BinaryWriter lOWriter = new BinaryWriter(lOStream, Encoding.UTF8))
            {
                lOWriter.Write((byte)peType);
                pFWrite(lOWriter);
                lOWriter.Flush();

                return lOStream.ToArray();
            }
        }

        private static bool fRead(byte[] pyPayload, Msg peType, Action<BinaryReader> pFRead)
        {
            if (pyPayload == null || pyPayload.Length == 0 || (Msg)pyPayload[0] != peType)
                return false;

            try
            {
                using (MemoryStream lOStream = new MemoryStream(pyPayload, 1, pyPayload.Length - 1, false))
                using (BinaryReader lOReader = new BinaryReader(lOStream, Encoding.UTF8))
                {
                    pFRead(lOReader);
                }

                return true;
            }
            catch (Exception lOError) when (lOError is EndOfStreamException || lOError is IOException || lOError is ArgumentException)
            {
                return false;
            }
        }
    }
}
