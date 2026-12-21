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
        const float On = -0.005f, Up = 0.03f;

        var f = new Finger(along: 0.04f).To(On, 0.04f, 0.1f).To(On, 0.04f, 0.5f);
        Check("touch far from the cap and rest: no jump", f.Moved, 0, 0, f.Held);

        f = new Finger().To(On, 0, 0.1f).To(On, 0.05f, 0.5f).To(Up, 0.05f, 0.1f);
        Check("drag 50 mm and lift", f.Moved, 50, 3, !f.Held);

        f = new Finger().To(On, 0, 0.1f).To(On, 0.05f, 0.5f).To(Up, 0.08f, 0.15f);
        Check("drag 50 mm, lift while still moving on", f.Moved, 50, 10, !f.Held);

        f = new Finger().To(On, 0, 0.1f).To(On, 0.03f, 0.4f).To(On, 0.03f, 0.3f).To(-0.06f, 0f, 0.12f);
        Check("drag 30 mm, then drop the hand through the panel", f.Moved, 30, 3, !f.Held);

        f = new Finger().To(On, 0, 0.1f).To(On, 0.03f, 0.4f).To(On, 0.09f, 0.4f, inside: false);
        Check("slide off the end of the fader: still held", f.Moved, 90, 3, f.Held);

        f = new Finger().To(On, 0, 0.1f).To(On, 0.03f, 0.4f).Lose(0.1f).To(On, 0.045f, Dt).To(On, 0.055f, 0.1f);
        Check("tracking drops out 0.1 s: goes on without a jump", f.Moved, 38, 3, f.Held);

        f = new Finger().To(On, 0, 0.1f).To(On, 0.03f, 0.4f).Lose(0.5f);
        Check("tracking drops out 0.5 s: lets go", f.Moved, 30, 3, !f.Held);

        f = new Finger().To(On, 0, 0.1f).To(On, 0.02f, 0.3f).To(On, 0.12f, Dt).To(On, 0.02f, Dt);
        Check("one-frame tracking glitch of 100 mm", f.Moved, 20, 3, f.Held);

        f = new Finger(height: -0.02f).To(-0.02f, 0.05f, 0.3f);
        Check("hand passing underneath", f.Moved, 0, 0, !f.Held);

        f = new Finger().To(0.03f, 0.05f, 0f, inside: false).To(On, 0.05f, 0.1f, inside: false).To(On, 0f, 0.3f);
        Check("finger sliding in from the side", f.Moved, 0, 0, !f.Held);

        f = new Finger().To(0.005f, 0f, 0.1f).To(0.005f, 0.05f, 0.3f);
        Check("hovering 5 mm above", f.Moved, 0, 0, !f.Held);

        Console.WriteLine(_ok ? "\nAll fader checks passed." : "\nFADER CHECKS FAILED");
        return _ok ? 0 : 1;
    }
}
