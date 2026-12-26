using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using LiveVR.Interaction;

// Made-up presses at 90 frames a second. Live answers a tenth of a second later, as it does.
static class Program
{
    const float Dt = 1f / 90f;
    static int _failed;

    static void Same(string what, string expected, string got)
    {
        bool same = expected == got;
        if (!same) _failed++;
        Console.WriteLine($"{(same ? "ok  " : "FAIL")} {what}: {got}{(same ? "" : $"   expected {expected}")}");
    }

    static string Text(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>Holds Stop for some seconds. Returns how often it stopped, and whether the hint shows after.</summary>
    static string Hold(float seconds)
    {
        var hold = new HoldButton();
        float now = 5f, end = now + seconds;
        int stops = 0;
        hold.Press(now);
        for (; now < end; now += Dt) if (hold.Step(now)) stops++;
        hold.Release(now);
        for (float t = now; t < now + 1f; t += Dt) if (hold.Step(t)) stops++;
        return $"{stops} {(hold.Hint(now + 1f) ? "hint" : "no hint")} {(hold.Hint(now + 2f) ? "hint" : "no hint")}";
    }

    /// <summary>The tempo buttons with a Live that takes a tenth of a second, or none at all.</summary>
    sealed class Sim
    {
        public float Now = 10f, Live;
        public bool Deaf;
        public int DropNext;
        public readonly List<float> Sent = new List<float>();
        public readonly TempoControl Control;
        readonly Queue<(float at, float bpm)> _wire = new Queue<(float, float)>();

        public Sim(float live, bool tenths = false)
        {
            Live = live;
            Control = new TempoControl(bpm =>
            {
                Sent.Add(bpm);
                if (DropNext > 0) DropNext--;
                else if (!Deaf) _wire.Enqueue((Now + 0.1f, bpm));
            }) { Tenths = tenths };
        }

        public Sim Wait(float seconds)
        {
            for (float end = Now + seconds; Now < end;)
            {
                Now += Dt;
                while (_wire.Count > 0 && _wire.Peek().at <= Now) Live = _wire.Dequeue().bpm;
                Control.Step(Now, Live);
            }
            return this;
        }

        public Sim Press(int direction, float held = 0.05f)
        {
            Control.Press(Now, direction, Live);
            Wait(held);
            Control.Release();
            return this;
        }

        public string Shown => Text(Control.Tempo(Live));
    }

    static string Taps(params float[] at)
    {
        var tap = new TapTempo();
        return string.Join(" ", at.Select(t => { double b = tap.Tap(t); return b > 0 ? Text(b) : tap.Count + "/4"; }));
    }

    static int Main()
    {
        Same("a quick touch doesn't stop", "0 hint no hint", Hold(0.1f));
        Same("just short of half a second", "0 hint no hint", Hold(0.45f));
        Same("held", "1 no hint no hint", Hold(0.6f));
        Same("held for long stops once", "1 no hint no hint", Hold(3f));

        Same("up one", "121.00", new Sim(120f).Press(1).Shown);
        Same("up to the next whole", "121.00", new Sim(120.4f).Press(1).Shown);
        Same("down to the next whole", "120.00", new Sim(120.4f).Press(-1).Shown);
        Same("up a tenth", "120.10", new Sim(120f, true).Press(1).Shown);
        Same("ten tenths up", "121.00", Enumerable.Range(0, 10).Aggregate(new Sim(120f, true), (s, _) => s.Press(1)).Shown);
        Same("ten tenths down", "119.00", Enumerable.Range(0, 10).Aggregate(new Sim(120f, true), (s, _) => s.Press(-1)).Shown);
        Same("three quick presses add up", "123.00", new Sim(120f).Press(1).Press(1).Press(1).Shown);
        var quick = new Sim(120f).Press(1).Press(1).Press(1).Wait(0.5f);
        Same("and Live has them", "123.00 3", Text(quick.Live) + " " + quick.Sent.Count);
        Same("held for a second", "126.00", new Sim(120f).Press(1, 0.95f).Shown);
        Same("and it stops when let go", "126.00", new Sim(120f).Press(1, 0.95f).Wait(1f).Shown);
        Same("highest", "999.00", new Sim(998.5f).Press(1).Press(1).Shown);
        Same("lowest", "20.00", new Sim(20.5f).Press(-1).Press(-1).Shown);
        var lost = new Sim(120f) { DropNext = 1 };
        Same("a lost message is sent again", "121.00 2", Text(lost.Press(1).Wait(0.5f).Live) + " " + lost.Sent.Count);
        Same("Live refuses: back to its tempo", "120.00", new Sim(120f) { Deaf = true }.Press(1).Wait(1.5f).Shown);
        var mac = new Sim(120f).Press(1).Wait(0.5f);
        mac.Live = 98.5f;
        Same("changed on the Mac", "98.50", mac.Wait(0.1f).Shown);

        Same("taps at 120", "1/4 2/4 3/4 120.00 120.00", Taps(0f, 0.5f, 1f, 1.5f, 2f));
        Same("a pause starts again", "1/4 2/4 3/4 1/4", Taps(0f, 0.5f, 1f, 3.1f));
        Same("a missed tap starts again", "1/4 2/4 3/4 1/4", Taps(0f, 0.5f, 1f, 2f));
        Same("a stray tap before the count", "1/4 2/4 1/4 2/4 3/4 100.00", Taps(0f, 0.3f, 1.5f, 2.1f, 2.7f, 3.3f));
        var tapped = new Sim(120f);
        tapped.Control.SetRounded(tapped.Now, 127.46);
        Same("rounded to 1", "127.00", tapped.Shown);
        tapped.Control.Tenths = true;
        tapped.Control.SetRounded(tapped.Now, 127.46);
        Same("rounded to 0.1", "127.50", tapped.Shown);
        var late = new Random(1);
        // Every tap seen 110 ms late, give or take 10 ms: eight of them still land on the tempo.
        var tap = new TapTempo();
        double bpm = 0;
        for (int i = 0; i < 8; i++) bpm = tap.Tap(i * 60f / 128f + 0.11f + ((float)late.NextDouble() - 0.5f) * 0.02f);
        Same("late and unsteady taps at 128", "True", (Math.Abs(bpm - 128) < 1).ToString());

        var order = new List<string>();
        for (int v = 1; v >= 0; v = LaunchQuantization.Next(v, 1)) order.Add(LaunchQuantization.Name(v));
        Same("launch, more often", "8 Bars, 4 Bars, 2 Bars, 1 Bar, 1/2, 1/2T, 1/4, 1/4T, 1/8, 1/8T, 1/16, 1/16T, 1/32, None", string.Join(", ", order));
        Same("back from None", "1/32", LaunchQuantization.Name(LaunchQuantization.Next(0, -1)));
        Same("nothing before 8 Bars", "-1", LaunchQuantization.Next(1, -1).ToString());
        var launch = new LaunchQuantization();
        launch.Move(1f, 4, 1);
        Same("two quick presses from 1 Bar", "1/2T", LaunchQuantization.Name(launch.Move(1.05f, 4, 1)));
        Same("Live doesn't take it", "1 Bar", LaunchQuantization.Name(launch.Value(3f, 4)));

        Console.WriteLine(_failed == 0 ? "All as designed." : $"{_failed} failed.");
        return _failed == 0 ? 0 : 1;
    }
}
