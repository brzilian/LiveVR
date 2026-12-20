using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace LiveVR.Net
{
    /// <summary>
    /// A UDP socket with a background receive thread. Each datagram is stamped with
    /// MonoClock the moment it arrives, then queued for the main thread.
    /// </summary>
    public sealed class UdpEndpoint : IDisposable
    {
        public readonly struct Datagram
        {
            public readonly byte[] Data;
            public readonly int Length;
            public readonly IPEndPoint From;
            public readonly long ReceivedMicros;

            public Datagram(byte[] data, int length, IPEndPoint from, long receivedMicros)
            {
                Data = data; Length = length; From = from; ReceivedMicros = receivedMicros;
            }
        }

        readonly Socket _socket;
        readonly Thread _thread;
        volatile bool _running = true;

        public readonly ConcurrentQueue<Datagram> Inbox = new ConcurrentQueue<Datagram>();

        public UdpEndpoint(int localPort = 0, bool broadcast = false)
        {
            _socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            _socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            if (broadcast) _socket.EnableBroadcast = true;
            _socket.Bind(new IPEndPoint(IPAddress.Any, localPort));
            _socket.ReceiveTimeout = 250;
            _thread = new Thread(ReceiveLoop) { IsBackground = true, Name = "LiveVR UDP " + localPort };
            _thread.Start();
        }

        public int LocalPort => ((IPEndPoint)_socket.LocalEndPoint).Port;

        public void Send(byte[] data, IPEndPoint to)
        {
            try { _socket.SendTo(data, to); }
            catch (SocketException) { /* network down; the caller notices from missing replies */ }
            catch (ObjectDisposedException) { }
        }

        void ReceiveLoop()
        {
            var buffer = new byte[2048];
            EndPoint from = new IPEndPoint(IPAddress.Any, 0);
            while (_running)
            {
                try
                {
                    int n = _socket.ReceiveFrom(buffer, ref from);
                    long t = MonoClock.NowMicros;
                    var copy = new byte[n];
                    Buffer.BlockCopy(buffer, 0, copy, 0, n);
                    Inbox.Enqueue(new Datagram(copy, n, (IPEndPoint)from, t));
                }
                catch (SocketException) { /* timeout or ICMP unreachable: keep going */ }
                catch (ObjectDisposedException) { return; }
            }
        }

        public void Dispose()
        {
            _running = false;
            _socket.Close();
        }
    }
}
