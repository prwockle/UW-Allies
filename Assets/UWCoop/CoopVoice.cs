using System;
using System.Collections.Generic;
using UnderworldRevisited;
using UnityEngine;
using UnityEngine.InputSystem;
using UWDataImport.UWData;

namespace UWCoop
{
    // PROXIMITY VOICE CHAT (roadmap item, deferred by user 2026-12-08, started 2026-12-09: "use DFU Allies' prox voice as a
    // reference"). DFU Allies' own (DFUCoop's CoopVoiceChat, on UniVoice) is a mic capture, Opus coding, a voice stream over the
    // game's network and, at the other end, a speaker at the other player's place: positional, quieter and duller with walls
    // between, echoing in dungeons, a speaking indicator, push-to-talk, the other player heard even with the own mic off. Here:
    //
    //   - CAPTURE: Unity's Microphone at 16 kHz mono, frames of 20 ms. The mic is OFF until the player asks for it (-coop-voice, or
    //     the key V to toggle it); either always open with a sensitivity (voice activity: a frame is sent while the loudness is over
    //     the threshold and for 0.4 s after) or push-to-talk (-coop-voice-ptt, the key B held), as DFU Allies.
    //   - CODEC: Opus (UnityOpus, the package DFU Allies uses, embedded in Packages/), VoIP mode, 24 kbit/s, so about 60 bytes a
    //     frame, 50 frames a second at most, over the co-op connection (CoopProtocol.Msg.Voice). Where the library cannot load
    //     (another system than Windows 64-bit), the voice chat says so and stays off.
    //   - PLAYBACK: the other player's voice is a streamed clip on an AudioSource that is not part of the world (no AudioListener
    //     is needed), its loudness and pan set here every frame: full within 2 tiles, falling off to nothing at 20 tiles (-coop-voice-range),
    //     panned by where the speaker stands to the side of the view, and each wall (solid tile) between the two halves the
    //     loudness and dulls the voice (a low-pass filter). A small stone-corridor reverb lets it echo as in DFU Allies' dungeons.
    //     On another level the other player is not heard. Before both are in the world (the creation, the menus) the voice is
    //     as loud as it comes, as the chat is.
    //   - THE OTHER PLAYER IS HEARD WITH THE OWN MIC OFF: the playback runs from the first voice packet on, whatever the own mic does.
    //
    // For the tests (no microphone, no ears): -coop-voicetest sends a 440 Hz tone for the voice while in the game, and the log
    // says what arrived: frames, the loudest sample, the loudness the distance gave. The whole chain (Opus, the connection, the
    // decoder, the stream) is the real one.
    public sealed class CoopVoice
    {
        public const int Rate = 16000;
        public const int FrameSamples = 320; // 20 ms
        private const int MaxPacketBytes = 400;
        private const float SpeakingHoldSeconds = 0.4f;
        private const int Bitrate = 24000;

        private readonly CoopSession mOSession;
        private readonly CoopOptions mOOptions;

        private Adrenak.UnityOpus.Encoder mOEncoder;
        private Adrenak.UnityOpus.Decoder mODecoder;
        private bool mbTried;

        // Capture.
        private string msDevice;
        private AudioClip mOMic;
        private int miMicPos;
        private readonly float[] mfFrame = new float[FrameSamples];
        private int miFrameFill;
        private float[] mfReadBuffer = new float[Rate];
        private readonly byte[] myPacket = new byte[MaxPacketBytes];
        private ushort muSequence;
        private float mfSpeakUntil;
        private double mdPhase;
        private float mfTestClock;

        // Playback.
        private GameObject mOPlayer;
        private AudioSource mOSource;
        private AudioLowPassFilter mOLowPass;
        private AudioReverbFilter mOReverb;
        private readonly object mOLock = new object();
        private readonly Queue<float[]> mOQueue = new Queue<float[]>();
        private float[] mfCurrent;
        private int miCurrentAt;
        private bool mbBuffering = true;
        private readonly float[] mfDecoded = new float[FrameSamples];
        private float mfHeardUntil;

        // Whether the mic is wanted: -coop-voice, the key V.
        public bool MicOn { get; private set; }

        public bool PushToTalk => mOOptions.VoicePushToTalk;

        // How loud the other player is (0-100; -coop-voice-volume, the chat's /volume), and whether they are muted (/mute).
        public int Volume { get; set; }

        public bool Muted { get; set; }

        // Set where the library cannot be used.
        public string Problem { get; private set; }

        public bool Ready => mOEncoder != null && mODecoder != null;

        public int Sent { get; private set; }

        public int Received { get; private set; }

        // Samples the stream has handed to the audio output (zero where the game has no audio device).
        public long Played { get; private set; }

        public bool StreamPlaying => mOSource != null && mOSource.isPlaying;

        public float LoudestHeard { get; private set; }

        public float LastGain { get; private set; } = 1f;

        public float LastDistance { get; private set; }

        public int LastWalls { get; private set; }

        // The other player has been heard in the last moments (the speaking indicator).
        public bool OtherSpeaking => Time.unscaledTime < mfHeardUntil;

        // This player's voice is being sent.
        public bool Speaking => Time.unscaledTime < mfSpeakUntil;

        public CoopVoice(CoopSession pOSession)
        {
            mOSession = pOSession;
            mOOptions = pOSession.Options;
            MicOn = mOOptions.Voice;
            Volume = mOOptions.VoiceVolume;
        }

        // Key V and the chat's /mic: the microphone on or off, with a line in the chat window.
        public void ToggleMic()
        {
            MicOn = !MicOn;
            mOSession.Notice(MicOn ? "Voice: your microphone is on" + (PushToTalk ? " (hold " + mOOptions.VoicePushKey + " to talk)." : ".") : "Voice: your microphone is off.");
            Debug.Log("[Coop] voice: microphone " + (MicOn ? "on" : "off"));

            if (!MicOn)
                fStopMic();
        }

        // The chat's /voice: where things stand.
        public string Describe()
        {
            if (Problem != null && !Ready && mbTried)
                return "Voice: not available (" + Problem + ").";

            return "Voice: your microphone is " + (MicOn ? (PushToTalk ? "on (push to talk, " + mOOptions.VoicePushKey + ")" : "on") : "off (" + mOOptions.VoiceKey + " or /mic)")
                + "; the other player is " + (Muted ? "muted (/unmute)" : "at volume " + Volume + " (/mute, /volume 0-100)") + ".";
        }

        // The loudness at a distance in tiles: full within the near range, nothing at the far one, the curve between them a
        // square (a voice carries less than a straight line's fall).
        public static float GainAt(float pfTiles, float pfNear, float pfFar)
        {
            if (pfTiles <= pfNear)
                return 1f;

            if (pfTiles >= pfFar)
                return 0f;

            float lfLine = 1f - ((pfTiles - pfNear) / (pfFar - pfNear));

            return lfLine * lfLine;
        }

        private bool fPrepare()
        {
            if (mbTried)
                return Ready;

            mbTried = true;

            try
            {
                mOEncoder = new Adrenak.UnityOpus.Encoder(Adrenak.UnityOpus.SamplingFrequency.Frequency_16000, Adrenak.UnityOpus.NumChannels.Mono, Adrenak.UnityOpus.OpusApplication.VoIP);
                mOEncoder.Bitrate = Bitrate;
                mOEncoder.Complexity = 5;
                mOEncoder.Signal = Adrenak.UnityOpus.OpusSignal.Voice;
                mODecoder = new Adrenak.UnityOpus.Decoder(Adrenak.UnityOpus.SamplingFrequency.Frequency_16000, Adrenak.UnityOpus.NumChannels.Mono);

                // A round trip proves the library is there: a frame of silence out and back.
                int liBytes = mOEncoder.Encode(new float[FrameSamples], myPacket);

                if (liBytes <= 0 || mODecoder.Decode(myPacket, liBytes, mfDecoded) != FrameSamples)
                    throw new Exception("the Opus library returned nothing");

                Debug.Log("[Coop] voice: Opus ready (16 kHz mono, " + Bitrate + " bit/s, " + FrameSamples + " samples a frame)");
            }
            catch (Exception lOProblem)
            {
                Problem = lOProblem.Message;
                mOEncoder = null;
                mODecoder = null;
                Debug.LogWarning("[Coop] voice: the Opus library cannot be used here (" + lOProblem.GetType().Name + ": " + lOProblem.Message + "); no voice chat");
                mOSession.Notice("Voice chat is not available on this system.");
            }

            return Ready;
        }

        // ------------------------------------------------------------------ every frame

        public void Tick()
        {
            if (!mOOptions.Voice && !mOOptions.VoiceTest && !MicOn && mOPlayer == null)
            {
                // Voice chat is off unless asked for; the key V asks for it.
                if (!fKeyPressed(mOOptions.VoiceKey))
                    return;
            }

            if (!fPrepare())
                return;

            Keyboard lOKeyboard = Keyboard.current;

            if (fKeyPressed(mOOptions.VoiceKey))
                ToggleMic();

            if (mOSession.HelloOk && mOSession.InGame)
            {
                if (mOOptions.VoiceTest)
                    fCaptureTone();
                else if (MicOn)
                    fCaptureMic(lOKeyboard);
            }

            fPlayback();
        }

        private static bool fKeyPressed(Key peKey)
        {
            Keyboard lOKeyboard = Keyboard.current;

            return lOKeyboard != null && !UWControls.IsTextEntryActive && lOKeyboard[peKey].wasPressedThisFrame;
        }

        // ------------------------------------------------------------------ capture

        private void fStartMic()
        {
            if (mOMic != null)
                return;

            string[] lsDevices = Microphone.devices;

            if (lsDevices.Length == 0)
            {
                if (Problem == null)
                {
                    Problem = "no microphone";
                    mOSession.Notice("Voice: no microphone found.");
                    Debug.LogWarning("[Coop] voice: no microphone found");
                }

                MicOn = false;

                return;
            }

            msDevice = lsDevices[0];

            if (!string.IsNullOrEmpty(mOOptions.VoiceDevice))
            {
                foreach (string lsDevice in lsDevices)
                {
                    if (lsDevice.IndexOf(mOOptions.VoiceDevice, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        msDevice = lsDevice;

                        break;
                    }
                }
            }

            mOMic = Microphone.Start(msDevice, true, 1, Rate);
            miMicPos = 0;
            miFrameFill = 0;
            Debug.Log("[Coop] voice: microphone " + msDevice + " started");
        }

        private void fStopMic()
        {
            if (mOMic != null)
            {
                Microphone.End(msDevice);
                mOMic = null;
            }
        }

        private void fCaptureMic(Keyboard pOKeyboard)
        {
            fStartMic();

            if (mOMic == null)
                return;

            int liPos = Microphone.GetPosition(msDevice);

            if (liPos < 0 || liPos == miMicPos)
                return;

            int liLength = mOMic.samples;
            int liCount = liPos >= miMicPos ? liPos - miMicPos : liLength - miMicPos + liPos;

            if (liCount > mfReadBuffer.Length)
                liCount = mfReadBuffer.Length;

            // The clip is a ring: read to its end and from its start.
            int liFirst = Mathf.Min(liCount, liLength - miMicPos);
            float[] lfPart = new float[liFirst];

            mOMic.GetData(lfPart, miMicPos);
            fFeedResampled(lfPart, liFirst, pOKeyboard);

            if (liCount > liFirst)
            {
                float[] lfSecond = new float[liCount - liFirst];

                mOMic.GetData(lfSecond, 0);
                fFeedResampled(lfSecond, lfSecond.Length, pOKeyboard);
            }

            miMicPos = (miMicPos + liCount) % liLength;
        }

        // A device that does not give the 16 kHz asked for (the clip says what it gives) is brought to it, linearly.
        private float mfPrevious;
        private double mdResampleAt;

        private void fFeedResampled(float[] pfSamples, int piCount, Keyboard pOKeyboard)
        {
            int liRate = mOMic != null ? mOMic.frequency : Rate;

            if (liRate == Rate || liRate <= 0)
            {
                fFeed(pfSamples, piCount, pOKeyboard);

                return;
            }

            double ldStep = (double)liRate / Rate;
            float[] lfOut = new float[(int)(piCount / ldStep) + 2];
            int liOut = 0;

            for (int liAt = 0; liAt < piCount; liAt++)
            {
                float lfNow = pfSamples[liAt];

                while (mdResampleAt <= 1.0 && liOut < lfOut.Length)
                {
                    lfOut[liOut++] = mfPrevious + ((lfNow - mfPrevious) * (float)mdResampleAt);
                    mdResampleAt += ldStep;
                }

                mdResampleAt -= 1.0;
                mfPrevious = lfNow;
            }

            fFeed(lfOut, liOut, pOKeyboard);
        }

        private void fFeed(float[] pfSamples, int piCount, Keyboard pOKeyboard)
        {
            for (int liAt = 0; liAt < piCount; liAt++)
            {
                mfFrame[miFrameFill++] = pfSamples[liAt];

                if (miFrameFill == FrameSamples)
                {
                    miFrameFill = 0;
                    fFrameCaptured(pOKeyboard);
                }
            }
        }

        // A frame of the mic: sent while it is a voice (loud enough, or the talk key held) and for a moment after.
        private void fFrameCaptured(Keyboard pOKeyboard)
        {
            float lfSum = 0f;

            for (int liAt = 0; liAt < FrameSamples; liAt++)
                lfSum += mfFrame[liAt] * mfFrame[liAt];

            float lfRms = Mathf.Sqrt(lfSum / FrameSamples);
            bool lbVoice;

            if (PushToTalk)
                lbVoice = pOKeyboard != null && !UWControls.IsTextEntryActive && pOKeyboard[mOOptions.VoicePushKey].isPressed;
            else
                lbVoice = lfRms > fThreshold();

            if (lbVoice)
                mfSpeakUntil = Time.unscaledTime + SpeakingHoldSeconds;

            if (Time.unscaledTime < mfSpeakUntil)
                fSendFrame(mfFrame);
        }

        // The sensitivity 0-100 (higher picks up quieter sound) as a loudness: 100 -> 0.002, 70 -> 0.01, 0 -> 0.08.
        private float fThreshold()
        {
            float lfSensitivity = Mathf.Clamp01(mOOptions.VoiceSensitivity / 100f);

            return Mathf.Lerp(0.08f, 0.002f, lfSensitivity);
        }

        // The test tone: 440 Hz at 0.3, in frames of 20 ms at the pace of the clock, while both are in the game.
        private void fCaptureTone()
        {
            mfTestClock += Time.unscaledDeltaTime;

            while (mfTestClock >= FrameSamples / (float)Rate)
            {
                mfTestClock -= FrameSamples / (float)Rate;

                for (int liAt = 0; liAt < FrameSamples; liAt++)
                {
                    mfFrame[liAt] = 0.3f * Mathf.Sin((float)mdPhase);
                    mdPhase += 2.0 * Math.PI * 440.0 / Rate;
                }

                mfSpeakUntil = Time.unscaledTime + SpeakingHoldSeconds;
                fSendFrame(mfFrame);
            }
        }

        private void fSendFrame(float[] pfFrame)
        {
            int liBytes = mOEncoder.Encode(pfFrame, myPacket);

            if (liBytes <= 0)
                return;

            if (mOSession.Net.Send(CoopProtocol.EncodeVoice(muSequence++, myPacket, liBytes)))
                Sent++;
        }

        // ------------------------------------------------------------------ playback

        // A packet of the other player's voice.
        public void OnMessage(byte[] pyPayload)
        {
            if (!fPrepare() || !CoopProtocol.TryDecodeVoice(pyPayload, out ushort _, out byte[] lyData))
                return;

            int liSamples = mODecoder.Decode(lyData, lyData.Length, mfDecoded);

            if (liSamples != FrameSamples)
                return;

            float[] lfFrame = new float[FrameSamples];
            float lfLoudest = 0f;

            for (int liAt = 0; liAt < FrameSamples; liAt++)
            {
                lfFrame[liAt] = mfDecoded[liAt];
                lfLoudest = Mathf.Max(lfLoudest, Mathf.Abs(mfDecoded[liAt]));
            }

            Received++;
            LoudestHeard = Mathf.Max(LoudestHeard, lfLoudest);
            mfHeardUntil = Time.unscaledTime + SpeakingHoldSeconds;

            lock (mOLock)
            {
                mOQueue.Enqueue(lfFrame);

                // A listener that has fallen behind (a stall) catches up: more than a third of a second is dropped from the old end.
                while (mOQueue.Count > 17)
                    mOQueue.Dequeue();
            }

            fEnsurePlayer();
        }

        private void fEnsurePlayer()
        {
            if (mOPlayer != null)
                return;

            mOPlayer = new GameObject("CoopVoice");
            UnityEngine.Object.DontDestroyOnLoad(mOPlayer);
            mOSource = mOPlayer.AddComponent<AudioSource>();
            mOSource.spatialBlend = 0f;
            mOSource.loop = true;
            mOSource.playOnAwake = false;
            mOSource.bypassReverbZones = true;

            // The filters work on the source's own sound, in this order.
            mOLowPass = mOPlayer.AddComponent<AudioLowPassFilter>();
            mOLowPass.cutoffFrequency = 22000f;
            mOReverb = mOPlayer.AddComponent<AudioReverbFilter>();
            mOReverb.reverbPreset = mOOptions.VoiceEcho ? AudioReverbPreset.StoneCorridor : AudioReverbPreset.Off;
            mOSource.clip = AudioClip.Create("CoopVoiceStream", Rate, 1, Rate, true, fRead);
            mOSource.Play();
        }

        // The stream's reader (the audio thread): the queued frames in turn, silence while there is nothing - and playing begins
        // only when three frames wait, so a late packet does not make a stutter of every one.
        private void fRead(float[] pfData)
        {
            lock (mOLock)
            {
                if (mbBuffering && mOQueue.Count >= 3)
                    mbBuffering = false;

                for (int liAt = 0; liAt < pfData.Length; liAt++)
                {
                    if (mbBuffering)
                    {
                        pfData[liAt] = 0f;

                        continue;
                    }

                    if (mfCurrent == null || miCurrentAt >= mfCurrent.Length)
                    {
                        if (mOQueue.Count == 0)
                        {
                            mfCurrent = null;
                            mbBuffering = true;
                            pfData[liAt] = 0f;

                            continue;
                        }

                        mfCurrent = mOQueue.Dequeue();
                        miCurrentAt = 0;
                    }

                    pfData[liAt] = mfCurrent[miCurrentAt++];
                    Played++;
                }
            }
        }

        // Every frame: how loud, how far to the side, how dull the other player's voice is for where the two stand.
        private void fPlayback()
        {
            if (mOSource == null)
                return;

            float lfGain = Muted ? 0f : Mathf.Clamp01(Volume / 100f);
            float lfPan = 0f;
            float lfCutoff = 22000f;
            bool lbWorld = mOSession.InGame && mOSession.Join.InWorld && mOSession.PartnerInWorld && mOSession.Loader != null;

            if (lbWorld)
            {
                UWLevelLoader lOLoader = mOSession.Loader;

                if (mOSession.Remote.Level != lOLoader.CurrentLevelIndex)
                {
                    lfGain = 0f;
                }
                else
                {
                    Camera lOCamera = Camera.main;
                    GameObject lOPlayer = UWScene.Player;
                    Vector3 lOMine = lOCamera != null ? lOCamera.transform.position : lOPlayer != null ? lOPlayer.transform.position : Vector3.zero;
                    Vector3 lOTheirs = new Vector3(mOSession.Remote.X, mOSession.Remote.Y, mOSession.Remote.Z);
                    Vector3 lOApart = lOTheirs - lOMine;
                    float lfTiles = new Vector2(lOApart.x, lOApart.z).magnitude / UWWorldScale.TileSize;

                    LastDistance = lfTiles;
                    lfGain *= GainAt(lfTiles, 2f, Mathf.Max(3f, mOOptions.VoiceRange));

                    // Walls between: each solid tile halves the loudness (down to a sixteenth) and dulls the voice.
                    int liWalls = WallsBetween(lOLoader, lOMine, lOTheirs);

                    LastWalls = liWalls;

                    if (liWalls > 0)
                    {
                        lfGain *= Mathf.Pow(0.5f, Mathf.Min(liWalls, 4));
                        lfCutoff = Mathf.Max(1200f, 3500f - ((liWalls - 1) * 800f));
                    }

                    if (lOCamera != null && lfTiles > 0.2f)
                    {
                        Vector3 lODirection = new Vector3(lOApart.x, 0f, lOApart.z).normalized;

                        lfPan = Mathf.Clamp(Vector3.Dot(lODirection, lOCamera.transform.right) * 0.7f, -0.7f, 0.7f);
                    }
                }
            }

            LastGain = lfGain;
            mOSource.volume = Mathf.Clamp01(lfGain);
            mOSource.panStereo = lfPan;

            if (mOLowPass != null)
                mOLowPass.cutoffFrequency = lfCutoff;
        }

        // (Public for the test.) How many solid tiles the straight line between the two places crosses (each tile counted once).
        public static int WallsBetween(UWLevelLoader pOLoader, Vector3 pOA, Vector3 pOB)
        {
            UWLevel lOLevel = pOLoader != null ? pOLoader.CurrentLevel : null;

            if (lOLevel == null)
                return 0;

            int liWalls = 0;
            int liLastX = int.MinValue;
            int liLastY = int.MinValue;
            float lfLength = new Vector2(pOB.x - pOA.x, pOB.z - pOA.z).magnitude / UWWorldScale.TileSize;
            int liSteps = Mathf.Clamp(Mathf.CeilToInt(lfLength * 4f), 1, 200);

            for (int liStep = 1; liStep < liSteps; liStep++)
            {
                float lfAt = liStep / (float)liSteps;
                UWTilePos lOTile = UWTileQueries.WorldToTile(Mathf.Lerp(pOA.x, pOB.x, lfAt), Mathf.Lerp(pOA.z, pOB.z, lfAt));

                if (lOTile.X == liLastX && lOTile.Y == liLastY)
                    continue;

                liLastX = lOTile.X;
                liLastY = lOTile.Y;

                UWTile lOCell = lOLevel.GetTile(lOTile.X, lOTile.Y);

                if (lOCell != null && lOCell.TileType == UWTile.TileTypeEnum.solid)
                    liWalls++;
            }

            return liWalls;
        }

        public void Stop()
        {
            fStopMic();

            if (mOPlayer != null)
            {
                if (mOSource != null)
                    mOSource.Stop();

                UnityEngine.Object.Destroy(mOPlayer);
                mOPlayer = null;
            }

            if (mOEncoder != null)
                mOEncoder.Dispose();

            if (mODecoder != null)
                mODecoder.Dispose();

            mOEncoder = null;
            mODecoder = null;
        }
    }
}
