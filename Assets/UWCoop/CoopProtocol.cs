using System;
using System.IO;
using System.Text;

namespace UWCoop
{
    /// <summary>
    /// The co-op wire format (spike, protocol 1). A frame is a little-endian u16 length and a payload
    /// whose first byte is the message type. Engine-free on purpose - nothing here touches Unity -
    /// so it can move into the rules assembly and be tested outside the editor later.
    ///
    /// EVERY MESSAGE ABOUT THE WORLD CARRIES THE LEVEL (the pose does), so a second player on another
    /// level is a matter of filtering, not of a new protocol (shared-level first, split maps later).
    /// </summary>
    public static class CoopProtocol
    {
        public const ushort Version = 1;

        /// <summary>The largest payload a frame may carry; a bigger length is a broken peer.</summary>
        public const int MaxFrame = 4096;

        public enum Msg : byte
        {
            Hello = 1,
            Pose = 2,
            Chat = 3,
            Bye = 4,

            // Never on the wire: CoopNet puts these into its own inbound queue so the main thread sees
            // connects and drops in order with the messages.
            LocalConnected = 0xF0,
            LocalDisconnected = 0xF1
        }

        public struct Pose
        {
            /// <summary>The 0-based level index the sender stands on.</summary>
            public byte Level;

            /// <summary>The feet, in Unity world units (the same on both machines: same level data).</summary>
            public float X, Y, Z;

            /// <summary>The view yaw in degrees, 0 north, clockwise.</summary>
            public float Yaw;

            public uint Millis;
        }

        public struct Hello
        {
            public ushort Version;
            public string Name;
        }

        public static Msg TypeOf(byte[] pyPayload)
        {
            return pyPayload != null && pyPayload.Length > 0 ? (Msg)pyPayload[0] : 0;
        }

        public static byte[] EncodeHello(string psName)
        {
            return fBuild(Msg.Hello, w =>
            {
                w.Write(Version);
                w.Write(psName ?? string.Empty);
            });
        }

        public static bool TryDecodeHello(byte[] pyPayload, out Hello pOHello)
        {
            Hello lOHello = default;
            bool lbOk = fRead(pyPayload, Msg.Hello, r =>
            {
                lOHello.Version = r.ReadUInt16();
                lOHello.Name = r.ReadString();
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
            });

            pOPose = lOPose;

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
