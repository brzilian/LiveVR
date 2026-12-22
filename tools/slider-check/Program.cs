// Finger paths for the fader gesture. See slider-check.csproj for what it is and how to run it.
using System;
using LiveVR.Interaction;

static class Program
{
    const float Dt = 1f / 90f;
    static bool _ok = true;

    /// <summary>Moves a finger in straight lines and adds up what the fader did, in mm.</summary>
    sealed class Finger
    {
        public readonly SliderDrag Drag = new SliderDrag();
        public float Moved;
        float _t, _height, _along;

        public Finger(float height = 0.03f, float along = 0f) { _height = height; _along = along; Step(); }

        void Step(bool inside = true) { _t += Dt; Moved += Drag.Step(_t, _height, inside, _along) * 1000f; }

        public Finger To(float height, float along, float seconds, bool inside = true)
        {
            int n = Math.Max(1, (int)Math.Round(seconds / Dt));
            float h0 = _height, a0 = _along;
            for (int i = 1; i <= n; i++)
            {
                _height = h0 + (height - h0) * i / n;
                _along = a0 + (along - a0) * i / n;
                Step(inside);
            }
            return this;
        }

        public Finger Lose(float seconds)
        {
            for (float s = 0; s < seconds; s += Dt) { _t += Dt; Drag.Lost(_t); }
            return this;
        }

        public bool Held => Drag.State == SliderDrag.Phase.Held;
    }

    static void Check(string what, float moved, float expected, float tolerance, bool also = true)
    {
        bool pass = Math.Abs(moved - expected) <= tolerance && also;
        _ok &= pass;
        Console.WriteLine($"{(pass ? "ok  " : "FAIL")} {what,-62} moved {moved,6:0.0} mm (want {expected:0} ± {tolerance:0.#})");
    }

    static int Main()
    {
        const float On = -0.009f, Up = 0.03f; // pressed a little past the 6 mm it takes to take hold

        // -- Taking hold --
        var f = new Finger(along: 0.04f).To(On, 0.04f, 0.1f).To(On, 0.04f, 0.5f);
        Check("press far from the cap and rest: no jump", f.Moved, 0, 0, f.Held);

        f = new Finger().To(-0.004f, 0, 0.1f).To(-0.004f, 0.05f, 0.3f);
        Check("brush the surface 4 mm deep and slide: ignored", f.Moved, 0, 0, !f.Held);

        f = new Finger().To(On, 0.003f, 0.15f).To(On, 0.006f, 0.1f);
        Check("finger rolls 3 mm while pressing: ignored", f.Moved, 0, 0, f.Held);

        f = new Finger(height: -0.02f).To(-0.02f, 0.05f, 0.3f);
        Check("hand passing underneath", f.Moved, 0, 0, !f.Held);

        f = new Finger().To(0.03f, 0.05f, 0f, inside: false).To(On, 0.05f, 0.1f, inside: false).To(On, 0f, 0.3f);
        Check("finger sliding in from the side", f.Moved, 0, 0, !f.Held);

        // -- Moving: fast strokes count in full, slow ones for about a third --
        f = new Finger().To(On, 0, 0.1f).To(On, 0.09f, 0.2f);
        Check("fast 90 mm stroke", f.Moved, 80, 8, f.Held);

        f = new Finger().To(On, 0, 0.1f).To(On, 0.02f, 0.5f);
        Check("slow 20 mm correction", f.Moved, 6, 1.5f, f.Held);

        f = new Finger().To(On, 0, 0.1f).To(On, 0.02f, 0.3f);
        float before = f.Moved;
        f.To(On, 0.02f, 0.3f);
        for (int i = 0; i < 90; i++) f.To(On, 0.02f + (i % 2 == 0 ? 0.0007f : -0.0007f), Dt);
        Check("resting with 1.4 mm of tracking jitter for 1 s", f.Moved - before, 0, 0.6f, f.Held);

        f = new Finger().To(On, 0, 0.1f).To(On, 0.09f, 0.2f, inside: false);
        Check("slide off the end of the fader: still held", f.Moved, 80, 8, f.Held);

        // -- Letting go: compared with the value just before --
        f = new Finger().To(On, 0, 0.1f).To(On, 0.05f, 0.5f).To(On, 0.05f, 0.2f);
        before = f.Moved;
        f.To(Up, 0.06f, 0.15f);
        Check("lift while drifting 10 mm", f.Moved - before, 0, 1, !f.Held);

        f = new Finger().To(On, 0, 0.1f).To(On, 0.03f, 0.4f).To(On, 0.03f, 0.3f);
        before = f.Moved;
        f.To(-0.08f, -0.02f, 0.14f);
        Check("drop the hand through the panel", f.Moved - before, 0, 1, !f.Held);

        // -- Tracking trouble --
        f = new Finger().To(On, 0, 0.1f).To(On, 0.03f, 0.4f);
        before = f.Moved;
        f.Lose(0.1f).To(On, 0.045f, Dt);
        Check("tracking drops out 0.1 s, finger 15 mm on: no jump", f.Moved - before, 0, 0, f.Held);

        f = new Finger().To(On, 0, 0.1f).To(On, 0.03f, 0.4f).Lose(0.5f);
        Check("tracking drops out 0.5 s: lets go", 0, 0, 0, !f.Held);

        f = new Finger().To(On, 0, 0.1f).To(On, 0.02f, 0.3f);
        before = f.Moved;
        f.To(On, 0.12f, Dt).To(On, 0.02f, Dt);
        Check("one-frame tracking glitch of 100 mm", f.Moved - before, 0, 0, f.Held);

        // -- On a desk (press depth 0) the finger can't go below the surface --
        f = new Finger();
        f.Drag.PressDepth = 0f;
        f.To(-0.0005f, 0, 0.1f).To(0.001f, 0.09f, 0.2f);
        Check("panel on a desk: fast 90 mm stroke along it", f.Moved, 80, 8, f.Held);

        Console.WriteLine(_ok ? "\nAll fader checks passed." : "\nFADER CHECKS FAILED");
        return _ok ? 0 : 1;
    }
}
