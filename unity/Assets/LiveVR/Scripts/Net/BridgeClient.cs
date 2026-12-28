using System.Collections.Generic;
using System.Net;
using UnityEngine;

namespace LiveVR.Net
{
    /// <summary>
    /// Sends pad notes to the Mac bridge and measures how long they take.
    /// Finds bridges by broadcast (or at a typed IP), pairs with one by a code, and from then on
    /// connects to that one by itself. Keeps a clock offset with pings, and turns each NOTE_ACK
    /// into a press-to-MIDI time.
    ///
    /// The Mac's address is kept while the bridge is away: Live has it too, and may still answer.
    /// </summary>
    public class BridgeClient : MonoBehaviour
    {
        [Tooltip("Mac IP address, for a network where the search finds nothing. It is asked as well as the broadcast.")]
        public string manualHost = "";
        public int discoveryPort = BridgeProtocol.DefaultDiscoveryPort;
        [Tooltip("Pings per second, for the clock offset and to show the link is alive.")]
        public float pingRate = 5f;

        public enum LinkState { Searching, Connected, Lost }

        /// <summary>Asking for a code, typing it, and what came of it.</summary>
        public enum PairingState { None, Asking, TypeCode, Checking, Wrong, NewCode, NoAnswer }

        /// <summary>The bridge counts as gone after this long without an answer, s.</summary>
        public const float QuietAfter = 1.5f;
        const float AskEvery = 0.5f, GiveUpAfter = 5f, FoundFor = 4f;

        public LinkState State { get; private set; } = LinkState.Searching;
        /// <summary>How long ago the bridge was noticed to be gone, s. 0 unless it is Lost.</summary>
        public float LostFor => State == LinkState.Lost ? Time.unscaledTime - _lostAt : 0f;
        /// <summary>The Mac this headset is paired with, or null.</summary>
        public PairedMac Mac { get; private set; }
        /// <summary>Where that Mac is, as far as we know. Null before pairing.</summary>
        public IPEndPoint Bridge { get; private set; }
        public string BridgeName => Mac != null ? Mac.Name : "";
        public int OscPort { get; private set; } = BridgeProtocol.DefaultOscPort;
        /// <summary>The Mac answers but doesn't know this headset any more: pair again.</summary>
        public bool Refused { get; private set; }

        /// <summary>The Macs that answer now, in the order they showed up.</summary>
        public List<FoundMac> Found { get; } = new List<FoundMac>();
        /// <summary>Search also while connected, to choose another Mac.</summary>
        [System.NonSerialized] public bool lookForOthers;
        public PairingState Pairing { get; private set; }
        public FoundMac PairingWith { get; private set; }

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
        float _nextPing, _nextDiscover, _nextConnect, _nextPairing, _pairingSince, _lostAt, _lastReply = -100f;
        byte[] _key, _pairing;
        uint _pairingSeq;
        readonly Dictionary<uint, (long offset, bool valid, bool on)> _pending = new Dictionary<uint, (long, bool, bool)>();

        void Awake()
        {
            var mac = PairedMac.Load();
            if (mac != null) Use(mac);
        }

        void Use(PairedMac mac)
        {
            Mac = mac;
            _key = mac.KeyBytes();
            Bridge = new IPEndPoint(IPAddress.Parse(mac.Address), mac.NotesPort);
            OscPort = mac.OscPort;
            State = LinkState.Searching;
            Refused = false;
            Clock.Reset();
            _nextConnect = 0f;
            _lastReply = -100f;
        }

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

        public void SendNote(int note, int velocity, int channel = 0)
        {
            if (_udp == null || Bridge == null) return;
            long tPress = MonoClock.NowMicros;
            _seq++;
            bool valid = Clock.Valid;
            long offset = Clock.OffsetMicros;
            _udp.Send(BridgeProtocol.PackNote(_seq, tPress, offset, (byte)channel, (byte)note, (byte)velocity,
                valid ? BridgeProtocol.FlagOffsetValid : (byte)0), Bridge);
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

            Found.RemoveAll(m => now - m.SeenAt > FoundFor && m != PairingWith);
            if ((State != LinkState.Connected || lookForOthers) && now >= _nextDiscover)
            {
                _nextDiscover = now + 1f;
                foreach (var target in DiscoveryTargets()) LookAt(target);
                if (TryTyped(manualHost, out var typed)) LookAt(typed);
            }
            StepPairing(now);
            if (Mac == null) return;

            if (State == LinkState.Connected && now - _lastReply >= QuietAfter)
            {
                State = LinkState.Lost;
                _lostAt = now;
                Clock.Reset();
            }
            if (State != LinkState.Connected)
            {
                if (now < _nextConnect) return;
                _nextConnect = now + AskEvery;
                _udp.Send(BridgeProtocol.PackConnect(_key), Bridge);
            }
            else if (now >= _nextPing)
            {
                _nextPing = now + 1f / Mathf.Max(0.5f, pingRate);
                _udp.Send(BridgeProtocol.PackPing(++_seq, MonoClock.NowMicros), Bridge);
            }
        }

        /// <summary>Four numbers with points between them. The usual parser also takes "192" for an address.</summary>
        public static bool TryTyped(string text, out IPAddress address)
        {
            address = null;
            return text != null && text.Trim().Split('.').Length == 4 && IPAddress.TryParse(text.Trim(), out address);
        }

        /// <summary>Asks one address for its bridge. If there is one it shows up in <see cref="Found"/>.</summary>
        public void LookAt(IPAddress address) =>
            _udp?.Send(BridgeProtocol.PackHeaderOnly(BridgeProtocol.Discover), new IPEndPoint(address, discoveryPort));

        // -- Pairing -----------------------------------------------------------

        /// <summary>Has the Mac show a code. The pairing there is now stays until the new one works.</summary>
        public void StartPairing(FoundMac mac)
        {
            PairingWith = mac;
            _pairing = BridgeProtocol.PackPairAsk(++_pairingSeq, Application.isEditor ? "Unity Editor" : "Quest 3");
            AskPairing(PairingState.Asking);
        }

        public void TryCode(string code)
        {
            if (PairingWith == null || Pairing == PairingState.Checking || code.Length != BridgeProtocol.CodeDigits) return;
            _pairing = BridgeProtocol.PackPairCode(++_pairingSeq, code);
            AskPairing(PairingState.Checking);
        }

        public void CancelPairing()
        {
            PairingWith = null;
            Pairing = PairingState.None;
        }

        void AskPairing(PairingState state)
        {
            Pairing = state;
            _pairingSince = Time.unscaledTime;
            _nextPairing = 0f;
        }

        void StepPairing(float now)
        {
            if (Pairing != PairingState.Asking && Pairing != PairingState.Checking) return;
            if (now - _pairingSince > GiveUpAfter)
            {
                Pairing = PairingState.NoAnswer;
                return;
            }
            if (now < _nextPairing) return;
            _nextPairing = now + AskEvery;
            _udp.Send(_pairing, PairingWith.Notes);
        }

        void HearPairing(uint seq, byte status, byte[] key)
        {
            if (PairingWith == null || seq != _pairingSeq || Pairing != PairingState.Asking && Pairing != PairingState.Checking) return;
            switch (status)
            {
                case BridgeProtocol.PairTypeCode: Pairing = PairingState.TypeCode; break;
                case BridgeProtocol.PairWrong: Pairing = PairingState.Wrong; break;
                case BridgeProtocol.PairNewCode: Pairing = PairingState.NewCode; break;
                case BridgeProtocol.PairOk:
                    if (State == LinkState.Connected) _udp.Send(BridgeProtocol.PackHeaderOnly(BridgeProtocol.Bye), Bridge);
                    var mac = new PairedMac
                    {
                        Id = PairingWith.Id, Name = PairingWith.Name, Address = PairingWith.Notes.Address.ToString(),
                        NotesPort = PairingWith.Notes.Port, OscPort = PairingWith.OscPort, Key = PairedMac.Hex(key),
                    };
                    mac.Save();
                    CancelPairing();
                    Use(mac);
                    Debug.Log($"[LiveVR] Paired with {mac.Name} at {mac.Address}");
                    break;
            }
        }

        void HearHello(in UdpEndpoint.Datagram d, float now)
        {
            if (!BridgeProtocol.TryReadHello(d.Data, d.Length, out int notes, out int osc, out string name, out string id)) return;
            var at = new IPEndPoint(d.From.Address, notes);
            var mac = Found.Find(m => id.Length > 0 ? m.Id == id : m.Notes.Address.Equals(at.Address));
            if (mac == null) Found.Add(mac = new FoundMac());
            mac.Id = id;
            mac.Name = name;
            mac.Notes = at;
            mac.OscPort = osc;
            mac.SeenAt = now;

            // Our Mac at another address: the router gave it a new one.
            if (Mac == null || id != Mac.Id || State == LinkState.Connected || Bridge.Equals(at) && OscPort == osc) return;
            Bridge = at;
            OscPort = osc;
            Refused = false; // whoever has the old address now said that
            _nextConnect = 0f;
        }

        void HearConnectAck(in UdpEndpoint.Datagram d, float now)
        {
            if (Mac == null || !d.From.Equals(Bridge)) return;
            Refused = d.Length < BridgeProtocol.ConnectAckSize || d.Data[4] != 1;
            if (Refused) return;
            _lastReply = now;
            State = LinkState.Connected;
            string address = Bridge.Address.ToString();
            if (Mac.Address == address && Mac.NotesPort == Bridge.Port && Mac.OscPort == OscPort) return;
            Mac.Address = address;
            Mac.NotesPort = Bridge.Port;
            Mac.OscPort = OscPort;
            Mac.Save();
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
                case BridgeProtocol.Hello: HearHello(d, now); break;
                case BridgeProtocol.ConnectAck: HearConnectAck(d, now); break;
                case BridgeProtocol.PairReply:
                    if (PairingWith != null && d.From.Equals(PairingWith.Notes) &&
                        BridgeProtocol.TryReadPairReply(d.Data, d.Length, out uint answered, out byte status, out var key))
                        HearPairing(answered, status, key);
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
