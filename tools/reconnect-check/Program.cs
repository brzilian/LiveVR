using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using LiveVR.Net;
using UnityEngine;

// The client's frames, with the Remote Script's messages handed straight to it. What the client
// sends goes over a real socket on this computer, so the script's side sees real packets.
static class Program
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static int _failed;

    static void Same(string what, string expected, string got)
    {
        bool same = expected == got;
        if (!same) _failed++;
        Console.WriteLine($"{(same ? "ok  " : "FAIL")} {what}: {got}{(same ? "" : $"   expected {expected}")}");
    }

    /// <summary>The pads' part of the script, as remote_script/LiveVR does it, in one Live set.</summary>
    sealed class Script
    {
        public string Track = "", Kit = "";
        public int[] Banks = new int[0];
        public int Mode = -1, Hellos;
        int _id, _ticks;
        string _shown;
        bool _registered;

        public void Hear(string address, List<object> a)
        {
            _registered = true;
            if (address == "/livevr/hello") Hellos++;
            if (address != "/livevr/pads/mode") return;
            Mode = (int)a[0];
            _ticks = 0;
        }

        /// <summary>Ten times a second.</summary>
        public void Tick(Action<string, object[]> send)
        {
            if (!_registered) return;
            send("/livevr/playing", new object[] { 0 });
            if (Mode < 0) return;
            bool refresh = _ticks++ % 12 == 0;
            string shown = Track + Kit;
            if (shown != _shown)
            {
                _shown = shown;
                _id++;
                refresh = true;
            }
            if (!refresh) return;
            send("/livevr/pads/track", new object[] { _id, Mode, Track, Kit == "" ? -1 : 0xFF0000, Kit, 1 });
            foreach (int bank in Banks)
            {
                var a = new List<object> { _id, bank };
                for (int i = 0; i < 16; i++) { a.Add(i == 0 ? Kit + " drum" : ""); a.Add(i == 0 ? 1 : -1); }
                send("/livevr/pads/bank", a.ToArray());
            }
        }
    }

    sealed class Sim
    {
        public readonly LiveClient Client = new LiveClient();
        public Script Script;
        public readonly HashSet<int> Ids = new HashSet<int>();
        readonly Socket _port = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        readonly UdpEndpoint _udp = new UdpEndpoint();
        readonly byte[] _buffer = new byte[2048];
        int _frame;

        public Sim(Script script)
        {
            Script = script;
            _port.Bind(new IPEndPoint(IPAddress.Loopback, 0));
            var bridge = new BridgeClient();
            Set(bridge, "Bridge", new IPEndPoint(IPAddress.Loopback, 9000));
            Set(bridge, "OscPort", ((IPEndPoint)_port.LocalEndPoint).Port);
            Client.bridge = bridge;
            typeof(LiveClient).GetField("_udp", Any).SetValue(Client, _udp);
            Call("Awake");
            Client.SetPadsMode(LiveClient.PadsDrum, false);
        }

        static void Set(object o, string property, object value) => o.GetType().GetProperty(property).SetValue(o, value);
        void Call(string method) => typeof(LiveClient).GetMethod(method, Any).Invoke(Client, null);

        /// <summary>Lets time pass. A null script is Live busy opening a set.</summary>
        public Sim Run(float seconds, bool lose = false)
        {
            for (int end = _frame + (int)(seconds * 50f); _frame < end; _frame++)
            {
                Time.unscaledTime = 100f + _frame / 50f;
                Call("Update");
                Ids.Add(Client.PadsTrack.Id);
                while (_port.Available > 0)
                {
                    int n = _port.Receive(_buffer);
                    if (Osc.TryDecode(_buffer, n, out var address, out var args)) Script?.Hear(address, args);
                }
                if (_frame % 5 == 0)
                    Script?.Tick((address, args) =>
                    {
                        if (lose && address.StartsWith("/livevr/pads/")) return;
                        byte[] data = Osc.Encode(address, args);
                        _udp.Inbox.Enqueue(new UdpEndpoint.Datagram(data, data.Length, null, 0));
                    });
            }
            return this;
        }

        public string Shown => $"{Client.PadsTrack.Name}/{Client.PadsTrack.Instrument} {string.Join(",", Client.DrumBanks.Select(b => b.Key + " " + b.Value[0].Name))}";
        public void Close() { _udp.Dispose(); _port.Close(); }
    }

    static Script Kit(string track, string kit, params int[] banks) => new Script { Track = track, Kit = kit, Banks = banks };

    static int Main()
    {
        const string Before = "Drums/808 36 808 drum,52 808 drum";
        var sim = new Sim(Kit("Drums", "808", 36, 52)).Run(2f);
        Same("start", Before, sim.Shown);
        Same("one hello", "1", sim.Script.Hellos.ToString());

        // Another set, open again so soon that the client never counts Live as gone.
        int id = sim.Client.PadsTrack.Id;
        sim.Script = null;
        sim.Run(1f);
        sim.Script = Kit("Beat", "909", 36);
        sim.Run(3.5f);
        Same("another set, opened fast", "Beat/909 36 909 drum", sim.Shown);
        Same("  counts as another track", "True", (sim.Client.PadsTrack.Id != id).ToString());
        Same("  one hello", "1", sim.Script.Hellos.ToString());

        // An empty set, then a kit onto its empty track.
        sim.Script = new Script();
        sim.Run(3.5f);
        Same("an empty set", "/ ", sim.Shown);
        sim.Script.Track = "1-MIDI"; sim.Script.Kit = "Kit"; sim.Script.Banks = new[] { 36 };
        sim.Run(0.5f);
        Same("a kit onto the empty track", "1-MIDI/Kit 36 Kit drum", sim.Shown);

        // A kit loaded before the client has noticed the new set.
        sim.Script = new Script();
        sim.Run(1f);
        sim.Script.Track = "2-MIDI"; sim.Script.Kit = "Other"; sim.Script.Banks = new[] { 52 };
        sim.Run(3f);
        Same("a new set and a kit at once", "2-MIDI/Other 52 Other drum", sim.Shown);

        // The same names, but fewer drums: none of the old ones stay.
        sim.Script = Kit("Drums", "808", 36, 52);
        sim.Run(4f);
        sim.Script = Kit("Drums", "808", 36);
        sim.Run(4f);
        Same("the same names, fewer drums", "Drums/808 36 808 drum", sim.Shown);

        // A slow load: the client loses Live and finds it again.
        sim.Script = null;
        sim.Run(8f);
        sim.Script = Kit("Slow", "707", 36);
        sim.Run(4f);
        Same("another set, opened slowly", "Slow/707 36 707 drum", sim.Shown);

        // Lost packets are not another set: the track must stay, or a held note would be cut off.
        sim.Ids.Clear();
        sim.Run(3.2f, lose: true).Run(2f);
        Same("lost packets", "Slow/707 36 707 drum", sim.Shown);
        Same("  still the same track", "1", sim.Ids.Count.ToString());
        sim.Script.Hellos = 0;
        sim.Run(30f);
        Same("no hello while all is well", "0", sim.Script.Hellos.ToString());
        sim.Close();

        Console.WriteLine(_failed == 0 ? "All good." : $"{_failed} failed.");
        return _failed == 0 ? 0 : 1;
    }
}
