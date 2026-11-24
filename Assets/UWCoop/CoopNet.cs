using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace UWCoop
{
    /// <summary>
    /// The spike's transport: one TCP connection between a host and a client, length-prefixed frames
    /// (CoopProtocol), a background thread that reads, and a queue the main thread drains. No Unity
    /// types - logs go through a callback.
    ///
    /// The host listens and takes one client at a time (a dropped client may come back); the client
    /// keeps trying to connect and reconnects after a drop, so the two programs may start in either
    /// order. TCP is enough for localhost and a LAN or VPN at 15 poses a second; a UDP layer can
    /// replace this class behind the same four calls (Send, TryRead, Start*, Stop) later.
    /// </summary>
    public sealed class CoopNet
    {
        public enum StateEnum
        {
            Idle,
            Listening,
            Connecting,
            Connected,
            Stopped
        }

        private int miState = (int)StateEnum.Idle;

        private readonly ConcurrentQueue<byte[]> mOInbound = new ConcurrentQueue<byte[]>();
        private readonly object mOSendLock = new object();

        private TcpListener mOListener;
        private TcpClient mOClient;
        private Thread mOThread;
        private volatile bool mbStop;

        /// <summary>Called from the network thread - keep it thread-safe (UnityEngine.Debug.Log is).</summary>
        public Action<string> Log = pS => { };

        public bool IsHost { get; private set; }

        public StateEnum State => (StateEnum)Volatile.Read(ref miState);

        public bool IsConnected => State == StateEnum.Connected;

        public long BytesSent { get; private set; }

        public long BytesReceived { get; private set; }

        public void StartHost(int piPort)
        {
            IsHost = true;
            mOThread = new Thread(() => fHostLoop(piPort)) { IsBackground = true, Name = "CoopNet host" };
            mOThread.Start();
        }

        public void StartJoin(string psHost, int piPort)
        {
            IsHost = false;
            mOThread = new Thread(() => fJoinLoop(psHost, piPort)) { IsBackground = true, Name = "CoopNet join" };
            mOThread.Start();
        }

        /// <summary>Sends one payload (type byte first). False when nobody is connected or the write failed.</summary>
        public bool Send(byte[] pyPayload)
        {
            if (pyPayload == null || pyPayload.Length == 0 || pyPayload.Length > CoopProtocol.MaxFrame)
                return false;

            TcpClient lOClient = mOClient;

            if (lOClient == null || !IsConnected)
                return false;

            try
            {
                byte[] lyFrame = new byte[2 + pyPayload.Length];

                lyFrame[0] = (byte)(pyPayload.Length & 0xFF);
                lyFrame[1] = (byte)(pyPayload.Length >> 8);
                Buffer.BlockCopy(pyPayload, 0, lyFrame, 2, pyPayload.Length);

                lock (mOSendLock)
                {
                    lOClient.GetStream().Write(lyFrame, 0, lyFrame.Length);
                    BytesSent += lyFrame.Length;
                }

                return true;
            }
            catch (Exception lOError) when (lOError is IOException || lOError is SocketException || lOError is ObjectDisposedException || lOError is InvalidOperationException)
            {
                Log("send failed: " + lOError.Message);
                fDrop(lOClient);

                return false;
            }
        }

        public bool TryRead(out byte[] pyPayload)
        {
            return mOInbound.TryDequeue(out pyPayload);
        }

        public void Stop()
        {
            mbStop = true;
            Interlocked.Exchange(ref miState, (int)StateEnum.Stopped);

            try
            {
                mOListener?.Stop();
            }
            catch (SocketException)
            {
            }

            fDrop(mOClient);
        }

        // ------------------------------------------------------------------ threads

        private void fHostLoop(int piPort)
        {
            try
            {
                mOListener = new TcpListener(IPAddress.Any, piPort);
                mOListener.Start();
                Log("host listening on port " + piPort);
            }
            catch (SocketException lOError)
            {
                Log("host cannot listen on port " + piPort + ": " + lOError.Message);
                Interlocked.Exchange(ref miState, (int)StateEnum.Stopped);

                return;
            }

            while (!mbStop)
            {
                Interlocked.Exchange(ref miState, (int)StateEnum.Listening);

                TcpClient lOClient;

                try
                {
                    lOClient = mOListener.AcceptTcpClient();
                }
                catch (Exception lOError) when (lOError is SocketException || lOError is ObjectDisposedException || lOError is InvalidOperationException)
                {
                    break;
                }

                Log("client connected from " + lOClient.Client.RemoteEndPoint);
                fRunConnection(lOClient);
            }
        }

        private void fJoinLoop(string psHost, int piPort)
        {
            while (!mbStop)
            {
                Interlocked.Exchange(ref miState, (int)StateEnum.Connecting);

                TcpClient lOClient = new TcpClient { NoDelay = true };

                try
                {
                    IAsyncResult lOResult = lOClient.BeginConnect(psHost, piPort, null, null);

                    if (!lOResult.AsyncWaitHandle.WaitOne(3000) || !lOClient.Connected)
                    {
                        lOClient.Close();
                        Thread.Sleep(1000);

                        continue;
                    }

                    lOClient.EndConnect(lOResult);
                }
                catch (Exception lOError) when (lOError is SocketException || lOError is ObjectDisposedException || lOError is IOException)
                {
                    lOClient.Close();
                    Thread.Sleep(1000);

                    continue;
                }

                Log("connected to " + psHost + ":" + piPort);
                fRunConnection(lOClient);

                if (!mbStop)
                    Thread.Sleep(1000);
            }
        }

        /// <summary>Reads frames until the connection ends; queues a connected and a disconnected
        /// marker around them.</summary>
        private void fRunConnection(TcpClient pOClient)
        {
            pOClient.NoDelay = true;
            mOClient = pOClient;
            Interlocked.Exchange(ref miState, (int)StateEnum.Connected);
            mOInbound.Enqueue(new[] { (byte)CoopProtocol.Msg.LocalConnected });

            try
            {
                NetworkStream lOStream = pOClient.GetStream();
                byte[] lyHeader = new byte[2];

                while (!mbStop)
                {
                    if (!fReadExact(lOStream, lyHeader, 2))
                        break;

                    int liLength = lyHeader[0] | (lyHeader[1] << 8);

                    if (liLength == 0 || liLength > CoopProtocol.MaxFrame)
                    {
                        Log("bad frame length " + liLength + " - dropping the connection");

                        break;
                    }

                    byte[] lyPayload = new byte[liLength];

                    if (!fReadExact(lOStream, lyPayload, liLength))
                        break;

                    BytesReceived += 2 + liLength;
                    mOInbound.Enqueue(lyPayload);
                }
            }
            catch (Exception lOError) when (lOError is IOException || lOError is SocketException || lOError is ObjectDisposedException || lOError is InvalidOperationException)
            {
                Log("connection ended: " + lOError.Message);
            }

            fDrop(pOClient);
            mOInbound.Enqueue(new[] { (byte)CoopProtocol.Msg.LocalDisconnected });

            if (!mbStop)
                Interlocked.Exchange(ref miState, IsHost ? (int)StateEnum.Listening : (int)StateEnum.Connecting);
        }

        private static bool fReadExact(NetworkStream pOStream, byte[] pyBuffer, int piCount)
        {
            int liRead = 0;

            while (liRead < piCount)
            {
                int liNow = pOStream.Read(pyBuffer, liRead, piCount - liRead);

                if (liNow <= 0)
                    return false;

                liRead += liNow;
            }

            return true;
        }

        private void fDrop(TcpClient pOClient)
        {
            if (pOClient == null)
                return;

            try
            {
                pOClient.Close();
            }
            catch (SocketException)
            {
            }

            if (ReferenceEquals(mOClient, pOClient))
                mOClient = null;
        }
    }
}
