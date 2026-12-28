using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using LiveVR.Interaction;
using LiveVR.Net;

static class Program
{
    static int _failed;

    static void Same(string what, object expected, object got)
    {
        bool same = Equals(expected.ToString(), got.ToString());
        if (!same) _failed++;
        Console.WriteLine($"{(same ? "ok  " : "FAIL")} {what}: {got}{(same ? "" : $"   expected {expected}")}");
    }

    // -- What is said about a drop -------------------------------------------

    /// <summary>What shows, each time it changes, with the time. "live+" at a time means Live is back, "bridge-" that the bridge is gone.</summary>
    static string Watch(float until, params (float at, string what)[] events)
    {
        var w = new ConnectionWatch();
        bool bridge = false, live = false;
        string last = "", log = "";
        int next = 0;
        for (int i = 0; i <= until * 50f; i++)
        {
            float t = i / 50f;
            while (next < events.Length && t >= events[next].at - 0.001f)
            {
                string what = events[next++].what;
                if (what == "close") w.Close();
                else if (what.StartsWith("bridge")) bridge = what.EndsWith("+");
                else live = what.EndsWith("+");
            }
            w.Step(t, bridge, live);
            string now = w.Back ? "back" : w.Panel ? "panel " + w.Shown : w.Banner ? "banner " + w.Shown : "-";
            if (now != last) log += (log == "" ? "" : ", ") + FormattableString.Invariant($"{t:0.0} {now}");
            last = now;
        }
        return log;
    }

    static void CheckWatch()
    {
        var up = new[] { (0f, "bridge+"), (0f, "live+") };
        string Drop(float until, params (float, string)[] e) => Watch(until, up.Concat(e).ToArray());
        Same("all is well", "0.0 -", Drop(9f));
        Same("a hiccup says nothing", "0.0 -", Drop(9f, (2f, "bridge-"), (2.3f, "bridge+")));
        Same("a short drop", "0.0 -, 2.4 banner Everything, 3.5 back, 5.3 -",
            Drop(9f, (2f, "bridge-"), (2f, "live-"), (3f, "bridge+"), (3.5f, "live+")));
        Same("a long one", "0.0 -, 2.4 banner Everything, 5.5 panel Everything, 8.0 back, 9.8 -",
            Drop(12f, (2f, "bridge-"), (2f, "live-"), (8f, "bridge+"), (8f, "live+")));
        Same("closed: the banner stays, the panel doesn't return", "0.0 -, 2.4 banner Everything, 5.5 panel Everything, 6.0 banner Everything, 9.0 back, 10.8 -",
            Drop(12f, (2f, "bridge-"), (2f, "live-"), (6f, "close"), (9f, "bridge+"), (9f, "live+")));
        Same("the next drop opens it again", "0.0 -, 2.4 banner Live, 5.5 panel Live, 6.0 banner Live, 7.0 back, 8.8 -, 10.4 banner Live, 13.5 panel Live",
            Drop(14f, (2f, "live-"), (6f, "close"), (7f, "live+"), (10f, "live-")));
        Same("only the bridge", "0.0 -, 2.4 banner Bridge, 5.5 panel Bridge", Drop(9f, (2f, "bridge-")));
        Same("the network: Live is noticed later", "0.0 -, 2.4 banner Bridge, 3.0 banner Everything, 5.5 panel Everything",
            Drop(9f, (2f, "bridge-"), (3f, "live-")));
        Same("the bridge returns, Live doesn't", "0.0 -, 2.4 banner Everything, 5.5 panel Everything, 8.5 panel Live",
            Drop(12f, (2f, "bridge-"), (2f, "live-"), (6f, "bridge+")));
        Same("a quick start says nothing", "0.0 -", Watch(5f, (0.1f, "bridge+"), (0.8f, "live+")));
        Same("a start without the Mac", "0.0 -, 1.2 banner Everything, 3.5 panel Everything", Watch(9f));
        Same("a slow start isn't 'connected again'", "0.0 -, 1.2 banner Everything, 2.0 -", Watch(5f, (2f, "bridge+"), (2f, "live+")));
    }

    // -- Where the panel opens -------------------------------------------------

    /// <summary>Runs the head's path and tells where the panel ends up, seen from the head's last place.</summary>
    static string Place(float seconds, Func<float, (float x, float y, float z, float yaw, float pitch)> path, float touchAt = 99f)
    {
        var place = new EyeLevel(0.44f);
        (float x, float y, float z, float yaw, float pitch) h = default;
        for (int i = 0; i <= seconds * 90f; i++)
        {
            float t = i / 90f, rad = MathF.PI / 180f;
            h = path(t);
            var gaze = new System.Numerics.Vector3(MathF.Sin(h.yaw * rad) * MathF.Cos(h.pitch * rad), MathF.Sin(h.pitch * rad), MathF.Cos(h.yaw * rad) * MathF.Cos(h.pitch * rad));
            place.Step(t, new System.Numerics.Vector3(h.x, h.y, h.z), gaze, t >= touchAt);
        }
        float up = place.Position.Y - h.y;
        float side = MathF.Atan2(place.Position.X - h.x, place.Position.Z - h.z) * 180f / MathF.PI - h.yaw;
        return FormattableString.Invariant($"{MathF.Round(up * 100f) + 0f:0} cm up, {MathF.Round(side) + 0f:0} deg aside, {(place.Settled ? "stays" : "follows")}");
    }

    static void CheckPlace()
    {
        const string Front = "0 cm up, 0 deg aside, stays";
        float Tremor(float t) => 0.001f * MathF.Sin(t * 7f);
        Same("opens ahead at eye level", Front, Place(3f, t => (Tremor(t), 1.2f, 0, 30f, 0)));
        Same("the headset first reports the floor", Front, Place(6f, t => t < 3f ? (0, 0, 0, 0, 0) : (0.5f, 1.2f + Tremor(t), 0.2f, 80f, 0)));
        Same("the floor, and already trembling", Front, Place(6f, t => t < 3f ? (Tremor(t), 0, 0, 0, 0) : (0.5f, 1.2f + Tremor(t), 0.2f, 80f, 0)));
        Same("the headset lies on a desk", "0 cm up, 0 deg aside, follows", Place(9f, t => (0, 0.75f, 0, 0, 0)));
        // It may stop up to 4 cm and 10 degrees off: less than that isn't worth moving for.
        string donned = Place(9f, t => t < 3f ? (0, 0.75f, 0, -60f, -40f)
            : t < 5f ? (0, 0.75f + (t - 3f) * 0.225f, 0, -60f + (t - 3f) * 30f, -40f + (t - 3f) * 20f) : (Tremor(t), 1.2f, 0, 0, 0));
        var off = Regex.Matches(donned, @"-?\d+");
        Same("put on slowly, from the desk", true, donned.EndsWith("stays") && Math.Abs(int.Parse(off[0].Value)) <= 4 && Math.Abs(int.Parse(off[1].Value)) <= 10);
        Same("looking down at first", Front, Place(6f, t => (Tremor(t), 1.2f, 0, 0, t < 3f ? -60f : 0)));
        Same("then a look at the Mac: it stays", "0 cm up, -50 deg aside, stays", Place(6f, t => (Tremor(t), 1.2f, 0, t < 3f ? 0 : 50f, 0)));
        Same("a finger comes near: it stays at once", "0 cm up, -50 deg aside, stays", Place(2f, t => (Tremor(t), 1.2f, 0, t < 1f ? 0 : 50f, 0), touchAt: 0.5f));
    }

    // -- The real client and the real bridge ---------------------------------

    static readonly string Root = FindRoot();
    static readonly string Home = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "livevr-check-" + Guid.NewGuid().ToString("N"))).FullName;
    static readonly Stopwatch Clock = Stopwatch.StartNew();
    static readonly List<string> Said = new List<string>();
    static BridgeClient _client;

    static string FindRoot()
    {
        string at = Directory.GetCurrentDirectory();
        while (!Directory.Exists(Path.Combine(at, "bridge", "livevr_bridge"))) at = Path.GetDirectoryName(at) ?? throw new Exception("run it inside the repo");
        return at;
    }

    static Process Python(string arguments, string folder)
    {
        var info = new ProcessStartInfo("python3", arguments)
        {
            WorkingDirectory = Path.Combine(Root, folder), RedirectStandardError = true, RedirectStandardOutput = true,
        };
        info.Environment["HOME"] = Home; // so that it pairs in an empty folder
        return Process.Start(info);
    }

    static int FreePort()
    {
        using var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        s.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)s.LocalEndPoint).Port;
    }

    static Process StartBridge(int notes, int discovery)
    {
        var p = Python($"-u -m livevr_bridge --dry-run --no-log --notes-port {notes} --discovery-port {discovery}", "bridge");
        void Hear(object _, DataReceivedEventArgs e) { if (e.Data != null) lock (Said) Said.Add(e.Data); }
        p.ErrorDataReceived += Hear;
        p.OutputDataReceived += Hear;
        p.BeginErrorReadLine();
        p.BeginOutputReadLine();
        return p;
    }

    static void Stop(Process p)
    {
        p.Kill();
        p.WaitForExit();
    }

    static void Call(string method) =>
        typeof(BridgeClient).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_client, null);

    static BridgeClient NewClient(int discovery)
    {
        if (_client != null) Call("OnDisable");
        _client = new BridgeClient { discoveryPort = discovery };
        Call("Awake");
        Call("OnEnable");
        return _client;
    }

    /// <summary>Runs frames until it is so, at most this long. Returns how long it took, or -1.</summary>
    static double Until(Func<bool> so, double seconds = 8)
    {
        double from = Clock.Elapsed.TotalSeconds;
        while (Clock.Elapsed.TotalSeconds - from < seconds)
        {
            UnityEngine.Time.unscaledTime = 10f + (float)Clock.Elapsed.TotalSeconds;
            Call("Update");
            if (so()) return Clock.Elapsed.TotalSeconds - from;
            Thread.Sleep(10);
        }
        return -1;
    }

    static bool Soon(Func<bool> so, double seconds = 8) => Until(so, seconds) >= 0;

    static string Code()
    {
        string code = "";
        Soon(() =>
        {
            lock (Said)
                foreach (var line in Said)
                    if (Regex.Match(line, @"Pairing code:\s+(\d{3}) (\d{3})") is { Success: true } m) code = m.Groups[1].Value + m.Groups[2].Value;
            return code != "";
        }, 3);
        return code;
    }

    static void CheckPairing()
    {
        int notes = FreePort(), discovery = FreePort();
        var c = NewClient(discovery);
        Same("nothing to find yet", false, Soon(() => c.Found.Count > 0, 1.5));
        var bridge = StartBridge(notes, discovery);
        try
        {
            Same("finds the bridge", true, Soon(() => c.Found.Count == 1 && c.Found[0].CanPair));
            c.StartPairing(c.Found[0]);
            Same("the bridge shows a code", true, Soon(() => c.Pairing == BridgeClient.PairingState.TypeCode));
            string code = Code(), wrong = code == "000000" ? "000001" : "000000";
            for (int i = 1; i <= 5; i++)
            {
                c.TryCode(wrong);
                Soon(() => c.Pairing != BridgeClient.PairingState.Checking);
                Same($"wrong try {i}", i < 5 ? BridgeClient.PairingState.Wrong : BridgeClient.PairingState.NewCode, c.Pairing);
                Until(() => false, 1.1); // the bridge takes one try a second
            }
            Same("still not paired", true, c.Mac == null);
            c.TryCode(Code());
            Same("the new code pairs", true, Soon(() => c.Mac != null));
            Same("and connects", true, Soon(() => c.State == BridgeClient.LinkState.Connected));
            Same("pings are answered", true, Soon(() => c.PingRoundTrip.Count > 3 && c.Clock.Valid));
            c.SendNote(36, 100);
            Same("a note is played", true, Soon(() => c.NoteRoundTrip.Count == 1));
            c.SendNote(36, 0);

            using (var script = Python($"-c \"import sys; sys.path.insert(0, 'LiveVR'); import pairing; print(pairing.is_paired('{c.Mac.Key}'), pairing.is_paired('00'))\"", "remote_script"))
                Same("the Live script knows this headset, and no other", "True False", script.StandardOutput.ReadToEnd().Trim());

            Stop(bridge);
            double lost = Until(() => c.State == BridgeClient.LinkState.Lost);
            Same("a stopped bridge is noticed in 1 to 2 s", true, lost > 1 && lost < 2);
            Same("the Mac's address is kept for Live", true, c.Bridge != null);
            bridge = StartBridge(notes, discovery);
            Same("it connects again by itself", true, Soon(() => c.State == BridgeClient.LinkState.Connected));

            c = NewClient(discovery);
            Same("the next start needs no code", true, c.Mac != null && Soon(() => c.State == BridgeClient.LinkState.Connected, 3));

            // The Mac forgets the headset.
            Stop(bridge);
            Python("-m livevr_bridge --forget", "bridge").WaitForExit();
            bridge = StartBridge(notes, discovery);
            Same("a forgotten headset is told so", true, Soon(() => c.Refused));
            int sent = c.NoteRoundTrip.Count;
            c.SendNote(36, 100);
            Same("and plays nothing", false, Soon(() => c.NoteRoundTrip.Count > sent, 1));
        }
        finally
        {
            Stop(bridge);
            Call("OnDisable");
            Directory.Delete(Home, true);
        }
    }

    static int Main()
    {
        CheckWatch();
        CheckPlace();
        CheckPairing();
        Console.WriteLine(_failed == 0 ? "All good." : $"{_failed} failed.");
        return _failed == 0 ? 0 : 1;
    }
}
