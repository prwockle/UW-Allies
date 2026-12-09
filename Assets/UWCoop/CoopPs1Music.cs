using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using UnityEngine;

namespace UWCoop
{
    // THE PLAYSTATION DISC'S MUSIC (per user 2026-12-08: "extract the ... music from the PS1 version"). The game's music is
    // sequenced, not recorded: AVATAR's entry 0 is a VAB (Sony's instrument bank: 53 programs, 137 tones, a 4-bit ADPCM sample
    // to each tone), entry 1 its 63 samples, and entry 2 a bank of 40 sequences ('pQES', a MIDI-like stream: note on/off,
    // program change, volume, pan, pitch bend, tempo) of which the first 25 are the sound effects and the rest the music. The
    // CD's tracks 2 and 3 hold two long pieces more (track 4 is silence) - not read here.
    //
    // THE PIECES ARE THE PC GAME'S, arranged anew: the pitch content of the nine long ones matches one of the first game's
    // pieces (correlation 0.89-0.999) and the lengths agree to a second, so each plays where its PC namesake would (the
    // recordings of the port: the piece's file number, UWMusicRecordings).
    //
    // This renders them as the SPU would, near enough: each note starts the tone's sample at the pitch of the note (the sample
    // rate 44100 at the tone's centre note), its ADSR envelope (the SPU's own formulas), the volumes and pans of tone, program,
    // channel and velocity, the pitch wheel (two semitones) - and a small reverb the SPU's own is a stand-in for. The result is
    // written once per disc as 16-bit stereo WAV files in the PS1Music folder of the user folder and offered to the music
    // player as its recordings (only in co-op launches that ask for it: -coop-ps1-music).
    public static class CoopPs1Music
    {
        public const int Rate = 44100;

        // The bank's sequences and the first game's pieces they are (by pitch content and length).
        private static readonly int[] SequenceOf = { 25, 26, 27, 28, 29, 30, 31, 32, 33 };
        private static readonly string[] PieceOf = { "02", "03", "04", "06", "10", "11", "05", "07", "15" };

        private const int BankEntry = 0;
        private const int SamplesEntry = 1;
        private const int SequencesEntry = 2;

        private sealed class Tone
        {
            public int Volume, Pan, Center, Shift, Min, Max, Vag;
            public int Attack, Decay, Sustain;
            public ushort Adsr1, Adsr2;
        }

        private sealed class ProgramData
        {
            public int Volume, Pan;
            public readonly List<Tone> Tones = new List<Tone>();
        }

        private sealed class Vag
        {
            public short[] Pcm;
            public int Loop = -1;
        }

        private sealed class Bank
        {
            public readonly ProgramData[] Programs = new ProgramData[128];
            public Vag[] Vags;
            public int Master;
        }

        private struct SeqEvent
        {
            public long Tick;
            public byte Kind; // 0x90 on (velocity 0 = off), 0x80 off, 0xB0 controller, 0xC0 program, 0xE0 bend, 1 tempo, 2 end
            public byte Channel;
            public byte A;
            public byte B;
            public int Value;
        }

        // Asked for by -coop-ps1-music.
        public static bool Wanted;

        // The sequences that are no piece of the first game's list and are long enough to stand on their own (36: a slow piece of one
        // instrument, 61 s; 39: a full piece with a loop, 47 s), by the names of their files. The short ones (34, 35, 37, 38: three to
        // seven seconds each) are jingles and left out.
        private static readonly int[] ExtraSequences = { 36, 39 };
        private static readonly string[] ExtraNames = { "s36", "s39" };

        // The pieces the game asks for as "a level's piece" (the themes 2-4: UW02-UW04, which the port picks at random whenever a
        // piece ends) - the extras and the CD's tracks take their turns among them.
        private static readonly string[] LevelPieces = { "02", "03", "04" };

        private static readonly System.Random mORandom = new System.Random();
        private static string msLastLevelPiece;

        // The file of a first-game piece ("02" for UW02.XMI) rendered from the disc, null where the music is not asked for, the
        // second game runs or the piece is not (yet) there. A level's piece (02-04) is any of those and the extras (the sequences
        // 36 and 39, the CD's tracks), never the one that played last.
        public static string Find(string psPiece)
        {
            if (!Wanted || msFolder == null || CoopGame.IsUw2 || string.IsNullOrEmpty(psPiece))
                return null;

            string lsFile = Array.IndexOf(LevelPieces, psPiece) >= 0 ? fLevelPiece() : Path.Combine(msFolder, psPiece + ".wav");

            if (lsFile == null || !File.Exists(lsFile))
                return null;

            Picks++;
            Debug.Log("[Coop] music: UW" + psPiece + " plays the disc's " + Path.GetFileName(lsFile));

            return lsFile;
        }

        // How many times a piece of the disc was chosen (the tests count them).
        public static int Picks;

        private static string fLevelPiece()
        {
            List<string> lOPool = new List<string>();

            foreach (string lsName in LevelPieces)
                fAddIfThere(lOPool, Path.Combine(msFolder, lsName + ".wav"));

            foreach (string lsName in ExtraNames)
                fAddIfThere(lOPool, Path.Combine(msFolder, lsName + ".wav"));

            try
            {
                foreach (string lsTrack in Directory.GetFiles(msFolder, "cd*.wav"))
                {
                    if (lsTrack.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                        fAddIfThere(lOPool, lsTrack);
                }
            }
            catch (Exception)
            {
            }

            if (lOPool.Count == 0)
                return null;

            if (lOPool.Count > 1 && msLastLevelPiece != null)
                lOPool.Remove(msLastLevelPiece);

            msLastLevelPiece = lOPool[mORandom.Next(lOPool.Count)];

            return msLastLevelPiece;
        }

        private static void fAddIfThere(List<string> pOPool, string psFile)
        {
            if (File.Exists(psFile) && new FileInfo(psFile).Length > 1000)
                pOPool.Add(psFile);
        }

        private static Thread msOThread;
        private static volatile int miDone;
        private static volatile string msFolder;
        private static volatile bool mbRunning;

        // The folder the pieces are written to (null until rendering began).
        public static string Folder => msFolder;

        public static int PiecesReady => miDone;

        public static int PieceCount => PieceOf.Length + ExtraNames.Length;

        public static bool Running => mbRunning;

        // The folder of the user folder the files go to.
        public static string OutputFolder()
        {
            string lsFolder = UWUserFolder.Combine("PS1Music");

            return string.IsNullOrEmpty(lsFolder) ? null : Path.Combine(lsFolder, "UW1");
        }

        // Starts rendering what is not yet written, in the background (a minute at most the first time, nothing after).
        public static void Start()
        {
            if (mbRunning || msOThread != null || !CoopPs1.Available)
                return;

            string lsFolder = OutputFolder();

            if (lsFolder == null)
                return;

            Directory.CreateDirectory(lsFolder);
            msFolder = lsFolder;
            mbRunning = true;
            msOThread = new Thread(() => fRun(lsFolder)) { IsBackground = true, Name = "Coop PS1 music" };
            msOThread.Start();
        }

        private static void fRun(string psFolder)
        {
            try
            {
                byte[] lyArchive = CoopPs1.Archive;
                Bank lOBank = null;
                System.Diagnostics.Stopwatch lOWatch = System.Diagnostics.Stopwatch.StartNew();
                int liRendered = 0;

                // The sequences: the nine that are a piece of the first game's list, then the extras.
                for (int liPiece = 0; liPiece < PieceOf.Length + ExtraNames.Length; liPiece++)
                {
                    bool lbExtra = liPiece >= PieceOf.Length;
                    string lsName = lbExtra ? ExtraNames[liPiece - PieceOf.Length] : PieceOf[liPiece];
                    int liSequence = lbExtra ? ExtraSequences[liPiece - PieceOf.Length] : SequenceOf[liPiece];
                    string lsFile = Path.Combine(psFolder, lsName + ".wav");

                    if (File.Exists(lsFile) && new FileInfo(lsFile).Length > 1000)
                    {
                        miDone++;

                        continue;
                    }

                    if (lOBank == null)
                        lOBank = fReadBank(lyArchive);

                    if (lOBank == null)
                        break;

                    float[][] lfAudio = fRenderSequence(lyArchive, lOBank, liSequence);

                    if (lfAudio == null)
                        continue;

                    // Written under another name and renamed: a half-written piece is never played.
                    string lsTemp = lsFile + ".part";

                    fWriteWave(lsTemp, lfAudio[0], lfAudio[1]);
                    fPublish(lsTemp, lsFile);
                    miDone++;
                    liRendered++;
                }

                // The CD's audio tracks (the long recorded pieces; a silent one is left out).
                foreach (CoopPs1.AudioTrack lOTrack in CoopPs1.AudioTracks())
                {
                    string lsFile = Path.Combine(psFolder, "cd" + lOTrack.Number + ".wav");

                    if (File.Exists(lsFile) && new FileInfo(lsFile).Length > 1000)
                    {
                        miDone++;

                        continue;
                    }

                    string lsTemp = lsFile + ".part";

                    if (!fWriteTrack(lOTrack, lsTemp))
                        continue;

                    fPublish(lsTemp, lsFile);
                    miDone++;
                    liRendered++;
                }

                Debug.Log("[Coop] the PlayStation disc's music: " + miDone + " pieces in " + psFolder + " (" + liRendered + " made now in "
                    + (lOWatch.ElapsedMilliseconds / 1000) + " s)");
            }
            catch (Exception lOProblem)
            {
                Debug.LogWarning("[Coop] the PlayStation disc's music could not be rendered: " + lOProblem.Message);
            }
            finally
            {
                mbRunning = false;
            }
        }

        private static void fPublish(string psTemp, string psFile)
        {
            if (File.Exists(psFile))
                File.Delete(psFile);

            File.Move(psTemp, psFile);
        }

        // A CD audio track as a WAV file: its sound from the end of the pause to the last sound (and half a second more); false for a
        // track of silence.
        private static bool fWriteTrack(CoopPs1.AudioTrack pOTrack, string psTemp)
        {
            if (pOTrack.Length <= 0 || pOTrack.Length > 400L * 1000 * 1000)
                return false;

            byte[] lyData = new byte[pOTrack.Length];
            int liRead = 0;

            using (FileStream lOIn = new FileStream(pOTrack.Source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                lOIn.Seek(pOTrack.Offset, SeekOrigin.Begin);

                while (liRead < lyData.Length)
                {
                    int liGot = lOIn.Read(lyData, liRead, lyData.Length - liRead);

                    if (liGot <= 0)
                        break;

                    liRead += liGot;
                }
            }

            int liLength = liRead / 4 * 4;
            int liLast = -1;
            int liLoud = 0;

            for (int liAt = 0; liAt + 1 < liLength; liAt += 2)
            {
                int liSample = (short)(lyData[liAt] | (lyData[liAt + 1] << 8));

                if (liSample > 16 || liSample < -16)
                {
                    liLast = liAt;
                    liLoud++;
                }
            }

            if (liLoud < 1000)
                return false;

            // Half a second of what follows the last sound, no more.
            liLength = Math.Min(liLength, ((liLast + 88200) / 4) * 4);

            using (FileStream lOFile = new FileStream(psTemp, FileMode.Create, FileAccess.Write))
            using (BinaryWriter lOWriter = new BinaryWriter(lOFile))
            {
                lOWriter.Write(new[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' });
                lOWriter.Write(36 + liLength);
                lOWriter.Write(new[] { (byte)'W', (byte)'A', (byte)'V', (byte)'E', (byte)'f', (byte)'m', (byte)'t', (byte)' ' });
                lOWriter.Write(16);
                lOWriter.Write((short)1);
                lOWriter.Write((short)2);
                lOWriter.Write(Rate);
                lOWriter.Write(Rate * 4);
                lOWriter.Write((short)4);
                lOWriter.Write((short)16);
                lOWriter.Write(new[] { (byte)'d', (byte)'a', (byte)'t', (byte)'a' });
                lOWriter.Write(liLength);
                lOWriter.Write(lyData, 0, liLength);
            }

            return true;
        }

        // ------------------------------------------------------------------ the bank

        private static ushort fU16(byte[] pyData, int piAt)
        {
            return (ushort)(pyData[piAt] | (pyData[piAt + 1] << 8));
        }

        private static int fI32(byte[] pyData, int piAt)
        {
            return pyData[piAt] | (pyData[piAt + 1] << 8) | (pyData[piAt + 2] << 16) | (pyData[piAt + 3] << 24);
        }

        private static Bank fReadBank(byte[] pyArchive)
        {
            if (!CoopPs1.Entry(BankEntry, out int liAt, out int liSize) || !CoopPs1.Entry(SamplesEntry, out int liSampleAt, out int liSampleSize))
                return null;

            // 'pBAV': the version, an id, the size; programs, tones and samples counted at 18, 20 and 22; the master volume at 24.
            if (pyArchive[liAt] != (byte)'p' || pyArchive[liAt + 1] != (byte)'B' || pyArchive[liAt + 2] != (byte)'A' || pyArchive[liAt + 3] != (byte)'V')
                return null;

            int liPrograms = fU16(pyArchive, liAt + 18);
            int liSamples = fU16(pyArchive, liAt + 22);
            Bank lOBank = new Bank { Master = pyArchive[liAt + 24] };
            int liToneBase = liAt + 32 + (128 * 16);
            int liSizesAt = liToneBase + (liPrograms * 16 * 32);
            List<int> lOHaving = new List<int>();

            for (int liProgram = 0; liProgram < 128; liProgram++)
            {
                int liFrom = liAt + 32 + (liProgram * 16);

                lOBank.Programs[liProgram] = new ProgramData { Volume = pyArchive[liFrom + 1], Pan = pyArchive[liFrom + 4] };

                if (pyArchive[liFrom] > 0)
                    lOHaving.Add(liProgram);
            }

            // The tone blocks belong, 16 to a block, to the programs that have tones, in order.
            for (int liBlock = 0; liBlock < Math.Min(liPrograms, lOHaving.Count); liBlock++)
            {
                int liProgram = lOHaving[liBlock];
                int liTones = pyArchive[liAt + 32 + (liProgram * 16)];

                for (int liTone = 0; liTone < 16 && liTone < liTones; liTone++)
                {
                    int liFrom = liToneBase + (((liBlock * 16) + liTone) * 32);
                    int liVag = (short)fU16(pyArchive, liFrom + 22);

                    if (liVag < 1)
                        continue;

                    lOBank.Programs[liProgram].Tones.Add(new Tone
                    {
                        Volume = pyArchive[liFrom + 2],
                        Pan = pyArchive[liFrom + 3],
                        Center = pyArchive[liFrom + 4],
                        Shift = pyArchive[liFrom + 5],
                        Min = pyArchive[liFrom + 6],
                        Max = pyArchive[liFrom + 7],
                        Adsr1 = fU16(pyArchive, liFrom + 16),
                        Adsr2 = fU16(pyArchive, liFrom + 18),
                        Vag = liVag - 1
                    });
                }
            }

            // The samples, one after the other, their sizes (in eights) in a table whose first slot is unused.
            lOBank.Vags = new Vag[liSamples];

            int liOffset = liSampleAt;

            for (int liVag = 0; liVag < liSamples; liVag++)
            {
                int liBytes = fU16(pyArchive, liSizesAt + (2 * (liVag + 1))) * 8;

                lOBank.Vags[liVag] = fDecodeVag(pyArchive, liOffset, Math.Min(liBytes, liSampleAt + liSampleSize - liOffset));
                liOffset += liBytes;
            }

            return lOBank;
        }

        private static readonly int[] Filter0 = { 0, 60, 115, 98, 122 };
        private static readonly int[] Filter1 = { 0, 0, -52, -55, -60 };

        // 4-bit ADPCM, 16-byte blocks of 28 samples: a shift and a filter, flags (1 end, 2 repeat, 4 where the repeat begins).
        private static Vag fDecodeVag(byte[] pyData, int piAt, int piBytes)
        {
            List<short> lOPcm = new List<short>(piBytes * 2);
            int liOne = 0;
            int liTwo = 0;
            int liLoopStart = -1;
            bool lbRepeat = false;

            for (int liBlock = 0; liBlock + 16 <= piBytes; liBlock += 16)
            {
                int liHead = pyData[piAt + liBlock];
                int liShift = liHead & 15;
                int liFilter = (liHead >> 4) & 7;
                int liFlags = pyData[piAt + liBlock + 1];

                if (liFilter > 4)
                    liFilter = 0;

                if ((liFlags & 4) != 0 && liLoopStart < 0)
                    liLoopStart = lOPcm.Count;

                for (int liByte = 0; liByte < 14; liByte++)
                {
                    int liValue = pyData[piAt + liBlock + 2 + liByte];

                    for (int liNibble = 0; liNibble < 2; liNibble++)
                    {
                        int liBits = liNibble == 0 ? liValue & 15 : liValue >> 4;
                        int liSigned = (liBits & 8) != 0 ? liBits - 16 : liBits;
                        int liSample = (liSigned << 12) >> liShift;

                        liSample += ((liOne * Filter0[liFilter]) + (liTwo * Filter1[liFilter]) + 32) >> 6;
                        liSample = Math.Max(-32768, Math.Min(32767, liSample));
                        lOPcm.Add((short)liSample);
                        liTwo = liOne;
                        liOne = liSample;
                    }
                }

                if ((liFlags & 1) != 0)
                {
                    lbRepeat = (liFlags & 2) != 0;

                    break;
                }
            }

            return new Vag { Pcm = lOPcm.ToArray(), Loop = lbRepeat ? liLoopStart : -1 };
        }

        // ------------------------------------------------------------------ a sequence

        private static List<SeqEvent> fReadSequence(byte[] pyArchive, int piAt, int piEnd, out int piTicksPerQuarter, out int piTempo)
        {
            piTicksPerQuarter = (pyArchive[piAt + 8] << 8) | pyArchive[piAt + 9];
            piTempo = (pyArchive[piAt + 10] << 16) | (pyArchive[piAt + 11] << 8) | pyArchive[piAt + 12];

            List<SeqEvent> lOEvents = new List<SeqEvent>();
            int liAt = piAt + 15;
            long liTick = 0;
            int liStatus = 0;

            while (liAt < piEnd)
            {
                long liDelta = 0;

                while (true)
                {
                    int liByte = pyArchive[liAt++];

                    liDelta = (liDelta << 7) | (long)(liByte & 0x7F);

                    if ((liByte & 0x80) == 0)
                        break;
                }

                liTick += liDelta;

                int liFirst = pyArchive[liAt];

                if (liFirst == 0xFF)
                {
                    int liType = pyArchive[liAt + 1];

                    liAt += 2;

                    // The tempo carries its three bytes at once (no length byte before them).
                    if (liType == 0x51)
                    {
                        lOEvents.Add(new SeqEvent { Tick = liTick, Kind = 1, Value = (pyArchive[liAt] << 16) | (pyArchive[liAt + 1] << 8) | pyArchive[liAt + 2] });
                        liAt += 3;

                        continue;
                    }

                    if (liType == 0x2F)
                    {
                        lOEvents.Add(new SeqEvent { Tick = liTick, Kind = 2 });

                        break;
                    }

                    long liLength = 0;

                    while (true)
                    {
                        int liByte = pyArchive[liAt++];

                        liLength = (liLength << 7) | (long)(liByte & 0x7F);

                        if ((liByte & 0x80) == 0)
                            break;
                    }

                    liAt += (int)liLength;

                    continue;
                }

                if ((liFirst & 0x80) != 0)
                {
                    liStatus = liFirst;
                    liAt++;
                }

                int liKind = liStatus & 0xF0;
                int liChannel = liStatus & 15;

                if (liKind == 0xC0 || liKind == 0xD0)
                {
                    lOEvents.Add(new SeqEvent { Tick = liTick, Kind = (byte)liKind, Channel = (byte)liChannel, A = pyArchive[liAt] });
                    liAt++;
                }
                else
                {
                    lOEvents.Add(new SeqEvent { Tick = liTick, Kind = (byte)liKind, Channel = (byte)liChannel, A = pyArchive[liAt], B = pyArchive[liAt + 1] });
                    liAt += 2;
                }
            }

            return lOEvents;
        }

        // ------------------------------------------------------------------ the SPU's envelope

        private sealed class Voice
        {
            public short[] Pcm;
            public int Loop;
            public double Position;
            public double Base;
            public double Step;
            public float Left, Right;
            public int Level;
            public int Phase; // 0 attack, 1 decay, 2 sustain, 4 release
            public int Wait;
            public Tone Tone;
            public int Channel, Note;
            public bool Done;
        }

        private static void fEnvelopeStep(Voice pOVoice)
        {
            if (pOVoice.Wait > 0)
            {
                pOVoice.Wait--;

                return;
            }

            Tone lOTone = pOVoice.Tone;
            int liLevel = pOVoice.Level;

            switch (pOVoice.Phase)
            {
                case 0:
                    {
                        bool lbExp = (lOTone.Adsr1 & 0x8000) != 0;
                        int liShift = (lOTone.Adsr1 >> 10) & 31;
                        int liStep = (lOTone.Adsr1 >> 8) & 3;

                        fRate(liShift, 7 - liStep, false, lbExp, liLevel, out int liCycles, out int liDelta);
                        liLevel += liDelta;
                        pOVoice.Wait = liCycles - 1;

                        if (liLevel >= 0x7FFF)
                        {
                            liLevel = 0x7FFF;
                            pOVoice.Phase = 1;
                        }

                        break;
                    }

                case 1:
                    {
                        int liShift = (lOTone.Adsr1 >> 4) & 15;

                        fRate(liShift, -8, true, true, liLevel, out int liCycles, out int liDelta);
                        liLevel += liDelta;
                        pOVoice.Wait = liCycles - 1;

                        int liSustain = ((lOTone.Adsr1 & 15) + 1) << 11;

                        if (liLevel <= liSustain)
                        {
                            liLevel = liSustain;
                            pOVoice.Phase = 2;
                        }

                        break;
                    }

                case 2:
                    {
                        bool lbExp = (lOTone.Adsr2 & 0x8000) != 0;
                        bool lbDecrease = (lOTone.Adsr2 & 0x4000) != 0;
                        int liShift = (lOTone.Adsr2 >> 8) & 31;
                        int liStep = (lOTone.Adsr2 >> 6) & 3;

                        fRate(liShift, lbDecrease ? -8 + liStep : 7 - liStep, lbDecrease, lbExp, liLevel, out int liCycles, out int liDelta);
                        liLevel += liDelta;
                        pOVoice.Wait = liCycles - 1;

                        if (liLevel > 0x7FFF)
                            liLevel = 0x7FFF;

                        break;
                    }

                default:
                    {
                        bool lbExp = (lOTone.Adsr2 & 0x20) != 0;
                        int liShift = lOTone.Adsr2 & 31;

                        fRate(liShift, -8, true, lbExp, liLevel, out int liCycles, out int liDelta);
                        liLevel += liDelta;
                        pOVoice.Wait = liCycles - 1;

                        break;
                    }
            }

            if (liLevel < 0)
                liLevel = 0;

            pOVoice.Level = liLevel;

            if (pOVoice.Phase == 4 && liLevel <= 0)
                pOVoice.Done = true;
        }

        // One tick of an envelope: the cycles to wait and the change (psx-spx, "ADSR Envelope Operation").
        private static void fRate(int piShift, int piStep, bool pbDecrease, bool pbExponential, int piLevel, out int piCycles, out int piDelta)
        {
            piCycles = 1 << Math.Max(0, piShift - 11);
            piDelta = piStep << Math.Max(0, 11 - piShift);

            if (pbExponential && !pbDecrease && piLevel > 0x6000)
                piCycles *= 4;

            if (pbExponential && pbDecrease)
                piDelta = (piDelta * piLevel) >> 15;
        }

        // ------------------------------------------------------------------ rendering

        // A sequence as two channels of floats (null where it cannot be read): from its start to its end event, the loop's end
        // where it has one, and a tail for the last notes to die away.
        private static float[][] fRenderSequence(byte[] pyArchive, Bank pOBank, int piSequence)
        {
            if (!CoopPs1.Entry(SequencesEntry, out int liBankAt, out int liBankSize))
                return null;

            int liCount = fI32(pyArchive, liBankAt);

            if (piSequence < 0 || piSequence >= liCount)
                return null;

            int liStart = liBankAt + fI32(pyArchive, liBankAt + 4 + (piSequence * 4));
            int liEnd = piSequence + 1 < liCount ? liBankAt + fI32(pyArchive, liBankAt + 4 + ((piSequence + 1) * 4)) : liBankAt + liBankSize;

            List<SeqEvent> lOEvents = fReadSequence(pyArchive, liStart, liEnd, out int liTicks, out int liTempo);

            // The loop's end (controller 99 with 30) ends the piece: the game plays the piece again from its start.
            long liEndTick = long.MaxValue;

            foreach (SeqEvent lOEvent in lOEvents)
            {
                if (lOEvent.Kind == 0xB0 && lOEvent.A == 99 && lOEvent.B == 30)
                {
                    liEndTick = lOEvent.Tick;

                    break;
                }
            }

            // Times in seconds.
            double[] ldTimes = new double[lOEvents.Count];
            double ldTime = 0;
            long liLast = 0;
            double ldTempo = liTempo;

            for (int liAt = 0; liAt < lOEvents.Count; liAt++)
            {
                ldTime += (lOEvents[liAt].Tick - liLast) * ldTempo / liTicks / 1000000.0;
                liLast = lOEvents[liAt].Tick;
                ldTimes[liAt] = ldTime;

                if (lOEvents[liAt].Kind == 1)
                    ldTempo = lOEvents[liAt].Value;
            }

            double ldPlayed = 0;

            for (int liAt = 0; liAt < lOEvents.Count; liAt++)
            {
                if (lOEvents[liAt].Tick > liEndTick)
                    break;

                ldPlayed = ldTimes[liAt];
            }

            double ldTail = 1.5;
            int liFrames = (int)((ldPlayed + ldTail) * Rate);
            float[] lfLeft = new float[liFrames];
            float[] lfRight = new float[liFrames];
            int[] liProgramOf = new int[16];
            int[] liVolume = new int[16];
            int[] liPan = new int[16];
            int[] liExpression = new int[16];
            double[] ldBend = new double[16];

            for (int liChannel = 0; liChannel < 16; liChannel++)
            {
                liVolume[liChannel] = 100;
                liPan[liChannel] = 64;
                liExpression[liChannel] = 127;
            }

            List<Voice> lOVoices = new List<Voice>();
            const int Block = 32;
            int liNext = 0;
            bool lbReleased = false;

            for (int liFrame = 0; liFrame < liFrames; liFrame += Block)
            {
                double ldNow = (liFrame + Block) / (double)Rate;

                // The piece's end: what still sounds is let go (its note-offs lie beyond the end of the loop).
                if (!lbReleased && ldNow >= ldPlayed)
                {
                    lbReleased = true;

                    foreach (Voice lOHeld in lOVoices)
                    {
                        if (lOHeld.Phase < 4)
                        {
                            lOHeld.Phase = 4;
                            lOHeld.Wait = 0;
                        }
                    }
                }

                while (liNext < lOEvents.Count && ldTimes[liNext] <= ldNow && lOEvents[liNext].Tick <= liEndTick && !lbReleased)
                {
                    SeqEvent lOEvent = lOEvents[liNext++];

                    if (lOEvent.Kind == 0xC0)
                    {
                        liProgramOf[lOEvent.Channel] = lOEvent.A;
                    }
                    else if (lOEvent.Kind == 0xE0)
                    {
                        ldBend[lOEvent.Channel] = (((lOEvent.B << 7) | lOEvent.A) - 8192) / 8192.0 * 2.0;
                    }
                    else if (lOEvent.Kind == 0xB0)
                    {
                        if (lOEvent.A == 7)
                            liVolume[lOEvent.Channel] = lOEvent.B;
                        else if (lOEvent.A == 10)
                            liPan[lOEvent.Channel] = lOEvent.B;
                        else if (lOEvent.A == 11)
                            liExpression[lOEvent.Channel] = lOEvent.B;
                    }
                    else if (lOEvent.Kind == 0x80 || (lOEvent.Kind == 0x90 && lOEvent.B == 0))
                    {
                        foreach (Voice lOVoice in lOVoices)
                        {
                            if (lOVoice.Channel == lOEvent.Channel && lOVoice.Note == lOEvent.A && lOVoice.Phase < 4)
                            {
                                lOVoice.Phase = 4;
                                lOVoice.Wait = 0;
                            }
                        }
                    }
                    else if (lOEvent.Kind == 0x90)
                    {
                        ProgramData lOProgram = pOBank.Programs[liProgramOf[lOEvent.Channel] & 127];

                        foreach (Tone lOTone in lOProgram.Tones)
                        {
                            if (lOEvent.A < lOTone.Min || lOEvent.A > lOTone.Max || lOTone.Vag >= pOBank.Vags.Length || pOBank.Vags[lOTone.Vag] == null)
                                continue;

                            Vag lOVag = pOBank.Vags[lOTone.Vag];
                            Voice lOVoice = new Voice { Pcm = lOVag.Pcm, Loop = lOVag.Loop, Tone = lOTone, Channel = lOEvent.Channel, Note = lOEvent.A };

                            lOVoice.Base = Math.Pow(2.0, (lOEvent.A - lOTone.Center - (lOTone.Shift / 128.0)) / 12.0);

                            double ldVolume = (lOTone.Volume / 127.0) * (lOProgram.Volume / 127.0) * (pOBank.Master / 127.0) * (lOEvent.B / 127.0)
                                * (liVolume[lOEvent.Channel] / 127.0) * (liExpression[lOEvent.Channel] / 127.0);
                            double ldPan = Math.Max(0, Math.Min(127, lOTone.Pan + (liPan[lOEvent.Channel] - 64) + (lOProgram.Pan - 64))) / 127.0;

                            lOVoice.Left = (float)(ldVolume * Math.Cos(ldPan * Math.PI / 2));
                            lOVoice.Right = (float)(ldVolume * Math.Sin(ldPan * Math.PI / 2));
                            lOVoices.Add(lOVoice);
                        }
                    }
                }

                int liBlockEnd = Math.Min(liFrame + Block, liFrames);

                for (int liAt = lOVoices.Count - 1; liAt >= 0; liAt--)
                {
                    Voice lOVoice = lOVoices[liAt];
                    double ldStep = lOVoice.Base * Math.Pow(2.0, ldBend[lOVoice.Channel] / 12.0);
                    short[] lsPcm = lOVoice.Pcm;
                    int liLength = lsPcm.Length;

                    for (int liSample = liFrame; liSample < liBlockEnd; liSample++)
                    {
                        fEnvelopeStep(lOVoice);

                        if (lOVoice.Done)
                            break;

                        int liPosition = (int)lOVoice.Position;

                        if (liPosition >= liLength - 1)
                        {
                            if (lOVoice.Loop >= 0 && liLength - lOVoice.Loop > 1)
                            {
                                lOVoice.Position = lOVoice.Loop + (lOVoice.Position - liLength);

                                if (lOVoice.Position < lOVoice.Loop)
                                    lOVoice.Position = lOVoice.Loop;

                                liPosition = (int)lOVoice.Position;
                            }
                            else
                            {
                                lOVoice.Done = true;

                                break;
                            }
                        }

                        float lfFraction = (float)(lOVoice.Position - liPosition);
                        float lfValue = (lsPcm[liPosition] + ((lsPcm[liPosition + 1] - lsPcm[liPosition]) * lfFraction)) * (1f / 32768f) * (lOVoice.Level * (1f / 32767f));

                        lfLeft[liSample] += lfValue * lOVoice.Left;
                        lfRight[liSample] += lfValue * lOVoice.Right;
                        lOVoice.Position += ldStep;
                    }

                    if (lOVoice.Done)
                        lOVoices.RemoveAt(liAt);
                }
            }

            fReverb(lfLeft, lfRight);
            fNormalise(lfLeft, lfRight);

            return new[] { lfLeft, lfRight };
        }

        // A small room: four combs and two all-passes a side, a fifth of the signal wet.
        private static void fReverb(float[] pfLeft, float[] pfRight)
        {
            fRoom(pfLeft, new[] { 1557, 1617, 1491, 1422 }, 0.80f);
            fRoom(pfRight, new[] { 1580, 1640, 1514, 1445 }, 0.80f);
        }

        private static void fRoom(float[] pfSignal, int[] piDelays, float pfFeedback)
        {
            int liLength = pfSignal.Length;
            float[] lfWet = new float[liLength];

            foreach (int liDelay in piDelays)
            {
                float[] lfLine = new float[liDelay];
                float lfDamp = 0f;
                int liAt = 0;

                for (int liSample = 0; liSample < liLength; liSample++)
                {
                    float lfOut = lfLine[liAt];

                    lfDamp = (lfOut * 0.7f) + (lfDamp * 0.3f);
                    lfLine[liAt] = (pfSignal[liSample] * 0.5f) + (lfDamp * pfFeedback);
                    lfWet[liSample] += lfOut;
                    liAt = (liAt + 1) % liDelay;
                }
            }

            foreach (int liDelay in new[] { 556, 441 })
            {
                float[] lfLine = new float[liDelay];
                int liAt = 0;

                for (int liSample = 0; liSample < liLength; liSample++)
                {
                    float lfBuffer = lfLine[liAt];
                    float lfIn = lfWet[liSample];

                    lfLine[liAt] = lfIn + (lfBuffer * 0.5f);
                    lfWet[liSample] = lfBuffer - lfIn;
                    liAt = (liAt + 1) % liDelay;
                }
            }

            for (int liSample = 0; liSample < liLength; liSample++)
                pfSignal[liSample] += lfWet[liSample] * 0.12f;
        }

        // The loudest sample at 0.9, as every piece's own level.
        private static void fNormalise(float[] pfLeft, float[] pfRight)
        {
            float lfPeak = 0.0001f;

            for (int liAt = 0; liAt < pfLeft.Length; liAt++)
                lfPeak = Math.Max(lfPeak, Math.Max(Math.Abs(pfLeft[liAt]), Math.Abs(pfRight[liAt])));

            float lfGain = 0.9f / lfPeak;
            int liFade = Math.Min(pfLeft.Length, Rate / 4);

            for (int liAt = 0; liAt < pfLeft.Length; liAt++)
            {
                float lfEnd = liAt >= pfLeft.Length - liFade ? (pfLeft.Length - liAt) / (float)liFade : 1f;

                pfLeft[liAt] *= lfGain * lfEnd;
                pfRight[liAt] *= lfGain * lfEnd;
            }
        }

        private static void fWriteWave(string psPath, float[] pfLeft, float[] pfRight)
        {
            int liFrames = pfLeft.Length;
            int liBytes = liFrames * 4;

            using (FileStream lOFile = new FileStream(psPath, FileMode.Create, FileAccess.Write))
            using (BinaryWriter lOWriter = new BinaryWriter(lOFile))
            {
                lOWriter.Write(new[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' });
                lOWriter.Write(36 + liBytes);
                lOWriter.Write(new[] { (byte)'W', (byte)'A', (byte)'V', (byte)'E', (byte)'f', (byte)'m', (byte)'t', (byte)' ' });
                lOWriter.Write(16);
                lOWriter.Write((short)1);
                lOWriter.Write((short)2);
                lOWriter.Write(Rate);
                lOWriter.Write(Rate * 4);
                lOWriter.Write((short)4);
                lOWriter.Write((short)16);
                lOWriter.Write(new[] { (byte)'d', (byte)'a', (byte)'t', (byte)'a' });
                lOWriter.Write(liBytes);

                for (int liAt = 0; liAt < liFrames; liAt++)
                {
                    lOWriter.Write((short)Mathf.Clamp(Mathf.RoundToInt(pfLeft[liAt] * 32767f), -32768, 32767));
                    lOWriter.Write((short)Mathf.Clamp(Mathf.RoundToInt(pfRight[liAt] * 32767f), -32768, 32767));
                }
            }
        }
    }
}
