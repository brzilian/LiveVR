using System.Collections.Generic;
using System.Net;
using UnityEngine;

namespace LiveVR.Net
{
    /// <summary>
    /// Sends pad notes to the Mac bridge and measures how long they take.
    /// Finds the bridge by broadcast (or uses a typed IP), keeps a clock offset with
    /// pings, and turns each NOTE_ACK into a press-to-MIDI time.
    /// </summary>
    public class BridgeClient : MonoBehaviour
    {
        [Tooltip("Mac IP address. Leave empty to find the bridge by broadcast.")]
        public string manualHost = "";
        public int discoveryPort = BridgeProtocol.DefaultDiscoveryPort;
        public int notesPort = BridgeProtocol.DefaultNotesPort;
        [Tooltip("Pings per second, for the clock offset and to show the link is alive.")]
        public float pingRate = 5f;

        public enum LinkState { Searching, Connected, Lost }

        public LinkState State { get; private set; } = LinkState.Searching;
        public IPEndPoint Bridge { get; private set; }
        public string BridgeName { get; private set; } = "";
        public int OscPort { get; private set; } = BridgeProtocol.DefaultOscPort;
        public ClockSync Clock { get; } = new ClockSync();

        /// <summary>Headset press to MIDI out on the Mac, one way, using the clock offset.</summary>
        public LatencyStats PressToMidi { get; } = new LatencyStats();
        /// <summary>Headset press to NOTE_ACK back at the headset. Needs no clock sync.</summary>
        public LatencyStats NoteRoundTrip { get; } = new LatencyStats();
        public LatencyStats PingRoundTrip { get; } = new LatencyStats(200);
        public int NotesSent { get; private set; }
        public int AcksLost { get; private set; }

        UdpEndpoint _udp;
        uint _seq;
        float _nextPing, _nextDiscover, _lastReply = -100f;
        readonly Dictionary<uint, (long offset, bool valid, bool on)> _pending = new Dictionary<uint, (long, bool, bool)>();

        void OnEnable()
        {
            _udp = new UdpEndpoint(0, broadcast: true);
        }

        void OnDisable()
        {
            if (_udp != null && Bridge != null)
                _udp.Send(BridgeProtocol.PackHeaderOnly(BridgeProtocol.Bye), Bridge);
            _udp?.Dispose();
            _udp = null;
        }

        void OnApplicationPause(bool paused)
        {
            // Headset taken off or app backgrounded: ask the bridge to release any held notes.
            if (paused && _udp != null && Bridge != null)
                _udp.Send(BridgeProtocol.PackHeaderOnly(BridgeProtocol.Bye), Bridge);
        }

        public void SendNote(int note, int velocity, int channel = 0) => Send(note, velocity, channel, null);

        /// <summary>
        /// Starts a note on an MPE channel (see <see cref="MpeChannels"/>) with its own pitch bend,
        /// in semitones. End it with <see cref="SendNote"/> on the same channel.
        /// </summary>
        public void SendBentNote(int note, int velocity, int channel, int semitones) => Send(note, velocity, channel, (short)(semitones * 100));

        void Send(int note, int velocity, int channel, short? cents)
        {
            if (_udp == null || Bridge == null) return;
            long tPress = MonoClock.NowMicros;
            _seq++;
            bool valid = Clock.Valid;
            long offset = Clock.OffsetMicros;
            byte flags = valid ? BridgeProtocol.FlagOffsetValid : (byte)0;
            _udp.Send(cents == null
                ? BridgeProtocol.PackNote(_seq, tPress, offset, (byte)channel, (byte)note, (byte)velocity, flags)
                : BridgeProtocol.PackBentNote(_seq, tPress, offset, (byte)channel, (byte)note, (byte)velocity, flags, cents.Value), Bridge);
            _pending[_seq] = (offset, valid, velocity > 0);
            if (velocity > 0) NotesSent++;
            if (_pending.Count > 256) { _pending.Clear(); }
        }

        public void ResetStats()
        {
            PressToMidi.Clear();
            NoteRoundTrip.Clear();
            NotesSent = 0;
            AcksLost = 0;
        }

        void Update()
        {
            if (_udp == null) return;
            float now = Time.unscaledTime;

            while (_udp.Inbox.TryDequeue(out var d)) Handle(d, now);

            // A typed address wins over discovery. Read here, not in OnEnable, so code that
            // adds this component can still set manualHost.
            if (Bridge == null && !string.IsNullOrWhiteSpace(manualHost) &&
                IPAddress.TryParse(manualHost.Trim(), out var typed))
            {
                Bridge = new IPEndPoint(typed, notesPort);
                BridgeName = manualHost.Trim();
            }

            if (Bridge == null)
            {
                if (now >= _nextDiscover)
                {
                    _nextDiscover = now + 1f;
                    var packet = BridgeProtocol.PackHeaderOnly(BridgeProtocol.Discover);
                    foreach (var target in DiscoveryTargets())
                        _udp.Send(packet, new IPEndPoint(target, discoveryPort));
                }
                return;
            }

            if (now >= _nextPing)
            {
                _nextPing = now + 1f / Mathf.Max(0.5f, pingRate);
                _udp.Send(BridgeProtocol.PackPing(++_seq, MonoClock.NowMicros), Bridge);
            }

            var newState = now - _lastReply < 1.5f ? LinkState.Connected
                : State == LinkState.Searching ? LinkState.Searching : LinkState.Lost;
            if (newState != State)
            {
                State = newState;
                if (State == LinkState.Lost) Clock.Reset();
                // After a long silence, search again in case the Mac's address changed.
                if (State == LinkState.Lost && string.IsNullOrWhiteSpace(manualHost)) Bridge = null;
            }
        }

        List<IPAddress> _targets;

        /// <summary>
        /// Where discovery packets go. macOS refuses 255.255.255.255 ("No route to host"),
        /// so each IPv4 interface's subnet broadcast is tried too, and in the Editor also
        /// this machine, since the bridge usually runs on the same Mac.
        /// </summary>
        List<IPAddress> DiscoveryTargets()
        {
            if (_targets != null) return _targets;
            _targets = new List<IPAddress>();
            if (Application.isEditor) _targets.Add(IPAddress.Loopback);
            try
            {
                foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork ||
                            IPAddress.IsLoopback(ua.Address) || ua.IPv4Mask == null) continue;
                        var ip = ua.Address.GetAddressBytes();
                        var mask = ua.IPv4Mask.GetAddressBytes();
                        for (int i = 0; i < 4; i++) ip[i] = (byte)(ip[i] | ~mask[i]);
                        var broadcast = new IPAddress(ip);
                        if (!_targets.Contains(broadcast)) _targets.Add(broadcast);
                    }
                }
            }
            catch (System.Exception e)
            {
                // Some platforms can't list interfaces; the limited broadcast below still works there.
                Debug.Log($"[LiveVR] Could not list network interfaces: {e.Message}");
            }
            _targets.Add(IPAddress.Broadcast);
            return _targets;
        }

        void Handle(in UdpEndpoint.Datagram d, float now)
        {
            byte type = BridgeProtocol.PeekType(d.Data, d.Length);
            switch (type)
            {
                case BridgeProtocol.Hello:
                    if (Bridge == null && BridgeProtocol.TryReadHello(d.Data, d.Length, out int np, out int op, out string name))
                    {
                        Bridge = new IPEndPoint(d.From.Address, np);
                        OscPort = op;
                        BridgeName = name;
                        Debug.Log($"[LiveVR] Found bridge '{name}' at {d.From.Address}");
                    }
                    break;

                case BridgeProtocol.Pong:
                    if (BridgeProtocol.TryReadTimes(d.Data, d.Length, out _, out long t0, out long t1, out long t2))
                    {
                        Clock.Add(t0, t1, t2, d.ReceivedMicros);
                        PingRoundTrip.Add((d.ReceivedMicros - t0) / 1000.0);
                        _lastReply = now;
                    }
                    break;

                case BridgeProtocol.NoteAck:
                    if (BridgeProtocol.TryReadTimes(d.Data, d.Length, out uint seq, out long tPress, out _, out long tMidi)
                        && _pending.TryGetValue(seq, out var p))
                    {
                        _pending.Remove(seq);
                        _lastReply = now;
                        if (!p.on) break;
                        NoteRoundTrip.Add((d.ReceivedMicros - tPress) / 1000.0);
                        if (p.valid) PressToMidi.Add((tMidi - (tPress + p.offset)) / 1000.0);
                    }
                    break;
            }
        }
    }
}
