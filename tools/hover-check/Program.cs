using System;
using LiveVR.Interaction;

// Made-up hands over the compact mixer, at 90 frames a second with a little tracking jitter.
// Sizes are the real panel's: 574 mm wide, 163 mm deep compact, 317 mm open.
static class Program
{
    const float Dt = 1f / 90f;
    static int _failed;

    sealed class Sim
    {
        public readonly HoverOpen Hover = new HoverOpen
        {
            HalfWidth = 0.287f, CompactFar = 0.0925f, CompactNear = -0.0705f, OpenFar = 0.1585f, OpenNear = -0.1585f,
        };
        public float Now = 10f, OpenedAt = -1f, ClosedAt = -1f;
        public int Changes;
        public bool Held, Pinned, Frozen;
        readonly Random _random = new Random(1);

        float Jitter() => ((float)_random.NextDouble() - 0.5f) * 0.001f; // half a millimeter either way

        /// <summary>One fingertip goes in a straight line for some seconds.</summary>
        public Sim Go(float seconds, float x0, float z0, float h0, float x1, float z1, float h1)
        {
            int n = (int)Math.Round(seconds / Dt);
            for (int i = 1; i <= n; i++)
            {
                float t = i / (float)n;
                Hover.Tip(Now + Dt, 1, x0 + (x1 - x0) * t + Jitter(), z0 + (z1 - z0) * t + Jitter(), h0 + (h1 - h0) * t + Jitter());
                Step();
            }
            return this;
        }

        public Sim Stay(float seconds, float x, float z, float h) => Go(seconds, x, z, h, x, z, h);

        /// <summary>No hand in sight.</summary>
        public Sim Away(float seconds)
        {
            for (int i = 0; i < (int)Math.Round(seconds / Dt); i++) Step();
            return this;
        }

        void Step()
        {
            Now += Dt;
            bool was = Hover.Open;
            Hover.Step(Now, Held, Pinned, Frozen);
            if (Hover.Open == was) return;
            Changes++;
            if (Hover.Open) OpenedAt = Now; else ClosedAt = Now;
        }
    }

    static void Check(string what, bool ok, string saw = "")
    {
        Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}{(saw == "" ? "" : $" ({saw})")}");
        if (!ok) _failed++;
    }

    static Sim Opened() => new Sim().Stay(0.5f, 0.1f, 0f, 0.05f);

    static int Main()
    {
        var s = new Sim();
        s.Away(1f);
        Check("starts compact", !s.Hover.Open);

        float start = s.Now;
        s.Stay(0.5f, 0.1f, 0f, 0.05f);
        Check("a hand resting over it opens it after about 0.15 s", s.Hover.Open && s.OpenedAt - start > 0.13f && s.OpenedAt - start < 0.2f,
            $"{s.OpenedAt - start:0.00} s");

        s = new Sim().Go(0.6f, -0.4f, 0f, 0.05f, 0.4f, 0f, 0.05f);
        Check("a hand sweeping across does not open it", s.Changes == 0);
        s = new Sim().Go(0.4f, 0f, 0.25f, 0.06f, 0f, -0.25f, 0.06f);
        Check("a hand pulled back over it does not open it", s.Changes == 0);
        s = new Sim().Stay(2f, 0.1f, 0f, 0.15f);
        Check("a hand 15 cm above does not open it", s.Changes == 0);
        s = new Sim().Stay(2f, 0.1f, -0.12f, 0.03f);
        Check("a hand at the move handle does not open it", s.Changes == 0);
        s = new Sim().Stay(2f, 0.1f, 0.13f, 0.03f);
        Check("a hand on the panel above does not open it", s.Changes == 0);

        s = new Sim().Go(0.25f, 0.1f, 0f, 0.12f, 0.1f, 0f, -0.006f);
        Check("a finger coming straight down to a fader opens it on the way", s.Hover.Open);

        s = Opened().Go(0.3f, 0.1f, 0f, 0.05f, 0.1f, -0.14f, 0.02f).Stay(2f, 0.1f, -0.14f, 0.02f);
        Check("stays open for a hand on the lower buttons", s.Hover.Open && s.Changes == 1);
        s = Opened().Go(2f, -0.28f, 0f, 0.03f, 0.28f, 0.1f, 0.03f).Go(0.3f, 0.28f, 0.1f, 0.03f, -0.28f, -0.1f, 0.03f);
        Check("stays open for a hand moving fast over it", s.Hover.Open && s.Changes == 1);

        s = Opened();
        start = s.Now;
        s.Away(2f);
        Check("closes 0.8 s after the hand has left", !s.Hover.Open && s.ClosedAt - start > 0.78f && s.ClosedAt - start < 0.85f,
            $"{s.ClosedAt - start:0.00} s");
        s = Opened().Away(0.6f).Stay(0.3f, 0f, 0f, 0.05f).Away(0.6f);
        Check("a short trip away does not close it", s.Hover.Open && s.Changes == 1);

        s = Opened();
        for (int i = 0; i < 40; i++) s.Go(0.1f, 0.295f, 0f, 0.05f, 0.32f, 0f, 0.05f).Go(0.1f, 0.32f, 0f, 0.05f, 0.295f, 0f, 0.05f);
        Check("a hand wavering at the edge of the open one does not make it flicker", s.Changes == 1, $"{s.Changes} change");
        s = new Sim();
        for (int i = 0; i < 40; i++) s.Go(0.2f, 0.270f, 0f, 0.05f, 0.295f, 0f, 0.05f).Go(0.2f, 0.295f, 0f, 0.05f, 0.270f, 0f, 0.05f);
        Check("a hand wavering at the edge of the compact one does not make it flicker", s.Changes == 1, $"{s.Changes} change");

        s = Opened();
        s.Held = true;
        s.Away(3f);
        Check("does not close while a fader is held", s.Hover.Open);
        s.Held = false;
        s.Away(1f);
        Check("closes once the fader is let go", !s.Hover.Open);
        s.Held = true;
        s.Away(0.05f);
        Check("taking hold of a compact fader opens it", s.Hover.Open);

        s = Opened();
        s.Pinned = true;
        s.Away(10f);
        Check("pinned: stays open with nobody near", s.Hover.Open && s.Changes == 1);
        s.Pinned = false;
        s.Away(0.5f);
        Check("unpinned: still waits its 0.8 s", s.Hover.Open);
        s.Away(0.5f);
        Check("unpinned: then closes", !s.Hover.Open);

        s = Opened();
        s.Frozen = true;
        s.Away(3f);
        Check("does not close while it is carried", s.Hover.Open);
        s = new Sim { Frozen = true };
        s.Stay(2f, 0f, 0f, 0.03f);
        Check("does not open while it is carried", !s.Hover.Open);

        s = Opened();
        s.Hover.Close();
        Check("hiding it makes it compact", !s.Hover.Open);

        Console.WriteLine(_failed == 0 ? "All hover checks passed." : $"{_failed} hover checks failed.");
        return _failed == 0 ? 0 : 1;
    }
}
