// Tap detection simulator. See tap-sim.csproj for what it is and how to run it.
using System;
using System.Collections.Generic;
using System.Linq;
using LiveVR.Interaction;

static class Program
{
    // ---- Finger motion (true fingertip pad height above the pad surface, meters) ----

    sealed class Scenario
    {
        public string Name;
        public Func<double, double> Height;
        public List<double> Impacts = new List<double>(); // when the real finger hits; empty = no note wanted
        public double Duration;
    }

    const double Contact = -0.0015; // the finger pad squashes a little on a hard tap

    static Scenario Taps(string name, double tapsPerSecond, double lift, int count)
    {
        // On a desk the finger rests briefly between strokes.
        double T = 1.0 / tapsPerSecond, c = Math.Min(0.06, T * 0.4), F = T - c, t0 = 1.0;
        var s = new Scenario { Name = name, Duration = t0 + count * T + 0.5 };
        for (int k = 0; k < count; k++) s.Impacts.Add(t0 + F / 2 + k * T);
        s.Height = t =>
        {
            if (t < t0 || t >= t0 + count * T) return lift;
            double q = (t - t0 + F / 2) % T;
            return q < F ? lift * Math.Sin(Math.PI * q / F) : Contact;
        };
        return s;
    }

    // Finger swoops down fast and stops above the pad without touching: any note is false.
    static Scenario HoverStop(string name, double stopAt)
    {
        const double period = 0.8, top = 0.045, tau = 0.04;
        var s = new Scenario { Name = name, Duration = 1 + 20 * period };
        s.Height = t =>
        {
            if (t < 1) return top;
            double q = (t - 1) % period;
            if (q < 0.4) return stopAt + (top - stopAt) * Math.Exp(-q / tau);
            return stopAt + (top - stopAt) * (q - 0.4) / 0.4;
        };
        return s;
    }

    static Scenario Rest()
    {
        var s = new Scenario { Name = "one tap, then rest 10 s", Duration = 11, Height = t => t < 1 ? 0.03 - 0.6 * (t - 0.95) * (t > 0.95 ? 1 : 0) : Contact };
        s.Impacts.Add(1.0);
        return s;
    }

    // ---- Hand tracker model ----

    sealed class Tracker
    {
        public string Name;
        public double RateHz, Latency, SmoothTau, Noise;
    }

    // ---- Detectors ----

    interface IDetector { bool Step(float time, float height); } // returns true on press

    sealed class NewDetector : IDetector
    {
        readonly TapTracker _t = new TapTracker();
        readonly TapSettings _s;
        public static readonly List<double> Gains = new List<double>();
        public NewDetector(TapSettings s) { _s = s; }
        public bool Step(float time, float height)
        {
            bool press = _t.Step(time, height, true, true, _s) == TapEvent.Press;
            if (_t.TakeEarlyGain(out float g)) Gains.Add(g * 1000);
            return press;
        }
    }

    /// <summary>The Phase 0 PokeTarget logic, for comparison.</summary>
    sealed class OldDetector : IDetector
    {
        int _state; // 0 away, 1 armed, 2 down
        readonly float _press, _release, _hover = 0.05f;
        public OldDetector(float pressDepth) { _press = pressDepth; _release = pressDepth - 0.003f; }
        public bool Step(float time, float h)
        {
            switch (_state)
            {
                case 0:
                case 1:
                    if (h > _hover) { _state = 0; return false; }
                    if (h > 0f) { _state = 1; return false; }
                    if (_state == 1 && h <= -_press) { _state = 2; return true; }
                    return false;
                default:
                    if (h > -_release) _state = 1;
                    return false;
            }
        }
    }

    sealed class Result { public List<double> Latencies = new List<double>(); public int Missed, Extra; }

    static Result Run(Scenario sc, Tracker tr, Func<IDetector> make, int seed, double frameHz = 90)
    {
        var rng = new Random(seed);
        var det = make();
        var presses = new List<double>();
        double samplePeriod = 1 / tr.RateHz, nextSample = rng.NextDouble() * samplePeriod;
        double filtered = sc.Height(0), visible = filtered;
        for (double t = 0; t < sc.Duration; t += 1 / frameHz)
        {
            while (nextSample <= t)
            {
                // Gaussian noise (Box-Muller), then a one-pole smoother like the runtime's filtering.
                double n = Math.Sqrt(-2 * Math.Log(1 - rng.NextDouble())) * Math.Cos(2 * Math.PI * rng.NextDouble());
                double raw = sc.Height(nextSample - tr.Latency) + n * tr.Noise;
                filtered += (raw - filtered) * (1 - Math.Exp(-samplePeriod / tr.SmoothTau));
                visible = filtered;
                nextSample += samplePeriod;
            }
            if (det.Step((float)t, (float)visible)) presses.Add(t);
        }

        // Lag is close to one 16th note, so match each note to the hit it is nearest to
        // after allowing for the tracker's known delay.
        var res = new Result();
        var taken = new bool[sc.Impacts.Count];
        double gap = sc.Impacts.Count > 1 ? sc.Impacts[1] - sc.Impacts[0] : 1.0;
        foreach (var p in presses)
        {
            int k = -1; double best = double.MaxValue;
            for (int i = 0; i < sc.Impacts.Count; i++)
            {
                double d = Math.Abs(p - sc.Impacts[i] - tr.Latency);
                if (d < best) { best = d; k = i; }
            }
            if (k < 0 || taken[k] || best > Math.Min(gap / 2, 0.1)) { res.Extra++; continue; }
            taken[k] = true;
            res.Latencies.Add((p - sc.Impacts[k]) * 1000);
        }
        res.Missed = taken.Count(t => !t);
        return res;
    }

    static double Pct(List<double> v, double p)
    {
        if (v.Count == 0) return double.NaN;
        var s = v.OrderBy(x => x).ToList();
        return s[(int)Math.Min(s.Count - 1, Math.Round(p * (s.Count - 1)))];
    }

    static TapSettings Defaults() => new TapSettings
    {
        // Same as SpikeRig's Inspector defaults with Press Depth Mm 0 (the desk test).
        pressDepth = 0f, predict = true, leadTime = 0.065f, minSpeed = 0.1f, speedSmoothing = 1f,
        predictWindow = 0.02f, rearmDistance = 0.005f, retriggerTime = 0.06f,
    };

    static int Main(string[] args)
    {
        bool check = args.Contains("check") || args.Contains("--check");
        var trackers = new[]
        {
            // Calibrated so contact detection at press depth 0 lands near Test 3's ~106 ms.
            new Tracker { Name = "30 Hz (default)", RateHz = 30, Latency = 0.075, SmoothTau = 0.02, Noise = 0.0008 },
            new Tracker { Name = "60 Hz (fast motion)", RateHz = 60, Latency = 0.075, SmoothTau = 0.012, Noise = 0.001 },
        };
        var scenarios = new[]
        {
            Taps("8ths 120 BPM, 3 cm lift", 4, 0.03, 64),
            Taps("8ths 120 BPM, 1.5 cm lift", 4, 0.015, 64),
            Taps("16ths 120 BPM, 1.5 cm lift", 8, 0.015, 64),
            Taps("16ths 120 BPM, 1 cm lift", 8, 0.010, 64),
        };
        var falses = new[] { HoverStop("swoop, stop 10 mm above", 0.010), HoverStop("swoop, stop 20 mm above", 0.020), Rest() };

        var detectors = new (string Name, Func<IDetector> Make)[]
        {
            ("Phase 0 (depth 0)", () => new OldDetector(0f)),
            ("contact + re-arm", () => { var s = Defaults(); s.predict = false; return new NewDetector(s); }),
            ("predict 20 ms", () => { var s = Defaults(); s.leadTime = 0.02f; return new NewDetector(s); }),
            ("predict 40 ms", () => { var s = Defaults(); s.leadTime = 0.04f; return new NewDetector(s); }),
            ("predict 65 ms (default)", () => new NewDetector(Defaults())),
            ("predict 80 ms", () => { var s = Defaults(); s.leadTime = 0.08f; return new NewDetector(s); }),
        };

        const int Seeds = 5;
        bool ok = true;
        if (args.Contains("sweep"))
        {
            foreach (var tr in trackers)
            foreach (var lead in new[] { 0.02f, 0.04f, 0.06f, 0.08f })
            foreach (var rearm in new[] { 0.003f, 0.004f, 0.005f, 0.006f })
            {
                Func<IDetector> mk = () => { var t = Defaults(); t.leadTime = lead; t.rearmDistance = rearm; return new NewDetector(t); };
                var line = $"{tr.RateHz,3} Hz lead {lead * 1000,3:0} rearm {rearm * 1000:0} |";
                foreach (var sc in scenarios)
                {
                    var all = new List<double>(); int missed = 0;
                    for (int seed = 1; seed <= Seeds; seed++) { var r = Run(sc, tr, mk, seed); all.AddRange(r.Latencies); missed += r.Missed; }
                    line += $" {Pct(all, .5),4:0}/{missed,2}";
                }
                foreach (var sc in falses)
                {
                    int extra = 0;
                    for (int seed = 1; seed <= Seeds; seed++) extra += Run(sc, tr, mk, seed).Extra;
                    line += $" {extra,3}";
                }
                Console.WriteLine(line);
            }
            return 0;
        }
        foreach (var tr in trackers)
        {
            Console.WriteLine($"\n=== Hand tracking {tr.Name} ===");
            Console.WriteLine($"{"detector",-24} {"scenario",-28} {"median",7} {"p95",7} {"missed",7} {"extra",6}");
            foreach (var d in detectors)
            {
                foreach (var sc in scenarios)
                {
                    NewDetector.Gains.Clear();
                    var all = new List<double>(); int missed = 0, extra = 0, total = 0;
                    for (int seed = 1; seed <= Seeds; seed++)
                    {
                        var r = Run(sc, tr, d.Make, seed);
                        all.AddRange(r.Latencies); missed += r.Missed; extra += r.Extra; total += sc.Impacts.Count;
                    }
                    string gain = NewDetector.Gains.Count > 0 ? $"   readout 'fired before contact' median {Pct(NewDetector.Gains, .5):0} ms" : "";
                    Console.WriteLine($"{d.Name,-24} {sc.Name,-28} {Pct(all, .5),5:0} ms {Pct(all, .95),4:0} ms {100.0 * missed / total,6:0.0}% {extra,6}{gain}");
                    if (check && d.Name.EndsWith("(default)") && sc.Name.StartsWith("8ths") && missed * 50 > total)
                    {
                        Console.WriteLine("  CHECK FAILED: default settings miss more than 2% of eighth notes");
                        ok = false;
                    }
                }
                foreach (var sc in falses)
                {
                    int extra = 0;
                    for (int seed = 1; seed <= Seeds; seed++) { var r = Run(sc, tr, d.Make, seed); extra += r.Extra; }
                    Console.WriteLine($"{d.Name,-24} {sc.Name,-28} {"",7} {"",7} {"",7} {extra,6}");
                    if (check && d.Name.EndsWith("(default)") && sc.Name.StartsWith("one tap") && extra > 0)
                    {
                        Console.WriteLine("  CHECK FAILED: default settings fire on a resting finger");
                        ok = false;
                    }
                }
            }
        }
        Console.WriteLine($"\n'extra' counts notes nobody played, summed over {Seeds} runs (20 swoops or 10 s of rest each).");
        return ok ? 0 : 1;
    }
}
